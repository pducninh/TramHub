using System.Collections.Concurrent;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.CarWash;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>
/// Hướng dẫn lắp tủ rửa xe ngay trong trang quản lý: tổng quan các bước, ba trang hướng dẫn gốc ở
/// <c>docs/iot/esp32-carwash</c> (nhúng vào bản build) và tệp chương trình .ino đã điền sẵn máy chủ + khóa kiểm chữ ký.
/// </summary>
// Super Admin cũng vào được (không thuộc chủ đầu tư nào: thấy khoang cần nạp dây của mọi chủ đầu tư).
[Area("Manage"), Authorize(Policy = Policies.LapTuRuaXe), RequireModule(SourceModule.CarWash)]
public class LapTuRuaXeController : Controller
{
    private static readonly ConcurrentDictionary<string, string?> Cache = new();

    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly CarWashOptions _options;
    private readonly SiteOptions _site;

    public LapTuRuaXeController(AppDbContext db, StationScope scope, CarWashOptions options, SiteOptions site)
    {
        _db = db;
        _scope = scope;
        _options = options;
        _site = site;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var allowed = await _scope.AllowedStationIdsAsync();
        var q = _db.CarWashBays.AsNoTracking().Include(b => b.Station).AsQueryable();
        if (allowed != null) q = q.Where(b => allowed.Contains(b.StationId));
        var bays = await q.OrderBy(b => b.Station!.TenTram).ThenBy(b => b.TenKhoang).ToListAsync(ct);

        var ino = Resource(CarWashInstallGuide.TepChuongTrinh);
        return View(new CarWashInstallViewModel
        {
            PhienBan = ino == null ? null : CarWashInstallGuide.VersionOf(ino),
            CoKhoaKiemChuKy = CarWashInstallGuide.PemLines(_options.FirmwarePublicKeyPem) != null,
            MayChu = _site.PublicUrl.TrimEnd('/'),
            CanNapDay = bays.Where(b => !CarWashFirmwareRules.CoTheCapNhatTuXa(b.FirmwareVersion))
                .Select(b => new CarWashInstallBay(b.Station?.TenTram ?? "", b.TenKhoang, b.MaThietBi, b.FirmwareVersion))
                .ToList(),
            TongKhoang = bays.Count,
        });
    }

    /// <summary>Một trang hướng dẫn gốc (chỉ tên tệp trong danh sách cho phép).</summary>
    [HttpGet]
    public IActionResult Trang(string? tep)
    {
        if (!CarWashInstallGuide.LaTrang(tep)) return NotFound();
        var html = Resource(tep!);
        if (html == null) return NotFound();

        var page = CarWashInstallGuide.RenderPage(
            html,
            t => Url.Action(nameof(Trang), new { tep = t })!,
            Url.Action(nameof(Index))!,
            _site.PublicUrl,
            Url.Content("~/css/tokens.css"));
        return Content(page, "text/html; charset=utf-8");
    }

    /// <summary>Tệp chương trình ESP32 để nạp dây: trống Wi-Fi / mã / khóa tủ, đúng máy chủ, có khóa kiểm chữ ký.</summary>
    [HttpGet]
    public IActionResult ChuongTrinh()
    {
        var ino = Resource(CarWashInstallGuide.TepChuongTrinh);
        if (ino == null) return NotFound();
        var text = CarWashInstallGuide.RenderIno(ino, _site.PublicUrl, _options.FirmwarePublicKeyPem);
        // Arduino IDE bắt buộc .ino nằm trong thư mục cùng tên; trình duyệt tải về một tệp, người dùng tự đặt vào thư mục.
        return File(Encoding.UTF8.GetBytes(text), "text/plain; charset=utf-8", CarWashInstallGuide.TepChuongTrinh);
    }

    private static string? Resource(string name) => Cache.GetOrAdd(name, n =>
    {
        using var stream = typeof(LapTuRuaXeController).Assembly.GetManifestResourceStream("LapTu/" + n);
        if (stream == null) return null;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    });
}
