using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TramHub.Core.CarWash;
using TramHub.Infrastructure.CarWash;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Platform.Controllers;

public class ChuongTrinhRuaXeViewModel
{
    public bool DaCoKhoa { get; set; }
    public List<CarWashFirmware> Firmwares { get; set; } = new();
    public List<CarWashFirmwareBayRow> Bays { get; set; } = new();
    public DateTime Now { get; set; }
    public TimeSpan OnlineThreshold { get; set; }
}

/// <summary>
/// Super Admin: cập nhật chương trình ESP32 tủ rửa xe từ xa. Tải lên tệp .bin + chữ ký .sig (ký NGOÀI máy chủ bằng
/// tools/ky-chuong-trinh.ps1) → thử nghiệm trên vài tủ → phát hành cho mọi tủ. Mọi thao tác qua <see cref="CarWashFirmwareService"/>.
/// </summary>
[Area("Platform"), Authorize(Policy = Policies.SuperAdmin)]
public class ChuongTrinhRuaXeController : Controller
{
    private const long MaxUpload = 4 * 1024 * 1024;

    private readonly CarWashFirmwareService _firmware;
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly CarWashOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<ChuongTrinhRuaXeController> _log;

    public ChuongTrinhRuaXeController(CarWashFirmwareService firmware, AppDbContext db, AuditWriter audit, CarWashOptions options,
        TimeProvider clock, ILogger<ChuongTrinhRuaXeController> log)
    {
        _firmware = firmware;
        _db = db;
        _audit = audit;
        _options = options;
        _clock = clock;
        _log = log;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var (fws, bays) = await _firmware.OverviewAsync(ct);
        return View(new ChuongTrinhRuaXeViewModel
        {
            DaCoKhoa = _firmware.Enabled,
            Firmwares = fws,
            Bays = bays,
            Now = _clock.GetLocalNow().DateTime,
            OnlineThreshold = _options.DeviceOnlineThreshold,
        });
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(2 * MaxUpload + 64 * 1024)]
    public async Task<IActionResult> TaiLen(IFormFile? tepBin, IFormFile? tepChuKy, string? phienBan, string? ghiChu, CancellationToken ct)
    {
        if (tepBin is not { Length: > 0 } || tepChuKy is not { Length: > 0 })
        {
            TempData["Error"] = "Chọn đủ hai tệp: chương trình (.bin) và chữ ký (.sig).";
            return RedirectToAction(nameof(Index));
        }
        if (tepBin.Length > MaxUpload || tepChuKy.Length > 1024)
        {
            TempData["Error"] = "Tệp quá lớn: chương trình tối đa 1,9 MB, chữ ký chỉ vài chục byte.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            var bin = await ReadAsync(tepBin, ct);
            var sig = await ReadAsync(tepChuKy, ct);
            var (fw, error) = await _firmware.UploadAsync(bin, sig, phienBan, ghiChu, User.Identity?.Name, ct);
            if (error != null)
            {
                TempData["Error"] = error;
                return RedirectToAction(nameof(Index));
            }
            _audit.Add("Tải lên chương trình tủ rửa xe", $"{fw!.PhienBan} – {fw.KichThuoc:N0} byte – SHA-256 {fw.Sha256[..12]}…");
            await _db.SaveChangesAsync(ct);
            TempData["Success"] = $"Đã nhận bản {fw.PhienBan} (chữ ký hợp lệ). Hãy thử nghiệm trên 1–2 tủ trước khi phát hành.";
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _log.LogError(e, "Lỗi tải lên chương trình tủ rửa xe");
            TempData["Error"] = "Không lưu được tệp. Thử lại sau ít phút.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TrangThai(int id, CarWashFirmwareStatus trangThai, string? maThietBi, CancellationToken ct)
    {
        if (!Enum.IsDefined(trangThai)) return BadRequest();
        var error = await _firmware.SetStatusAsync(id, trangThai, maThietBi, ct);
        if (error != null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index));
        }
        var label = Label(trangThai);
        _audit.Add("Đổi trạng thái chương trình tủ rửa xe", $"#{id} → {label}{(trangThai == CarWashFirmwareStatus.ThuNghiem ? $" ({maThietBi})" : "")}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = trangThai switch
        {
            CarWashFirmwareStatus.ThuNghiem => "Đã bật thử nghiệm. Tủ được chọn sẽ tự cập nhật khi nghỉ đủ 2 phút.",
            CarWashFirmwareStatus.PhatHanh => "Đã phát hành. Mọi tủ có chương trình cũ hơn sẽ tự cập nhật khi nghỉ.",
            _ => $"Đã chuyển sang \"{label}\".",
        };
        return RedirectToAction(nameof(Index));
    }

    public static string Label(CarWashFirmwareStatus s) => s switch
    {
        CarWashFirmwareStatus.Nhap => "Chưa phát",
        CarWashFirmwareStatus.ThuNghiem => "Thử nghiệm",
        CarWashFirmwareStatus.PhatHanh => "Phát hành",
        _ => "Đã ngừng",
    };

    private static async Task<byte[]> ReadAsync(IFormFile f, CancellationToken ct)
    {
        using var ms = new MemoryStream((int)f.Length);
        await f.CopyToAsync(ms, ct);
        return ms.ToArray();
    }
}
