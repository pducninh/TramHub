using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class KhoViewModel
{
    public PosSeller Seller { get; set; } = null!;
    public List<PosSeller> Sellers { get; set; } = new();
    /// <summary>Món đang theo dõi kho, <see cref="PosProduct.TonKho"/> đã điền.</summary>
    public List<PosProduct> Mon { get; set; } = new();
    public List<PosPurchase> PhieuNhap { get; set; } = new();
    public IEnumerable<PosProduct> SapHet => Mon.Where(p => p.DangBan && PosStockRules.SapHet(p, p.TonKho ?? 0));
    public decimal GiaTri => Mon.Sum(p => Math.Max(0, p.TonKho ?? 0) * (p.GiaVon ?? 0));
}

public class NhapHangDong
{
    public int? Mon { get; set; }
    public string? SoLuong { get; set; }
    public string? Tien { get; set; }
}

public class NhapHangViewModel
{
    public PosSeller Seller { get; set; } = null!;
    public List<PosProduct> Mon { get; set; } = new();
    public List<NhapHangDong> Dong { get; set; } = new();
    public string? NhaCungCap { get; set; }
    public bool GhiSoChi { get; set; } = true;
}

public class KhoMonViewModel
{
    public PosSeller Seller { get; set; } = null!;
    public PosProduct Mon { get; set; } = null!;
    public List<PosStockMove> SoKho { get; set; } = new();
}

/// <summary>Kho hàng đếm được (chai, lon, bánh): tồn, nhập hàng, kiểm kho, hao hụt. Chủ trạm; quản lý quán chỉ quán mình.</summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos)]
public class KhoController : Controller
{
    private readonly AppDbContext _db;
    private readonly PosAccess _access;
    private readonly AuditWriter _audit;

    public KhoController(AppDbContext db, PosAccess access, AuditWriter audit)
    {
        _db = db;
        _access = access;
        _audit = audit;
    }

    private string Nguoi => User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "";
    private int TenantId => _db.CurrentTenantId ?? 0;

    private async Task<List<PosSeller>> SellersAsync(CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        return (await _access.SellersAsync(ct)).Where(s => managed == null || (s.ShopId is int q && managed.Contains(q))).ToList();
    }

    private async Task<PosSeller?> SellerAsync(int tram, int? quan, CancellationToken ct) => PosSellers.Find(await SellersAsync(ct), tram, quan);

    private async Task<List<PosProduct>> ProductsAsync(PosSeller se, CancellationToken ct)
    {
        var mon = await PosInventory.ProductsOf(_db, se.StationId, se.ShopId).AsNoTracking().OrderBy(p => p.Nhom).ThenBy(p => p.ThuTu).ThenBy(p => p.Ten).ToListAsync(ct);
        var ton = await _db.PosStocks.AsNoTracking().Where(s => s.StationId == se.StationId).ToDictionaryAsync(s => s.ProductId, s => s.Ton, ct);
        foreach (var p in mon) p.TonKho = p.TheoDoiKho ? ton.GetValueOrDefault(p.Id) : null;
        return mon;
    }

    private RedirectToActionResult Ve(int tram, int? quan) => RedirectToAction(nameof(Index), new { tram, quan });

    [HttpGet]
    public async Task<IActionResult> Index(int? tram, int? quan, CancellationToken ct)
    {
        var sellers = await SellersAsync(ct);
        if (sellers.Count == 0) return _access.LaChuTram ? RedirectToAction("Index", "BanHang") : Forbid();
        var se = (tram is int t ? PosSellers.Find(sellers, t, quan) : sellers.FirstOrDefault(s => quan != null && s.ShopId == quan)) ?? sellers[0];
        await PosInventory.CatchUpAsync(_db, se.StationId, se.ShopId, ct);
        return View(new KhoViewModel
        {
            Seller = se, Sellers = sellers, Mon = (await ProductsAsync(se, ct)).Where(p => p.TheoDoiKho).ToList(),
            PhieuNhap = await _db.PosPurchases.AsNoTracking().Include(p => p.Lines).ThenInclude(l => l.Product)
                .Where(p => p.StationId == se.StationId && p.ShopId == se.ShopId).OrderByDescending(p => p.Id).Take(20).ToListAsync(ct),
        });
    }

    [HttpGet]
    public async Task<IActionResult> Nhap(int tram, int? quan, int? mon, CancellationToken ct)
    {
        if (await SellerAsync(tram, quan, ct) is not { } se) return Forbid();
        return View(new NhapHangViewModel { Seller = se, Mon = await ProductsAsync(se, ct), Dong = mon == null ? [] : [new() { Mon = mon }] });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Nhap(int tram, int? quan, NhapHangViewModel f, CancellationToken ct)
    {
        if (await SellerAsync(tram, quan, ct) is not { } se) return Forbid();
        var dong = f.Dong.Where(d => d.Mon != null || !string.IsNullOrWhiteSpace(d.SoLuong) || !string.IsNullOrWhiteSpace(d.Tien)).Take(PosStockRules.MaxDongNhap + 1).ToList();
        string? loi = null;
        var items = new List<PosPurchaseItem>();
        for (var i = 0; i < dong.Count; i++)
        {
            var sl = PosStockRules.ParseQty(dong[i].SoLuong);
            var tien = PosRules.ParseVnd(dong[i].Tien);
            if (dong[i].Mon is not int id) loi ??= $"Dòng {i + 1}: chọn món.";
            else if (sl is null or 0) loi ??= $"Dòng {i + 1}: nhập số lượng, VD: 24.";
            else if (tien == null) loi ??= $"Dòng {i + 1}: nhập tổng tiền đã trả, hàng được tặng thì nhập 0.";
            else items.Add(new(id, sl.Value, tien.Value));
        }
        if (loi == null)
        {
            // Quán của người khác: tiền hàng không phải khoản chi của chủ trạm.
            var r = await PosInventory.PurchaseAsync(_db, TenantId, se.StationId, se.ShopId, items, f.NhaCungCap, f.GhiSoChi && se.CuaChuTram && _access.LaChuTram, Nguoi, ct);
            if (r.Ok)
            {
                _audit.Add("Nhập hàng bán", $"{se.Ten} · {se.TenTram}: {items.Count} món, {PosRules.Money(r.Value!.TongTien)}");
                await _db.SaveChangesAsync(ct);
                TempData["Success"] = $"Đã nhập {items.Count} món, tổng {PosRules.Money(r.Value!.TongTien)}." + (r.Value.CashEntryId != null ? " Đã ghi vào sổ thu chi." : "");
                return Ve(tram, quan);
            }
            loi = r.Error;
        }
        TempData["Error"] = loi;
        ModelState.Clear();
        return View(new NhapHangViewModel { Seller = se, Mon = await ProductsAsync(se, ct), Dong = dong, NhaCungCap = f.NhaCungCap, GhiSoChi = f.GhiSoChi });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> HuyNhap(int id, CancellationToken ct)
    {
        var p = await _db.PosPurchases.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return NotFound();
        if (await SellerAsync(p.StationId, p.ShopId, ct) == null) return Forbid();
        // Phiếu có khoản chi trong sổ của chủ trạm thì chỉ chủ trạm hủy.
        if (p.CashEntryId != null && !_access.LaChuTram)
        {
            TempData["Error"] = "Phiếu nhập này đã ghi vào sổ thu chi. Chỉ chủ trạm hủy được.";
            return Ve(p.StationId, p.ShopId);
        }
        var r = await PosInventory.CancelPurchaseAsync(_db, id, Nguoi, ct);
        if (r.Ok)
        {
            _audit.Add("Hủy phiếu nhập hàng", $"Phiếu {id} – {PosRules.Money(p.TongTien)}");
            await _db.SaveChangesAsync(ct);
        }
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? "Đã hủy phiếu nhập và trừ lại số hàng." + (p.CashEntryId != null ? " Khoản chi trong sổ thu chi cũng đã xóa." : "") : r.Error;
        return Ve(p.StationId, p.ShopId);
    }

    [HttpGet]
    public async Task<IActionResult> KiemKho(int tram, int? quan, CancellationToken ct)
    {
        if (await SellerAsync(tram, quan, ct) is not { } se) return Forbid();
        await PosInventory.CatchUpAsync(_db, se.StationId, se.ShopId, ct);
        return View(new KhoViewModel { Seller = se, Mon = (await ProductsAsync(se, ct)).Where(p => p.TheoDoiKho).ToList() });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> KiemKho(int tram, int? quan, Dictionary<int, int> daXem, Dictionary<int, string?> dem, string? ghiChu, CancellationToken ct)
    {
        if (await SellerAsync(tram, quan, ct) == null) return Forbid();
        var kq = new Dictionary<int, (int, int)>();
        foreach (var (id, s) in dem.Where(x => !string.IsNullOrWhiteSpace(x.Value)))
        {
            if (!daXem.TryGetValue(id, out var xem)) continue;
            kq[id] = (xem, PosStockRules.ParseQty(s) ?? -1);
        }
        var r = await PosInventory.CountAsync(_db, TenantId, tram, quan, kq, ghiChu, Nguoi, ct);
        TempData[r.Ok ? "Success" : "Error"] = !r.Ok ? r.Error + " Chưa lưu gì, mời nhập lại." : r.Value == 0 ? $"Đã kiểm {kq.Count} món, số đếm khớp hết." : $"Đã kiểm {kq.Count} món, sửa lại số còn của {r.Value} món.";
        if (!r.Ok) return RedirectToAction(nameof(KiemKho), new { tram, quan });
        _audit.Add("Kiểm kho", $"{kq.Count} món, lệch {r.Value} món");
        await _db.SaveChangesAsync(ct);
        return Ve(tram, quan);
    }

    [HttpGet]
    public async Task<IActionResult> Mon(int tram, int? quan, int id, CancellationToken ct)
    {
        if (await SellerAsync(tram, quan, ct) is not { } se) return Forbid();
        if ((await ProductsAsync(se, ct)).FirstOrDefault(p => p.Id == id) is not { TheoDoiKho: true } p) return NotFound();
        return View(new KhoMonViewModel
        {
            Seller = se, Mon = p,
            SoKho = await _db.PosStockMoves.AsNoTracking().Where(m => m.StationId == tram && m.ProductId == id).OrderByDescending(m => m.Id).Take(100).ToListAsync(ct),
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> HaoHut(int tram, int? quan, int id, string? soLuong, string? lyDo, CancellationToken ct)
    {
        if (await SellerAsync(tram, quan, ct) == null) return Forbid();
        var sl = PosStockRules.ParseQty(soLuong) ?? 0;
        var r = await PosInventory.WasteAsync(_db, TenantId, tram, quan, id, sl, lyDo, Nguoi, ct);
        if (r.Ok)
        {
            _audit.Add("Ghi hàng hỏng, hao hụt", $"Món {id}: {sl} – {lyDo}");
            await _db.SaveChangesAsync(ct);
        }
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? $"Đã trừ {sl}, còn {r.Value}." : r.Error;
        return RedirectToAction(nameof(Mon), new { tram, quan, id });
    }
}
