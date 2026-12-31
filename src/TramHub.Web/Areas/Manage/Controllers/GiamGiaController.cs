using System.Globalization;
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

public class PosPromotionForm
{
    public int? Id { get; set; }
    public int? Quan { get; set; }
    public int? Tram { get; set; }
    public string? Ten { get; set; }
    public bool LaPhuThu { get; set; }
    public string? Ma { get; set; }
    /// <summary>true = mức theo phần trăm.</summary>
    public bool TheoPhanTram { get; set; } = true;
    public string? Muc { get; set; }
    public string? ToiDa { get; set; }
    public string? DonToiThieu { get; set; }
    public string? TuNgay { get; set; }
    public string? DenNgay { get; set; }
    public string? TuGio { get; set; }
    public string? DenGio { get; set; }
    public List<int> Thu { get; set; } = new();
    public string? SoLuot { get; set; }
}

public class PosPromotionsViewModel
{
    public int? Quan { get; set; }
    public List<PosPlace> NoiBan { get; set; } = new();
    public List<Station> Trams { get; set; } = new();
    public List<PosPromotion> Items { get; set; } = new();
    /// <summary>Số hóa đơn chưa hủy đã dùng từng chương trình.</summary>
    public Dictionary<int, int> DaDung { get; set; } = new();
    public PosPromotionForm Form { get; set; } = new();
}

/// <summary>Chương trình giảm giá, mã giảm giá, phụ thu của quầy (chủ trạm) hoặc quán (chủ trạm / quản lý quán).</summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos)]
public class GiamGiaController : Controller
{
    private readonly AppDbContext _db;
    private readonly PosAccess _access;
    private readonly AuditWriter _audit;

    public GiamGiaController(AppDbContext db, PosAccess access, AuditWriter audit)
    {
        _db = db;
        _access = access;
        _audit = audit;
    }

    public async Task<IActionResult> Index(int? quan, int? sua, string? mau, CancellationToken ct)
    {
        var noi = await _access.PlacesAsync(ct);
        if (noi.Count == 0) return Forbid();
        if (noi.All(n => n.Quan != quan)) quan = noi[0].Quan;
        var p = sua == null ? null : await _db.PosPromotions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sua && x.ShopId == quan, ct);
        return await ScreenAsync(quan, noi, p != null ? ToForm(p) : Template(mau), ct);
    }

    private async Task<IActionResult> ScreenAsync(int? quan, List<PosPlace> noi, PosPromotionForm form, CancellationToken ct)
    {
        form.Quan = quan;
        var items = await _db.PosPromotions.AsNoTracking().Include(p => p.Station).Where(p => p.ShopId == quan)
            .OrderByDescending(p => p.DangBat).ThenByDescending(p => p.Id).ToListAsync(ct);
        var ids = items.Select(p => (int?)p.Id).ToList();
        return View(nameof(Index), new PosPromotionsViewModel
        {
            Quan = quan, NoiBan = noi, Items = items, Form = form,
            Trams = quan != null ? [] : await _db.Stations.AsNoTracking().Where(s => s.DangHoatDong).OrderBy(s => s.TenTram).ToListAsync(ct),
            DaDung = await _db.PosOrders.Where(o => ids.Contains(o.KhuyenMaiId) && o.TrangThai != PosOrderStatus.DaHuy)
                .GroupBy(o => o.KhuyenMaiId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct),
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Luu(PosPromotionForm f, CancellationToken ct)
    {
        if (!await _access.CanConfigureAsync(f.Quan, ct)) return Forbid();
        var noi = await _access.PlacesAsync(ct);
        if (noi.All(n => n.Quan != f.Quan)) return NotFound();
        var p = f.Id is int id ? await _db.PosPromotions.FirstOrDefaultAsync(x => x.Id == id && x.ShopId == f.Quan, ct) : new PosPromotion { ShopId = f.Quan };
        if (p == null) return NotFound();

        string? loi = null;
        decimal? So(string? s, string ten)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var v = PosRules.ParseVnd(s);
            if (v is null or < 0 or > 1_000_000_000) loi ??= $"{ten} chưa đúng.";
            return v;
        }
        DateTime? Ngay(string? s) => DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        int? Gio(string? s) => TimeOnly.TryParseExact(s, ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t.Hour * 60 + t.Minute : null;

        var muc = So(f.Muc?.Replace("%", ""), "Mức giảm / phụ thu");
        p.Ten = PosTableRules.Clean(f.Ten, PosPriceRules.MaxTen) ?? "";
        p.LaPhuThu = f.LaPhuThu;
        p.Ma = f.LaPhuThu || string.IsNullOrWhiteSpace(f.Ma) ? null : PosPriceRules.NormalizeCode(f.Ma);
        if (!f.LaPhuThu && !string.IsNullOrWhiteSpace(f.Ma) && p.Ma == null) loi ??= $"Mã gồm 3 đến {PosPriceRules.MaxMa} chữ không dấu hoặc số, VD: TET10.";
        p.PhanTram = f.TheoPhanTram ? (int?)Math.Min(muc ?? 0, 1000) : null;
        p.SoTien = f.TheoPhanTram ? null : muc ?? 0;
        p.ToiDa = f.TheoPhanTram && !f.LaPhuThu && So(f.ToiDa, "Giảm tối đa") is > 0 and var td ? td : null;
        p.DonToiThieu = So(f.DonToiThieu, "Đơn tối thiểu") ?? 0;
        (p.TuNgay, p.DenNgay) = (Ngay(f.TuNgay), Ngay(f.DenNgay));
        (p.TuPhut, p.DenPhut) = (Gio(f.TuGio), Gio(f.DenGio));
        p.Thu = f.Thu.Where(d => d is >= 0 and <= 6).Distinct().Aggregate(0, (a, d) => a | (1 << d));
        if (p.Thu == 127) p.Thu = 0;
        p.SoLuot = p.Ma == null ? null : (int?)So(f.SoLuot, "Số lượt dùng");
        p.StationId = f.Quan != null ? null : f.Tram;
        if (p.StationId is int t && !await _db.Stations.AnyAsync(s => s.Id == t, ct)) loi ??= "Trạm không hợp lệ.";
        loi ??= PosPriceRules.Validate(p);
        if (loi == null && p.Ma != null && await _db.PosPromotions.AnyAsync(x => x.Ma == p.Ma && x.ShopId == p.ShopId && x.Id != p.Id, ct)) loi = $"Mã {p.Ma} đã có. Đặt mã khác.";
        if (loi != null)
        {
            _db.ChangeTracker.Clear();
            TempData["Error"] = loi;
            return await ScreenAsync(f.Quan, noi, f, ct);
        }
        if (f.Id == null) _db.PosPromotions.Add(p);
        _audit.Add(f.Id == null ? "Thêm giảm giá / phụ thu" : "Sửa giảm giá / phụ thu", $"{p.Ten} – {PosPriceRules.Level(p)} – {PosPriceRules.When(p)}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã lưu \"{p.Ten}\".";
        return RedirectToAction(nameof(Index), new { quan = f.Quan });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BatTat(int id, bool xoa, CancellationToken ct)
    {
        var p = await _db.PosPromotions.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return NotFound();
        if (!await _access.CanConfigureAsync(p.ShopId, ct)) return Forbid();
        if (xoa) _db.PosPromotions.Remove(p);
        else p.DangBat = !p.DangBat;
        _audit.Add(xoa ? "Xóa giảm giá / phụ thu" : p.DangBat ? "Bật giảm giá / phụ thu" : "Tắt giảm giá / phụ thu", p.Ten);
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã {(xoa ? "xóa" : p.DangBat ? "bật" : "tắt")} \"{p.Ten}\".";
        return RedirectToAction(nameof(Index), new { quan = p.ShopId });
    }

    private static string? Vnd(decimal? v) => v is > 0 ? v.Value.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.') : null;
    private static string? Gio(int? m) => m is int x ? $"{x / 60:00}:{x % 60:00}" : null;

    private static PosPromotionForm ToForm(PosPromotion p) => new()
    {
        Id = p.Id, Tram = p.StationId, Ten = p.Ten, LaPhuThu = p.LaPhuThu, Ma = p.Ma, TheoPhanTram = p.PhanTram != null,
        Muc = p.PhanTram?.ToString() ?? Vnd(p.SoTien), ToiDa = Vnd(p.ToiDa), DonToiThieu = Vnd(p.DonToiThieu),
        TuNgay = p.TuNgay?.ToString("yyyy-MM-dd"), DenNgay = p.DenNgay?.ToString("yyyy-MM-dd"), TuGio = Gio(p.TuPhut), DenGio = Gio(p.DenPhut),
        Thu = Enumerable.Range(0, 7).Where(d => (p.Thu & (1 << d)) != 0).ToList(), SoLuot = p.SoLuot?.ToString(),
    };

    private static PosPromotionForm Template(string? mau) => mau switch
    {
        "gio-vang" => new() { Ten = "Giờ vàng", Muc = "20", TuGio = "14:00", DenGio = "16:00" },
        "ma" => new() { Ten = "Mã giảm giá", Ma = "GIAM10", Muc = "10", ToiDa = "30.000" },
        "phu-thu" => new() { Ten = "Phụ thu ngày lễ", LaPhuThu = true, Muc = "10" },
        _ => new(),
    };
}
