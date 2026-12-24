using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class DoiSoatQuanRow
{
    public PosShop Shop { get; set; } = null!;
    /// <summary>Số liệu tính theo dữ liệu hiện tại.</summary>
    public PosShopSettlement Kq { get; set; } = null!;
    /// <summary>Đã chốt (đã thanh toán) tháng này chưa.</summary>
    public PosShopPayout? DaChot { get; set; }
}

public class DoiSoatQuanViewModel
{
    public DateTime Thang { get; set; }
    public int GiaTriMotDiemVnd { get; set; }
    public List<DoiSoatQuanRow> Rows { get; set; } = new();
    public bool LaChuTram { get; set; }
    public bool ChotDuoc { get; set; }
}

/// <summary>
/// Đối soát điểm hằng tháng với quán của chủ khác: khách trả bằng điểm / nhận quà đổi điểm ở quán → chủ trạm trả quán;
/// quán cộng điểm cho khách → quán trả chủ trạm. Chủ đầu tư xem mọi quán và chốt "đã thanh toán" (tự ghi sổ thu chi);
/// quản lý quán chỉ xem quán mình. Tiền điểm trừ lấy theo hóa đơn (giá trị điểm lúc bán).
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos)]
public class DoiSoatQuanController : Controller
{
    private readonly AppDbContext _db;
    private readonly PosAccess _access;
    private readonly AuditWriter _audit;

    public DoiSoatQuanController(AppDbContext db, PosAccess access, AuditWriter audit)
    {
        _db = db;
        _access = access;
        _audit = audit;
    }

    private static DateTime MonthOf(string? thang) =>
        DateTime.TryParseExact(thang, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m)
            ? m : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);

    public async Task<IActionResult> Index(string? thang, CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        if (managed is { Count: 0 }) return Forbid();
        var from = MonthOf(thang);
        var shops = await _db.PosShops.AsNoTracking().Include(s => s.Station)
            .Where(s => !s.LaCuaChuTram).OrderBy(s => s.Station!.TenTram).ThenBy(s => s.Ten).ToListAsync(ct);
        if (managed != null) shops = shops.Where(s => managed.Contains(s.Id)).ToList();

        var gia = await PointValue.CurrentAsync(_db, ct);
        var kq = await SettleAsync(shops, from, gia, ct);
        var ids = shops.Select(s => s.Id).ToList();
        var chot = await _db.PosShopPayouts.AsNoTracking().Where(p => ids.Contains(p.ShopId) && p.Thang == from).ToDictionaryAsync(p => p.ShopId, ct);
        return View(new DoiSoatQuanViewModel
        {
            Thang = from,
            GiaTriMotDiemVnd = gia,
            LaChuTram = managed == null,
            ChotDuoc = PosShopRules.CanClose(from, DateTime.Today),
            Rows = shops.Select(s => new DoiSoatQuanRow { Shop = s, Kq = kq[s.Id], DaChot = chot.GetValueOrDefault(s.Id) }).ToList(),
        });
    }

    /// <summary>Chủ đầu tư chốt tháng với một quán: lưu số liệu lúc chốt + tự ghi khoản chi / thu vào sổ thu chi của trạm.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Chot(int shopId, string thang, string? ghiChu, CancellationToken ct)
    {
        var from = MonthOf(thang);
        var back = RedirectToAction(nameof(Index), new { thang = from.ToString("yyyy-MM") });
        if (!PosShopRules.CanClose(from, DateTime.Today))
        {
            TempData["Error"] = "Chỉ chốt được tháng đã kết thúc.";
            return back;
        }
        var shop = await _db.PosShops.AsNoTracking().FirstOrDefaultAsync(s => s.Id == shopId && !s.LaCuaChuTram, ct);
        if (shop == null) return NotFound();
        if (await _db.PosShopPayouts.AnyAsync(p => p.ShopId == shopId && p.Thang == from, ct))
        {
            TempData["Error"] = "Tháng này đã chốt với quán rồi.";
            return back;
        }

        var gia = await PointValue.CurrentAsync(_db, ct);
        var k = (await SettleAsync([shop], from, gia, ct))[shop.Id];
        CashEntry? entry = null;
        if (k.ChuTramTraQuan != 0)
        {
            var traQuan = k.ChuTramTraQuan > 0;
            entry = new CashEntry
            {
                StationId = shop.StationId,
                Ngay = DateTime.Today,
                Loai = traQuan ? CashKind.Chi : CashKind.Thu,
                DanhMuc = traQuan ? CashCategory.KhuyenMaiQua : CashCategory.ThuKhac,
                SoTien = Math.Abs(k.ChuTramTraQuan),
                GhiChu = Cut($"Đối soát điểm {shop.Ten} tháng {from:MM/yyyy}" + (traQuan ? " (trả quán)" : " (quán trả)"), 300),
                NguoiTao = Cut(User.Identity?.Name, 150),
            };
            _db.CashEntries.Add(entry);
        }
        var payout = new PosShopPayout
        {
            ShopId = shop.Id, Thang = from, SoDon = k.SoDon, DoanhThu = k.DoanhThu,
            DiemTru = k.DiemTru, TienTruBangDiem = k.TienTruBangDiem, DiemCong = k.DiemCong, TienDiemCong = k.TienDiemCong,
            SoQua = k.SoQua, TienQua = k.TienQua, GiaTriMotDiemVnd = gia, SoTien = k.ChuTramTraQuan,
            GhiChu = Cut(ghiChu, 300), NguoiChot = Cut(User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name, 150),
        };
        _db.PosShopPayouts.Add(payout);
        _audit.Add("Chốt đối soát quán", $"{shop.Ten} – {from:MM/yyyy} – {(k.ChuTramTraQuan >= 0 ? "trả quán" : "quán trả")} {PosRules.Money(Math.Abs(k.ChuTramTraQuan))}");
        await _db.SaveChangesAsync(ct);
        if (entry != null)
        {
            payout.CashEntryId = entry.Id;
            await _db.SaveChangesAsync(ct);
        }
        TempData["Success"] = $"Đã chốt tháng {from:MM/yyyy} với {shop.Ten}"
            + (entry != null ? $" và ghi {(entry.Loai == CashKind.Chi ? "khoản chi" : "khoản thu")} {PosRules.Money(entry.SoTien)} vào sổ thu chi." : ".");
        return back;
    }

    /// <summary>Hủy chốt (nhập nhầm): xóa bản chốt và bút toán sổ thu chi đã tự tạo.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> HuyChot(int id, CancellationToken ct)
    {
        var p = await _db.PosShopPayouts.Include(x => x.Shop).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return NotFound();
        if (p.CashEntryId is long cid && await _db.CashEntries.FirstOrDefaultAsync(e => e.Id == cid, ct) is { } e)
            _db.CashEntries.Remove(e);
        _db.PosShopPayouts.Remove(p);
        _audit.Add("Hủy chốt đối soát quán", $"{p.Shop?.Ten} – {p.Thang:MM/yyyy} – {PosRules.Money(p.SoTien)}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã hủy chốt tháng {p.Thang:MM/yyyy} với {p.Shop?.Ten} (xóa cả khoản trong sổ thu chi).";
        return RedirectToAction(nameof(Index), new { thang = p.Thang.ToString("yyyy-MM") });
    }

    /// <summary>
    /// Gom số liệu đối soát: hóa đơn đã thu của quán (module Bán hàng) + quà đổi điểm khách đã nhận tại quán (module Tích điểm).
    /// Nơi ghép hai module là tầng Web — module không tham chiếu nhau.
    /// </summary>
    private async Task<Dictionary<int, PosShopSettlement>> SettleAsync(List<PosShop> shops, DateTime from, int gia, CancellationToken ct)
    {
        var to = from.AddMonths(1);
        var ids = shops.Select(s => s.Id).ToList();
        var orders = await _db.PosOrders.AsNoTracking()
            .Where(o => o.ShopId != null && ids.Contains(o.ShopId.Value) && o.TrangThai == PosOrderStatus.DaThanhToan
                        && o.ThanhToanLuc >= from && o.ThanhToanLuc < to)
            .ToListAsync(ct);
        var gifts = await _db.Redemptions.AsNoTracking()
            .Where(r => r.TrangThai == RedemptionStatus.DaDung && r.DungLuc >= from && r.DungLuc < to
                        && r.Reward!.QuanId != null && ids.Contains(r.Reward.QuanId.Value))
            .Select(r => new { QuanId = r.Reward!.QuanId!.Value, r.SoDiem, r.Reward.TraQuanVnd })
            .ToListAsync(ct);
        return shops.ToDictionary(s => s.Id, s =>
        {
            var g = gifts.Where(x => x.QuanId == s.Id).ToList();
            return PosShopRules.Settle(s, orders, gia, g.Count, g.Sum(x => x.TraQuanVnd ?? x.SoDiem * (decimal)gia));
        });
    }

    private static string? Cut(string? s, int max) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length <= max ? s.Trim() : s.Trim()[..max];
}
