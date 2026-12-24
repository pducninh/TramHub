using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TramHub.Core.CarWash;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared;

namespace TramHub.Infrastructure.CarWash;

/// <summary>Một dòng thống kê "bao nhiêu tủ đang chạy bản nào" cho trang Super Admin.</summary>
public sealed record CarWashFirmwareBayRow(int Id, string MaThietBi, string TenKhoang, string? TenTram, string? FirmwareVersion, string? LoiCapNhat, DateTime? LanCuoiOnline);

/// <summary>
/// Cập nhật chương trình ESP32 từ xa — CHỈ qua lớp này: tải lên (kiểm tệp + chữ ký bằng khóa công khai
/// <see cref="CarWashOptions.FirmwarePublicKeyPem"/>), đổi trạng thái (thử nghiệm / phát hành / ngừng), mời tủ cập nhật và
/// mở tệp cho tủ tải. Tủ tự kiểm lại SHA-256 và chữ ký trước khi ghi — máy chủ chỉ là nơi phát.
/// </summary>
public sealed class CarWashFirmwareService
{
    private readonly SystemDbFactory _dbf;
    private readonly StorageOptions _storage;
    private readonly CarWashOptions _options;
    private readonly CarWashPollCache _cache;
    private readonly TimeProvider _clock;
    private readonly ILogger<CarWashFirmwareService> _log;

    public CarWashFirmwareService(SystemDbFactory dbf, StorageOptions storage, CarWashOptions options, CarWashPollCache cache,
        TimeProvider clock, ILogger<CarWashFirmwareService> log)
    {
        _dbf = dbf;
        _storage = storage;
        _options = options;
        _cache = cache;
        _clock = clock;
        _log = log;
    }

    private DateTime Now => _clock.GetLocalNow().DateTime;

    /// <summary>Đã cấu hình khóa công khai (chưa có thì không nhận tệp, không mời tủ nào).</summary>
    public bool Enabled => !string.IsNullOrWhiteSpace(_options.FirmwarePublicKeyPem);

    public async Task<(CarWashFirmware? Firmware, string? Error)> UploadAsync(
        byte[] bin, byte[] signature, string? phienBan, string? ghiChu, string? nguoiTaiLen, CancellationToken ct = default)
    {
        if (!Enabled) return (null, "Máy chủ chưa cấu hình khóa công khai (CarWash:FirmwarePublicKeyPem).");
        var version = CarWashFirmwareRules.ParseVersion(phienBan);
        if (version == null) return (null, "Phiên bản phải dạng 1.5.0 (ba số).");
        if (version < CarWashFirmwareRules.FirmwareCapNhatTuXa)
            return (null, $"Chỉ nhận bản từ {CarWashFirmwareRules.FirmwareCapNhatTuXa} trở lên (bản biết tự cập nhật).");
        if (CarWashFirmwareRules.ValidateFile(bin) is { } fileError) return (null, fileError);
        if (!CarWashFirmwareRules.VerifySignature(bin, signature, _options.FirmwarePublicKeyPem))
            return (null, "Chữ ký không khớp: tệp .sig không phải ký cho đúng tệp .bin này bằng khóa riêng của TramHub.");

        var ver = version.ToString(3);
        await using var db = _dbf.Create();
        if (await db.CarWashFirmwares.AnyAsync(f => f.PhienBan == ver, ct))
            return (null, $"Đã có bản {ver}. Tăng FIRMWARE_VERSION trong tệp .ino rồi biên dịch lại.");

        var name = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant() + ".bin";
        var path = Path.Combine(_storage.FirmwareDir, name);
        Directory.CreateDirectory(_storage.FirmwareDir);
        await File.WriteAllBytesAsync(path, bin, ct);

        var fw = new CarWashFirmware
        {
            PhienBan = ver,
            TenTep = name,
            KichThuoc = bin.Length,
            Sha256 = CarWashFirmwareRules.Sha256Hex(bin),
            ChuKy = Convert.ToBase64String(signature),
            GhiChu = string.IsNullOrWhiteSpace(ghiChu) ? null : ghiChu.Trim()[..Math.Min(ghiChu.Trim().Length, 500)],
            TrangThai = CarWashFirmwareStatus.Nhap,
            TaiLenLuc = Now,
            NguoiTaiLen = nguoiTaiLen,
        };
        db.CarWashFirmwares.Add(fw);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            TryDelete(path);
            throw;
        }
        return (fw, null);
    }

    /// <summary>Đổi trạng thái. Thử nghiệm bắt buộc có ít nhất một mã tủ.</summary>
    public async Task<string?> SetStatusAsync(int id, CarWashFirmwareStatus status, string? maThietBiThuNghiem, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var fw = await db.CarWashFirmwares.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (fw == null) return "Không tìm thấy bản chương trình.";
        if (status is CarWashFirmwareStatus.ThuNghiem or CarWashFirmwareStatus.PhatHanh && !Enabled)
            return "Máy chủ chưa cấu hình khóa công khai nên chưa mời tủ cập nhật được.";

        if (status == CarWashFirmwareStatus.ThuNghiem)
        {
            var codes = (maThietBiThuNghiem ?? "")
                .Split([',', ';', '\n', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(CarWashRules.NormalizeDeviceCode).ToList();
            if (codes.Count == 0) return "Nhập mã thiết bị của ít nhất một tủ để thử nghiệm.";
            if (codes.Any(c => c == null)) return "Có mã thiết bị không hợp lệ.";
            fw.MaThietBiThuNghiem = string.Join(",", codes.Distinct());
            if (fw.MaThietBiThuNghiem.Length > 500) return "Danh sách thử nghiệm quá dài.";
        }
        fw.TrangThai = status;
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Bản mời tủ cập nhật (đọc từ bộ nhớ, làm mới mỗi phút hoặc khi bảng đổi).</summary>
    public async Task<CarWashFirmwareOffer?> OfferAsync(string maThietBi, string? firmwareDangChay, CancellationToken ct = default)
    {
        if (!Enabled || !CarWashFirmwareRules.CoTheCapNhatTuXa(firmwareDangChay)) return null;
        var list = await ActiveAsync(ct);
        var f = CarWashFirmwareRules.Offer(list, maThietBi, firmwareDangChay);
        return f == null ? null : new CarWashFirmwareOffer(f.Id, f.PhienBan, f.KichThuoc, f.Sha256, f.ChuKy);
    }

    /// <summary>Đường dẫn tệp cho tủ tải (chỉ bản tủ này được nhận).</summary>
    public async Task<(string Path, CarWashFirmware Firmware)?> OpenForDeviceAsync(int id, string maThietBi, CancellationToken ct = default)
    {
        if (!Enabled) return null;
        var f = (await ActiveAsync(ct)).FirstOrDefault(x => x.Id == id);
        if (f == null || !CarWashFirmwareRules.DuocTai(f, maThietBi)) return null;
        var path = _storage.Resolve(Path.Combine("firmware", f.TenTep));
        return File.Exists(path) ? (path, f) : null;
    }

    public async Task<(List<CarWashFirmware> Firmwares, List<CarWashFirmwareBayRow> Bays)> OverviewAsync(CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var fws = await db.CarWashFirmwares.AsNoTracking().OrderByDescending(f => f.Id).ToListAsync(ct);
        var bays = await db.CarWashBays.AsNoTracking().Where(b => b.DangHoatDong)
            .OrderBy(b => b.MaThietBi)
            .Select(b => new CarWashFirmwareBayRow(b.Id, b.MaThietBi, b.TenKhoang, b.Station!.TenTram, b.FirmwareVersion, b.LoiCapNhat, b.LanCuoiOnline))
            .ToListAsync(ct);
        return (fws, bays.Select(b => b with { LanCuoiOnline = _cache.LastSeen(b.Id, b.LanCuoiOnline) }).ToList());
    }

    private async Task<IReadOnlyList<CarWashFirmware>> ActiveAsync(CancellationToken ct)
    {
        var now = Now;
        if (_cache.CachedFirmwares(now) is { } cached) return cached;
        var ver = CarWashPollSignal.Version(0).All;
        await using var db = _dbf.Create();
        var list = await db.CarWashFirmwares.AsNoTracking()
            .Where(f => f.TrangThai == CarWashFirmwareStatus.ThuNghiem || f.TrangThai == CarWashFirmwareStatus.PhatHanh)
            .ToListAsync(ct);
        _cache.RememberFirmwares(list, ver, now);
        return list;
    }

    private void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) { _log.LogWarning(e, "Không xóa được tệp chương trình {Path}", path); }
    }
}
