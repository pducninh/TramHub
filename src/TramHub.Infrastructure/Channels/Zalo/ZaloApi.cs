using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using TramHub.Core.Channels.Zalo;
using Microsoft.Extensions.Logging;

namespace TramHub.Infrastructure.Channels.Zalo;

public sealed record ZaloApiResult(bool Ok, int Error, string? Message)
{
    public static ZaloApiResult Success(string? message = null) => new(true, 0, message);
    public static ZaloApiResult Fail(int error, string? message) => new(false, error, message);
}

public sealed record ZaloTokenResult(bool Ok, string? AccessToken, string? RefreshToken, int ExpiresIn, string? Error);

public sealed record ZaloOaProfileResult(bool Ok, string? OaId, string? Name, int Error, string? Message);

/// <summary>Các lệnh gọi Zalo OA Open API (tách interface để kiểm thử không cần mạng).</summary>
public interface IZaloApi
{
    Task<ZaloApiResult> SendTextAsync(string accessToken, string userId, string text, CancellationToken ct);
    Task<ZaloApiResult> SendImageAsync(string accessToken, string userId, byte[] png, string caption, CancellationToken ct);

    Task<ZaloTokenResult> RefreshTokenAsync(string appId, string appSecret, string refreshToken, CancellationToken ct);

    /// <summary>Đổi authorization_code (OAuth v4 PKCE) lấy access_token + refresh_token của OA.</summary>
    Task<ZaloTokenResult> ExchangeAuthCodeAsync(string appId, string appSecret, string code, string codeVerifier, CancellationToken ct);

    /// <summary>Lấy OA ID và tên OA từ access_token (dùng sau khi cấp quyền OAuth v4).</summary>
    Task<ZaloOaProfileResult> GetOaProfileAsync(string accessToken, CancellationToken ct);

    /// <summary>Thông tin OA (kiểm tra kết nối). Message = tên OA, kèm OA ID.</summary>
    Task<ZaloApiResult> GetOaInfoAsync(string accessToken, CancellationToken ct);

    /// <summary>Tải ảnh người dùng gửi (chỉ máy chủ Zalo, giới hạn dung lượng). Null nếu không tải được.</summary>
    Task<byte[]?> DownloadAsync(string url, long maxBytes, CancellationToken ct);
}

public sealed class ZaloApiClient : IZaloApi
{
    private const string Base = "https://openapi.zalo.me";
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly HttpClient _http;
    private readonly ILogger<ZaloApiClient> _log;

    public ZaloApiClient(HttpClient http, ILogger<ZaloApiClient> log)
    {
        _http = http;
        _log = log;
    }

    public Task<ZaloApiResult> SendTextAsync(string accessToken, string userId, string text, CancellationToken ct) =>
        PostMessageAsync(accessToken, new { recipient = new { user_id = userId }, message = new { text = ZaloText.Truncate(text) } }, ct);

    public async Task<ZaloApiResult> SendImageAsync(string accessToken, string userId, byte[] png, string caption, CancellationToken ct)
    {
        string? attachmentId;
        try
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(png);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(file, "file", "ma.png");
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{Base}/v2.0/oa/upload/image") { Content = form };
            req.Headers.Add("access_token", accessToken);
            using var resp = await _http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var err = ReadInt(doc.RootElement, "error");
            if (err != 0) return ZaloApiResult.Fail(err, ReadString(doc.RootElement, "message"));
            attachmentId = doc.RootElement.TryGetProperty("data", out var d) ? ReadString(d, "attachment_id") : null;
            if (string.IsNullOrEmpty(attachmentId)) return ZaloApiResult.Fail(-1, "Zalo không trả mã ảnh.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            _log.LogWarning(ex, "Tải ảnh lên Zalo lỗi");
            return ZaloApiResult.Fail(-1, "Không kết nối được máy chủ Zalo.");
        }

        return await PostMessageAsync(accessToken, new
        {
            recipient = new { user_id = userId },
            message = new
            {
                text = caption,
                attachment = new
                {
                    type = "template",
                    payload = new { template_type = "media", elements = new[] { new { media_type = "image", attachment_id = attachmentId } } },
                },
            },
        }, ct);
    }

    public Task<ZaloTokenResult> RefreshTokenAsync(string appId, string appSecret, string refreshToken, CancellationToken ct) =>
        RequestOAuthTokenAsync(appSecret, new Dictionary<string, string>
        {
            ["refresh_token"] = refreshToken,
            ["app_id"] = appId,
            ["grant_type"] = "refresh_token",
        }, "Làm mới token Zalo lỗi", ct);

    public Task<ZaloTokenResult> ExchangeAuthCodeAsync(string appId, string appSecret, string code, string codeVerifier, CancellationToken ct) =>
        RequestOAuthTokenAsync(appSecret, new Dictionary<string, string>
        {
            ["code"] = code,
            ["app_id"] = appId,
            ["grant_type"] = "authorization_code",
            ["code_verifier"] = codeVerifier,
        }, "Đổi mã OAuth Zalo lỗi", ct);

    private async Task<ZaloTokenResult> RequestOAuthTokenAsync(string appSecret, Dictionary<string, string> form, string logMsg, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://oauth.zaloapp.com/v4/oa/access_token")
            {
                Content = new FormUrlEncodedContent(form),
            };
            req.Headers.Add("secret_key", appSecret);
            using var resp = await _http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            var access = ReadString(r, "access_token");
            if (string.IsNullOrEmpty(access))
                return new ZaloTokenResult(false, null, null, 0,
                    $"{ReadString(r, "error_description") ?? ReadString(r, "error_name") ?? "Zalo từ chối cấp token"} (mã {ReadInt(r, "error")})");
            return new ZaloTokenResult(true, access, ReadString(r, "refresh_token"), ReadInt(r, "expires_in") is > 0 and var e ? e : 3600, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            _log.LogWarning(ex, "{Msg}", logMsg);
            return new ZaloTokenResult(false, null, null, 0, "Không kết nối được máy chủ Zalo.");
        }
    }

    public async Task<ZaloOaProfileResult> GetOaProfileAsync(string accessToken, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{Base}/v2.0/oa/getoa");
            req.Headers.Add("access_token", accessToken);
            using var resp = await _http.SendAsync(req, ct);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var err = ReadInt(doc.RootElement, "error");
            if (err != 0) return new ZaloOaProfileResult(false, null, null, err, ReadString(doc.RootElement, "message"));
            var data = doc.RootElement.GetProperty("data");
            var oaId = ReadString(data, "oa_id");
            var name = ReadString(data, "name");
            if (string.IsNullOrEmpty(oaId))
                return new ZaloOaProfileResult(false, null, null, -1, "Zalo không trả về OA ID.");
            return new ZaloOaProfileResult(true, oaId, name, 0, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or KeyNotFoundException)
        {
            _log.LogWarning(ex, "Lấy thông tin OA lỗi");
            return new ZaloOaProfileResult(false, null, null, -1, "Không kết nối được máy chủ Zalo.");
        }
    }

    public async Task<ZaloApiResult> GetOaInfoAsync(string accessToken, CancellationToken ct)
    {
        var p = await GetOaProfileAsync(accessToken, ct);
        return p.Ok
            ? ZaloApiResult.Success($"{p.Name} (OA ID {p.OaId})")
            : ZaloApiResult.Fail(p.Error, p.Message);
    }

    /// <summary>Thời gian nghỉ trước mỗi lần tải lại (số phần tử = số lần thử lại).</summary>
    public IReadOnlyList<TimeSpan> DownloadRetryDelays { get; init; } = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3)];
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Máy chủ ảnh Zalo đôi khi lỗi thoáng qua (nhất là khi khách gửi nhiều ảnh liền nhau) → tự tải lại; ghi rõ lý do vào nhật ký.</summary>
    public async Task<byte[]?> DownloadAsync(string url, long maxBytes, CancellationToken ct)
    {
        // Nhật ký chỉ ghi tên máy chủ: đường dẫn đầy đủ mở được ảnh của khách.
        var host = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "(không hợp lệ)";
        if (!ZaloMediaUrl.IsAllowed(url))
        {
            _log.LogWarning("Không tải tệp Zalo: máy chủ {Host} không nằm trong danh sách cho phép", host);
            return null;
        }
        for (var lan = 0; ; lan++)
        {
            string lyDo;
            using (var gioiHan = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                gioiHan.CancelAfter(DownloadTimeout);
                try
                {
                    using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, gioiHan.Token);
                    if (resp.IsSuccessStatusCode)
                    {
                        var bytes = resp.Content.Headers.ContentLength > maxBytes ? null : await ReadLimitedAsync(resp, maxBytes, gioiHan.Token);
                        if (bytes == null)
                        {
                            _log.LogWarning("Không tải tệp Zalo từ {Host}: lớn hơn {Max} byte", host, maxBytes);
                            return null; // tải lại cũng vậy
                        }
                        if (bytes.Length > 0) return bytes;
                        lyDo = "tệp rỗng";
                    }
                    else lyDo = $"HTTP {(int)resp.StatusCode}";
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException && !ct.IsCancellationRequested)
                {
                    lyDo = ex is OperationCanceledException ? "quá thời gian chờ" : ex.Message;
                }
            }
            if (lan >= DownloadRetryDelays.Count)
            {
                _log.LogWarning("Không tải được tệp Zalo từ {Host} sau {Count} lần: {Reason}", host, lan + 1, lyDo);
                return null;
            }
            _log.LogInformation("Tải tệp Zalo từ {Host} lỗi lần {Attempt}: {Reason} — thử lại", host, lan + 1, lyDo);
            await Task.Delay(DownloadRetryDelays[lan], ct);
        }
    }

    private static async Task<byte[]?> ReadLimitedAsync(HttpResponseMessage resp, long maxBytes, CancellationToken ct)
    {
        await using var s = await resp.Content.ReadAsStreamAsync(ct);
        using var ms = new MemoryStream();
        var buf = new byte[81920];
        int n;
        while ((n = await s.ReadAsync(buf, ct)) > 0)
        {
            ms.Write(buf, 0, n);
            if (ms.Length > maxBytes) return null;
        }
        return ms.ToArray();
    }

    private async Task<ZaloApiResult> PostMessageAsync(string accessToken, object payload, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{Base}/v3.0/oa/message/cs")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload, Json), Encoding.UTF8, "application/json"),
            };
            req.Headers.Add("access_token", accessToken);
            using var resp = await _http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var err = ReadInt(doc.RootElement, "error");
            return err == 0 ? ZaloApiResult.Success() : ZaloApiResult.Fail(err, ReadString(doc.RootElement, "message"));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            _log.LogWarning(ex, "Gửi tin Zalo lỗi");
            return ZaloApiResult.Fail(-1, "Không kết nối được máy chủ Zalo.");
        }
    }

    private static string? ReadString(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null }
            : null;

    /// <summary>Zalo trả số lúc dạng số, lúc dạng chuỗi (VD expires_in: "90000").</summary>
    private static int ReadInt(JsonElement e, string name) =>
        int.TryParse(ReadString(e, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : 0;
}
