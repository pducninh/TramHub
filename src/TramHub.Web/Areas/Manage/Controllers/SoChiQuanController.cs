using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class SoChiQuanViewModel
{
    public PosSeller Quan { get; set; } = null!;
    public List<PosSeller> CacQuan { get; set; } = [];
    public DateTime Thang { get; set; }
    public PosShopBook So { get; set; } = null!;
    public DateTime NgayMacDinh { get; set; }
}

/// <summary>Sổ thu chi của quán đối tác. CHỈ quản lý quán: lương, mặt bằng là chuyện riêng của quán, chủ trạm không xem được.</summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos)]
public class SoChiQuanController : Controller
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly PosAccess _access;

    public SoChiQuanController(AppDbContext db, ITenantContext tenant, PosAccess access)
    {
        _db = db;
        _tenant = tenant;
        _access = access;
    }

    private PosActor Toi => new(User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Quản lý quán", _tenant.UserId);

    private async Task<List<PosSeller>> CacQuanAsync(CancellationToken ct) =>
        await _access.ManagedShopIdsAsync(ct) is { } m
            ? (await _access.SellersAsync(ct)).Where(s => s.ShopId is int q && !s.CuaChuTram && m.Contains(q)).ToList()
            : [];

    public async Task<IActionResult> Index(int? quan, string? thang, CancellationToken ct)
    {
        var ds = await CacQuanAsync(ct);
        if (ds.Count == 0) return Forbid();
        var se = ds.FirstOrDefault(s => s.ShopId == quan) ?? ds[0];
        var tu = SoThuChiController.ParseMonth(thang);
        var nay = DateTime.Today;
        return View(new SoChiQuanViewModel
        {
            Quan = se, CacQuan = ds, Thang = tu,
            So = await PosShopBooks.LoadAsync(_db, se.ShopId!.Value, tu, ct),
            NgayMacDinh = nay >= tu && nay < tu.AddMonths(1) ? nay : tu < nay ? tu.AddMonths(1).AddDays(-1) : nay,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Them(int quan, PosExpenseKind loai, string? soTien, DateTime ngay, string? ghiChu, CancellationToken ct)
    {
        if (!(await CacQuanAsync(ct)).Any(s => s.ShopId == quan)) return Forbid();
        var r = await PosShopBooks.AddAsync(_db, quan, loai, PosRules.ParseVnd(soTien), ngay, ghiChu, false, Toi, DateTime.Now, ct);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? $"Đã ghi chi {PosRules.Money(r.Value!.SoTien)}." : r.Error;
        return RedirectToAction(nameof(Index), new { quan, thang = r.Ok ? ngay.ToString("yyyy-MM") : null });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Xoa(int quan, long id, string? thang, CancellationToken ct)
    {
        if (!(await CacQuanAsync(ct)).Any(s => s.ShopId == quan)) return Forbid();
        var r = await PosShopBooks.DeleteAsync(_db, quan, id, chiCuaToi: false, Toi, DateTime.Now, ct);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? "Đã xóa khoản chi." : r.Error;
        return RedirectToAction(nameof(Index), new { quan, thang });
    }
}
