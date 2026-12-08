using EVStation.Core.Claims;
using EVStation.Core.Entities;
using EVStation.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EVStation.Infrastructure.Ai;

public sealed class AiReadResult
{
    public bool Success { get; init; }
    public ReceiptData? Data { get; init; }
    public string? Json { get; init; }
    public string? Provider { get; init; }
    public string? Model { get; init; }

    /// <summary>Nền tảng chưa khai báo khóa AI nào đang bật.</summary>
    public bool NoKey { get; init; }
}

public interface IReceiptReader
{
    Task<AiReadResult> ReadAsync(byte[] image, string mime, CancellationToken ct = default);
}

/// <summary>Mã hóa/giải mã khóa AI bằng ASP.NET Data Protection (khóa giải mã lưu ở App_Data/dp-keys).</summary>
public sealed class AiKeyProtector
{
    private readonly IDataProtector _p;
    public AiKeyProtector(IDataProtectionProvider provider) => _p = provider.CreateProtector("EVStation.AiKey.v1");
    public string Protect(string key) => _p.Protect(key);
    public string Unprotect(string cipher) => _p.Unprotect(cipher);
}

/// <summary>
/// Thử lần lượt các khóa AI đang bật theo độ ưu tiên; khóa lỗi (hết hạn mức, sai khóa, mạng)
/// thì chuyển sang khóa kế tiếp. Ghi số lần gọi/lỗi để Super Admin theo dõi.
/// </summary>
public sealed class RotatingReceiptReader : IReceiptReader
{
    private readonly SystemDbFactory _dbf;
    private readonly AiKeyProtector _protector;
    private readonly IEnumerable<IAiVisionProvider> _providers;
    private readonly ILogger<RotatingReceiptReader> _log;

    public RotatingReceiptReader(SystemDbFactory dbf, AiKeyProtector protector, IEnumerable<IAiVisionProvider> providers, ILogger<RotatingReceiptReader> log)
    {
        _dbf = dbf;
        _protector = protector;
        _providers = providers;
        _log = log;
    }

    public async Task<AiReadResult> ReadAsync(byte[] image, string mime, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var keys = await db.AiKeys.Where(k => k.DangBat).OrderBy(k => k.UuTien).ThenBy(k => k.Id).ToListAsync(ct);
        if (keys.Count == 0) return new AiReadResult { NoKey = true };

        foreach (var key in keys)
        {
            var provider = _providers.FirstOrDefault(p => p.Provider == key.NhaCungCap);
            if (provider == null) continue;
            key.LanGoiCuoi = DateTime.Now;
            key.SoLanGoi++;
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(60));
                var json = await provider.ExtractJsonAsync(_protector.Unprotect(key.KhoaMaHoa), key.Model, image, mime, cts.Token);
                var data = ReceiptJson.Parse(json);
                if (data == null) throw new AiProviderException("Kết quả không phải JSON hợp lệ.");
                await db.SaveChangesAsync(CancellationToken.None);
                return new AiReadResult { Success = true, Data = data, Json = json, Provider = key.NhaCungCap.ToString(), Model = key.Model };
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                key.SoLanLoi++;
                key.LanLoiCuoi = DateTime.Now;
                key.LoiCuoi = Truncate(ex.Message, 500);
                _log.LogWarning("Khóa AI #{Id} ({Provider}) lỗi: {Error}", key.Id, key.NhaCungCap, key.LoiCuoi);
                await db.SaveChangesAsync(CancellationToken.None);
            }
        }
        return new AiReadResult { Success = false };
    }

    private static string Truncate(string s, int n) => s.Length > n ? s[..n] : s;
}
