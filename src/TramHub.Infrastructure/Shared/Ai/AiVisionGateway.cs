using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace TramHub.Infrastructure.Shared.Ai;

/// <summary>Mã hóa/giải mã khóa AI bằng ASP.NET Data Protection (khóa giải mã lưu ở App_Data/dp-keys).</summary>
public sealed class AiKeyProtector
{
    private readonly IDataProtector _p;
    public AiKeyProtector(IDataProtectionProvider provider) => _p = provider.CreateProtector("TramHub.AiKey.v1");
    public string Protect(string key) => _p.Protect(key);
    public string Unprotect(string cipher) => _p.Unprotect(cipher);
}

public sealed class AiVisionResult
{
    public bool Success { get; init; }
    public string? Json { get; init; }
    public string? Provider { get; init; }
    public string? Model { get; init; }

    /// <summary>Nền tảng chưa khai báo khóa AI nào đang bật.</summary>
    public bool NoKey { get; init; }
}

/// <summary>Bộ gọi AI đọc ảnh dùng chung cho mọi module — module chỉ đưa câu lệnh + lược đồ (<see cref="AiVisionTask"/>).</summary>
public interface IAiVisionGateway
{
    /// <param name="accept">Kiểm kết quả JSON; trả false thì coi khóa đó lỗi và thử khóa kế tiếp.</param>
    Task<AiVisionResult> ExtractAsync(AiVisionTask task, byte[] image, string mime, Func<string, bool> accept, CancellationToken ct = default);
}

/// <summary>
/// Thử lần lượt các khóa AI đang bật theo độ ưu tiên; khóa lỗi (hết hạn mức, sai khóa, mạng, kết quả sai lược đồ)
/// thì chuyển sang khóa kế tiếp. Ghi số lần gọi/lỗi để Super Admin theo dõi.
/// </summary>
public sealed class RotatingAiVisionGateway : IAiVisionGateway
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(60);

    private readonly SystemDbFactory _dbf;
    private readonly AiKeyProtector _protector;
    private readonly IEnumerable<IAiVisionProvider> _providers;
    private readonly ILogger<RotatingAiVisionGateway> _log;

    public RotatingAiVisionGateway(SystemDbFactory dbf, AiKeyProtector protector, IEnumerable<IAiVisionProvider> providers,
        ILogger<RotatingAiVisionGateway> log)
    {
        _dbf = dbf;
        _protector = protector;
        _providers = providers;
        _log = log;
    }

    public async Task<AiVisionResult> ExtractAsync(AiVisionTask task, byte[] image, string mime, Func<string, bool> accept, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var all = await db.AiKeys.Where(k => k.DangBat).OrderBy(k => k.UuTien).ThenBy(k => k.Id).ToListAsync(ct);
        if (all.Count == 0) return new AiVisionResult { NoKey = true };

        var now = DateTime.Now;
        // Ưu tiên các khóa không trong thời gian tạm nghỉ (429 / hết hạn mức); nếu tất cả đều đang nghỉ vẫn thử lại.
        var ready = all.Where(k => k.TamNghiDen == null || k.TamNghiDen <= now).ToList();
        var keys = ready.Count > 0 ? ready : all;

        foreach (var key in keys)
        {
            var provider = _providers.FirstOrDefault(p => p.CanHandle(key.NhaCungCap));
            if (provider == null) continue;
            key.LanGoiCuoi = DateTime.Now;
            key.SoLanGoi++;
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(CallTimeout);
                var json = await provider.ExtractJsonAsync(
                    _protector.Unprotect(key.KhoaMaHoa), key.Model, task, image, mime, key.NhaCungCap, key.BaseUrl, cts.Token);
                if (!accept(json)) throw new AiProviderException("Kết quả không đúng lược đồ JSON.");
                key.TamNghiDen = null;
                key.LoiCuoi = null;
                await db.SaveChangesAsync(CancellationToken.None);
                return new AiVisionResult { Success = true, Json = json, Provider = key.NhaCungCap.ToString(), Model = key.Model };
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                key.SoLanLoi++;
                key.LanLoiCuoi = DateTime.Now;
                key.LoiCuoi = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                if (ex is AiProviderException { IsQuotaOrRateLimit: true } aex)
                    key.TamNghiDen = DateTime.Now.AddMinutes(aex.HttpStatus == 429 ? 5 : 30);
                _log.LogWarning("Khóa AI #{Id} ({Provider}) lỗi khi đọc {Task}: {Error}", key.Id, key.NhaCungCap, task.Name, key.LoiCuoi);
                await db.SaveChangesAsync(CancellationToken.None);
            }
        }
        return new AiVisionResult { Success = false };
    }
}
