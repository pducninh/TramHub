using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;

namespace TramHub.Infrastructure.Shared.Ai;

/// <param name="NoKey">Chưa có khóa nào đang bật và khai model tạo ảnh.</param>
public sealed record AiImageResult(byte[]? Image, bool NoKey = false);

/// <summary>Bộ gọi AI tạo ảnh vuông dùng chung cho mọi module — module chỉ đưa câu lệnh.</summary>
public interface IAiImageGateway
{
    Task<bool> AvailableAsync(CancellationToken ct = default);
    Task<AiImageResult> GenerateAsync(string prompt, CancellationToken ct = default);
}

/// <summary>Gọi API tạo ảnh của từng nhà cung cấp (Gemini Interactions API; OpenAI / OpenRouter / máy chủ tương thích).</summary>
public sealed class AiImageClient
{
    private readonly HttpClient _http;
    public AiImageClient(HttpClient http) => _http = http;

    public async Task<byte[]> GenerateAsync(AiProvider provider, string apiKey, string model, string? baseUrl, string prompt, CancellationToken ct)
    {
        using var req = BuildRequest(provider, apiKey, model, baseUrl, prompt);
        using var res = await _http.SendAsync(req, ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new AiProviderException($"{provider} HTTP {(int)res.StatusCode}: {GeminiVisionProvider.Short(body)}", (int)res.StatusCode);
        return ReadImage(provider, body) ?? throw new AiProviderException($"{provider} không trả ảnh.");
    }

    public static HttpRequestMessage BuildRequest(AiProvider provider, string apiKey, string model, string? baseUrl, string prompt)
    {
        string url;
        object payload;
        if (provider == AiProvider.Gemini)
        {
            url = "https://generativelanguage.googleapis.com/v1beta/interactions";
            payload = new
            {
                model,
                input = new[] { new { type = "text", text = prompt } },
                response_format = new { type = "image", mime_type = "image/jpeg", aspect_ratio = "1:1", image_size = "1K" },
            };
        }
        else
        {
            var root = (string.IsNullOrWhiteSpace(baseUrl) ? AiDefaults.BaseUrl(provider) : baseUrl)!.Trim().TrimEnd('/');
            if (root.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) root = root[..^"/chat/completions".Length];
            url = root + (provider == AiProvider.OpenRouter ? "/images" : "/images/generations");
            payload = provider switch
            {
                AiProvider.OpenRouter => new { model, prompt, aspect_ratio = "1:1" },
                AiProvider.OpenAi => new { model, prompt, size = "1024x1024", quality = "medium", output_format = "jpeg" },
                _ => new { model, prompt, size = "1024x1024", response_format = "b64_json" },
            };
        }

        var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };
        if (provider == AiProvider.Gemini)
        {
            req.Headers.Add("x-goog-api-key", apiKey);
            req.Headers.Add("Api-Revision", "2026-05-20");
        }
        else if (!string.IsNullOrWhiteSpace(apiKey)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        return req;
    }

    /// <summary>Lấy ảnh base64 trong câu trả lời; không có ảnh hoặc sai định dạng → null.</summary>
    public static byte[]? ReadImage(AiProvider provider, string body)
    {
        try
        {
            var root = JsonNode.Parse(body);
            var b64 = provider == AiProvider.Gemini
                ? (root?["steps"] as JsonArray)?
                    .Where(s => s?["type"]?.GetValue<string>() == "model_output")
                    .SelectMany(s => s!["content"] as JsonArray ?? [])
                    .LastOrDefault(c => c?["type"]?.GetValue<string>() == "image")?["data"]?.GetValue<string>()
                : root?["data"]?[0]?["b64_json"]?.GetValue<string>();
            return string.IsNullOrEmpty(b64) ? null : Convert.FromBase64String(b64);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>
/// Thử lần lượt các khóa đang bật có khai <see cref="AiKey.ModelTaoAnh"/>. Lỗi tạo ảnh ghi vào khóa cho Super Admin xem,
/// nhưng KHÔNG đặt tạm nghỉ: hạn mức tạo ảnh tách với đọc ảnh, không được làm ngừng việc đọc phiếu sạc.
/// </summary>
public sealed class RotatingAiImageGateway : IAiImageGateway
{
    /// <summary>Tổng thời gian cho mọi khóa — người dùng đang chờ trên màn hình.</summary>
    private static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(100);

    private readonly SystemDbFactory _dbf;
    private readonly AiKeyProtector _protector;
    private readonly AiImageClient _client;
    private readonly ILogger<RotatingAiImageGateway> _log;

    public RotatingAiImageGateway(SystemDbFactory dbf, AiKeyProtector protector, AiImageClient client, ILogger<RotatingAiImageGateway> log)
    {
        _dbf = dbf;
        _protector = protector;
        _client = client;
        _log = log;
    }

    private static IQueryable<AiKey> Keys(AppDbContext db) =>
        db.AiKeys.Where(k => k.DangBat && k.ModelTaoAnh != null).OrderBy(k => k.UuTien).ThenBy(k => k.Id);

    public async Task<bool> AvailableAsync(CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        return await Keys(db).AnyAsync(ct);
    }

    public async Task<AiImageResult> GenerateAsync(string prompt, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var keys = (await Keys(db).ToListAsync(ct)).Where(k => AiImageModels.Supports(k.NhaCungCap)).ToList();
        if (keys.Count == 0) return new(null, NoKey: true);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TotalTimeout);
        foreach (var key in keys)
        {
            if (cts.IsCancellationRequested) break;
            key.LanGoiCuoi = DateTime.Now;
            key.SoLanGoi++;
            try
            {
                var img = await _client.GenerateAsync(key.NhaCungCap, _protector.Unprotect(key.KhoaMaHoa), key.ModelTaoAnh!, key.BaseUrl, prompt, cts.Token);
                await db.SaveChangesAsync(CancellationToken.None);
                return new(img);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                key.SoLanLoi++;
                key.LanLoiCuoi = DateTime.Now;
                var loi = "Tạo ảnh: " + (ex is OperationCanceledException ? "quá thời gian chờ." : ex.Message);
                key.LoiCuoi = loi.Length > 500 ? loi[..500] : loi;
                _log.LogWarning("Khóa AI #{Id} ({Provider}) lỗi khi tạo ảnh: {Error}", key.Id, key.NhaCungCap, key.LoiCuoi);
                await db.SaveChangesAsync(CancellationToken.None);
            }
        }
        return new(null);
    }
}

/// <summary>Hạn mức AI tạo ảnh theo tháng của chủ đầu tư = số ảnh / trạm × số trạm đang hoạt động.</summary>
public static class AiImageQuota
{
    public static async Task<int> UsedAsync(AppDbContext db, int tenantId, DateTime now, CancellationToken ct = default)
    {
        var from = new DateTime(now.Year, now.Month, 1);
        return await db.AiImageUsages.IgnoreQueryFilters().CountAsync(x => x.TenantId == tenantId && x.TaoLuc >= from, ct);
    }

    public static async Task<int> LimitAsync(AppDbContext db, AiImageOptions opt, int tenantId, CancellationToken ct = default) =>
        Math.Max(0, opt.AnhMoiTramThang) * Math.Max(1, await PlanLimits.ActiveStationsAsync(db, tenantId, ct));

    public static async Task<PlanUsageLine> UsageAsync(AppDbContext db, AiImageOptions opt, int tenantId, DateTime now, CancellationToken ct = default) =>
        new($"Ảnh món tạo bằng AI tháng {now:MM/yyyy}", await UsedAsync(db, tenantId, now, ct), await LimitAsync(db, opt, tenantId, ct), "ảnh");
}
