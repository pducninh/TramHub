using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class BaoCaoBanViewModel
{
    public PosSalesReport R { get; set; } = null!;
    /// <summary>"" = mọi quầy / quán của chủ trạm; còn lại là <see cref="BanHangController.SellerKey(int,int?)"/>.</summary>
    public string Chon { get; set; } = "";
    public List<(string Ma, string Ten)> NoiBan { get; set; } = new();
    public string TenNoiBan { get; set; } = "";
    public List<PosVoid> SuaDon { get; set; } = new();
}

/// <summary>Báo cáo bán hàng: doanh thu, lãi gộp theo ngày / giờ / món / nhóm / người thu. Chủ trạm; quản lý quán chỉ quán mình.</summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos)]
public class BaoCaoBanController : Controller
{
    private readonly AppDbContext _db;
    private readonly PosAccess _access;

    public BaoCaoBanController(AppDbContext db, PosAccess access)
    {
        _db = db;
        _access = access;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? ky, string? tu, string? den, string? chon, CancellationToken ct) =>
        await BuildAsync(ky, tu, den, chon, ct) is { } vm ? View(vm) : Forbid();

    [HttpGet]
    public async Task<IActionResult> Excel(string? ky, string? tu, string? den, string? chon, CancellationToken ct) =>
        await BuildAsync(ky, tu, den, chon, ct) is not { } vm ? Forbid()
            : File(PosSalesReports.ToExcel(vm.R, vm.TenNoiBan), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"bao-cao-ban-hang-{vm.R.Ky.Tu:yyyyMMdd}-{vm.R.Ky.Den:yyyyMMdd}.xlsx");

    private async Task<BaoCaoBanViewModel?> BuildAsync(string? ky, string? tu, string? den, string? chon, CancellationToken ct)
    {
        static DateTime? Ngay(string? s) => DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is > 2000 and < 2100 ? d : null;
        var managed = await _access.ManagedShopIdsAsync(ct);
        if (managed is { Count: 0 }) return null;
        var sellers = (await _access.SellersAsync(ct)).Where(s => managed == null || (s.ShopId is int q && managed.Contains(q))).ToList();
        if (managed != null && sellers.Count == 0) return null;
        var noi = sellers.Select(s => (BanHangController.SellerKey(s.StationId, s.ShopId), $"{s.Ten} · {s.TenTram}" + (managed == null && !s.CuaChuTram ? " (quán đối tác)" : ""))).ToList();
        if (managed == null) noi.Insert(0, ("", "Tất cả của chủ trạm"));
        if (noi.All(n => n.Item1 != (chon ?? ""))) chon = noi[0].Item1;
        chon ??= "";
        var se = chon == "" ? null : sellers.First(s => BanHangController.SellerKey(s.StationId, s.ShopId) == chon);

        var p = PosSalesReports.Period(ky, Ngay(tu), Ngay(den), DateTime.Today);
        var het = p.Den.AddDays(1);
        // Tất cả của chủ trạm: tiền của quán đối tác không phải doanh thu của chủ trạm.
        IQueryable<PosOrder> Don(DateTime a, DateTime b) => _db.PosOrders.AsNoTracking()
            .Where(o => o.TrangThai == PosOrderStatus.DaThanhToan && o.ThanhToanLuc >= a && o.ThanhToanLuc < b)
            .Where(se == null ? o => o.ShopId == null || o.Shop!.LaCuaChuTram : o => o.StationId == se.StationId && o.ShopId == se.ShopId);
        var orders = await Don(p.Tu, het).Include(o => o.Lines).AsSplitQuery().ToListAsync(ct);
        var truoc = await Don(p.TruocTu, p.TruocDen.AddDays(1)).GroupBy(o => 1)
            .Select(g => new PosPeriodTotal(g.Count(), g.Sum(o => o.TongTien), g.Sum(o => o.TienMat), g.Sum(o => o.ChuyenKhoan), g.Sum(o => o.TienTruBangDiem))).FirstOrDefaultAsync(ct);
        var nhom = await _db.PosProducts.AsNoTracking().Select(x => new { x.Id, x.Nhom }).ToDictionaryAsync(x => x.Id, x => x.Nhom, ct);
        var voids = _db.PosVoids.AsNoTracking().Where(v => v.Luc >= p.Tu && v.Luc < het)
            .Where(se == null ? v => v.ShopId == null || _db.PosShops.Any(s => s.Id == v.ShopId && s.LaCuaChuTram) : v => v.StationId == se.StationId && v.ShopId == se.ShopId);
        return new BaoCaoBanViewModel
        {
            R = PosSalesReports.Build(p, orders, truoc ?? PosPeriodTotal.Empty, nhom), Chon = chon, NoiBan = noi,
            TenNoiBan = noi.First(n => n.Item1 == chon).Item2, SuaDon = await voids.ToListAsync(ct),
        };
    }
}
