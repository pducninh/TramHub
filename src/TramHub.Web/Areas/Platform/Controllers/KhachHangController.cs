using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Platform.Controllers;

public class PlatformCustomerViewModel
{
    public string? Sdt { get; set; }
    public Customer? Khach { get; set; }
    public bool DaLienKetZalo { get; set; }
    public string? MaLienKet { get; set; }
}

/// <summary>
/// Super Admin cấp mã liên kết Zalo cho khách dùng nhiều chuỗi trạm (nhân viên từng trạm bị chặn cấp để bảo vệ ví chéo
/// chủ đầu tư). Chỉ tìm đúng số điện thoại đầy đủ, không liệt kê khách.
/// </summary>
[Area("Platform"), Authorize(Policy = Policies.SuperAdmin)]
public class KhachHangController : Controller
{
    private readonly SystemDbFactory _dbf;
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly ZaloLinkService _links;

    public KhachHangController(SystemDbFactory dbf, AppDbContext db, AuditWriter audit, ZaloLinkService links)
    {
        _dbf = dbf;
        _db = db;
        _audit = audit;
        _links = links;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? sdt) => View(await LoadAsync(sdt));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CapMa(string? sdt)
    {
        var vm = await LoadAsync(sdt);
        if (vm.Khach == null) return RedirectToAction(nameof(Index), new { sdt });
        if (!vm.Khach.DangHoatDong)
        {
            TempData["Error"] = "Tài khoản khách đang bị khóa.";
            return RedirectToAction(nameof(Index), new { sdt });
        }
        vm.MaLienKet = await _links.CreateCodeAsync(vm.Khach.Id, null);
        _audit.Add("Cấp mã liên kết Zalo cho khách", vm.Khach.SoDienThoai);
        await _db.SaveChangesAsync();
        return View(nameof(Index), vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GoLienKet(string? sdt)
    {
        var vm = await LoadAsync(sdt);
        if (vm.Khach != null)
        {
            await _links.UnlinkCustomerAsync(vm.Khach.Id);
            _audit.Add("Gỡ liên kết Zalo của khách", vm.Khach.SoDienThoai);
            await _db.SaveChangesAsync();
            TempData["Success"] = "Đã gỡ liên kết Zalo của khách.";
        }
        return RedirectToAction(nameof(Index), new { sdt });
    }

    private async Task<PlatformCustomerViewModel> LoadAsync(string? sdt)
    {
        var vm = new PlatformCustomerViewModel { Sdt = sdt };
        if (TextNormalizer.Phone(sdt) is not { } phone) return vm;
        await using var db = _dbf.Create();
        var khach = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.SoDienThoai == phone);
        if (khach == null) return vm;
        vm.Khach = khach;
        vm.DaLienKetZalo = await db.ZaloFollowers.AnyAsync(f => f.CustomerId == khach.Id);
        return vm;
    }
}
