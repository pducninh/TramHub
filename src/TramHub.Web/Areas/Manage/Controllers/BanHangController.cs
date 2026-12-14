using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class CartItemInput
{
    public int ProductId { get; set; }
    public int Qty { get; set; }
}

public class PosScreenViewModel
{
    /// <summary>Quầy / quán người này được bán.</summary>
    public List<PosSeller> Sellers { get; set; } = new();
    public PosSeller? Seller { get; set; }
    public bool CoQuyenQuanLyMon { get; set; }
    public List<PosProduct> Menu { get; set; } = new();
    public List<PosOrder> ChoThanhToan { get; set; } = new();
    public int SoDonHomNay { get; set; }
    public decimal DoanhThuHomNay { get; set; }
}

public class PosPayForm
{
    public int SoDiem { get; set; }
    public string? SoDienThoai { get; set; }
    public string? Otp { get; set; }
    public PosMoneyMethod HinhThuc { get; set; } = PosMoneyMethod.TienMat;
}

public class PosPayViewModel
{
    public PosOrder Order { get; set; } = null!;
    public PosSetting Setting { get; set; } = null!;
    public PosPayForm Form { get; set; } = new();
}

public class ShopCodeViewModel
{
    public string? Ma { get; set; }
    public string? Loi { get; set; }
    public TramHub.Core.Loyalty.Redemption? Redemption { get; set; }
    public PosShop? Quan { get; set; }
    public List<TramHub.Core.Loyalty.Redemption> DungHomNay { get; set; } = new();
}

public class PosOrdersViewModel
{
    public DateTime Ngay { get; set; }
    public List<PosOrder> Orders { get; set; } = new();
    public List<PosSeller> Sellers { get; set; } = new();
    /// <summary>Bộ lọc người bán dạng "trạm-quán" (VD "3-0" quầy trạm 3, "3-7" quán 7); null = tất cả.</summary>
    public string? Chon { get; set; }
}

/// <summary>
/// Màn hình bán hàng theo người bán (quầy chủ trạm / từng quán tại trạm) + đơn khách gọi tại xe.
/// Quyền theo <see cref="PosAccess"/>: nhân viên quán CHỈ thấy quán mình.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos)]
public class BanHangController : Controller
{
    private readonly AppDbContext _db;
    private readonly PosService _pos;
    private readonly OtpService _otp;
    private readonly AuditWriter _audit;
    private readonly PosAccess _access;

    public BanHangController(AppDbContext db, PosAccess access, PosService pos, OtpService otp, AuditWriter audit)
    {
        _db = db;
        _access = access;
        _pos = pos;
        _otp = otp;
        _audit = audit;
    }

    private string NguoiThu => User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Nhân viên";

    public async Task<IActionResult> Index(int? tram, int? quan, CancellationToken ct)
    {
        var sellers = await _access.SellersAsync(ct);
        var se = (tram != null ? PosSellers.Find(sellers, tram.Value, quan) : null) ?? sellers.FirstOrDefault();
        var vm = new PosScreenViewModel { Sellers = sellers, Seller = se, CoQuyenQuanLyMon = await _access.CanManageAsync(ct) };
        if (se != null)
        {
            var tid = _db.CurrentTenantId ?? 0;
            vm.Menu = await PosService.MenuAsync(_db, tid, se.StationId, se.ShopId, ct);
            vm.ChoThanhToan = await _db.PosOrders.AsNoTracking().Include(o => o.Lines)
                .Where(o => o.StationId == se.StationId && o.ShopId == se.ShopId && o.TrangThai == PosOrderStatus.ChoThanhToan && o.TaoLuc >= DateTime.Today.AddDays(-1))
                .OrderBy(o => o.TaoLuc).ToListAsync(ct);
            var homNay = _db.PosOrders.Where(o => o.StationId == se.StationId && o.ShopId == se.ShopId && o.TrangThai == PosOrderStatus.DaThanhToan && o.ThanhToanLuc >= DateTime.Today);
            vm.SoDonHomNay = await homNay.CountAsync(ct);
            vm.DoanhThuHomNay = await homNay.SumAsync(o => (decimal?)o.TongTien, ct) ?? 0;
        }
        return View(vm);
    }

    /// <summary>Danh sách đơn chờ (trang tự tải lại để nhân viên thấy đơn khách gọi tại xe).</summary>
    [HttpGet]
    public async Task<IActionResult> ChoCount(int tram, int? quan, CancellationToken ct)
    {
        if (await _access.FindAsync(tram, quan, ct) == null) return Forbid();
        var n = await _db.PosOrders.CountAsync(o => o.StationId == tram && o.ShopId == quan && o.TrangThai == PosOrderStatus.ChoThanhToan
                                                  && o.TaoLuc >= DateTime.Today.AddDays(-1), ct);
        return Json(new { n });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Tao(int tram, int? quan, List<CartItemInput>? items, string? ghiChu, CancellationToken ct)
    {
        if (await _access.FindAsync(tram, quan, ct) == null) return Forbid();
        var st = await _db.Stations.AsNoTracking().FirstOrDefaultAsync(s => s.Id == tram, ct);
        if (st == null) return Forbid();
        var cart = PosRules.NormalizeCart((items ?? []).Select(i => (i.ProductId, i.Qty)));
        var r = await _pos.CreateAsync(_db, st, quan, cart, PosOrderSource.TaiQuay, null, null, ghiChu, ct);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction(nameof(Index), new { tram, quan });
        }
        return RedirectToAction(nameof(ThanhToan), new { id = r.Value!.Id });
    }

    [HttpGet]
    public async Task<IActionResult> ThanhToan(long id, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();
        return View(new PosPayViewModel
        {
            Order = order,
            Setting = await PosService.SettingAsync(_db, order.TenantId, ct),
            Form = new PosPayForm { SoDienThoai = order.SoDienThoai },
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ThanhToan(long id, PosPayForm form, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();

        int? verified = null;
        string? error = null;
        if (form.SoDiem > 0)
        {
            var phone = TextNormalizer.Phone(form.SoDienThoai);
            if (phone == null) error = "Nhập số điện thoại của khách để trừ điểm.";
            else
            {
                var v = await _otp.VerifyAsync(phone, form.Otp);
                if (v.Ok) verified = v.Value!.Id;
                else error = v.Error;
            }
        }
        else if (!string.IsNullOrWhiteSpace(form.SoDienThoai) && TextNormalizer.Phone(form.SoDienThoai) == null)
            error = "Số điện thoại chưa đúng (10 chữ số).";

        if (error == null)
        {
            var r = await _pos.PayAsync(_db, id, Math.Max(0, form.SoDiem), verified, form.SoDienThoai, form.HinhThuc, NguoiThu, ct);
            if (r.Ok)
            {
                var o = r.Value!;
                TempData["Success"] = $"Đã thu {PosRules.Money(o.TienMat + o.ChuyenKhoan)}"
                    + (o.SoDiemTru > 0 ? $" + {o.SoDiemTru:N0} điểm" : "")
                    + (o.SoDiemCong > 0 ? $". Khách được cộng {o.SoDiemCong:N0} điểm." : ".");
                return RedirectToAction(nameof(Index), new { tram = o.StationId, quan = o.ShopId });
            }
            error = r.Error;
        }

        TempData["Error"] = error;
        form.Otp = null;
        return View(new PosPayViewModel { Order = order, Setting = await PosService.SettingAsync(_db, order.TenantId, ct), Form = form });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Huy(long id, string? lyDo, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();
        var daThu = order.TrangThai == PosOrderStatus.DaThanhToan;
        var r = await _pos.CancelAsync(_db, id, lyDo, NguoiThu, ct);
        if (r.Ok && daThu)
        {
            _audit.Add("Hủy hóa đơn bán hàng", $"{order.SoHoaDon} – {PosRules.Money(order.TongTien)} – {lyDo}");
            await _db.SaveChangesAsync(ct);
        }
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? $"Đã hủy hóa đơn {order.SoHoaDon}." : r.Error;
        return daThu ? RedirectToAction(nameof(DonHang), new { ngay = order.TaoLuc.ToString("yyyy-MM-dd") })
                     : RedirectToAction(nameof(Index), new { tram = order.StationId, quan = order.ShopId });
    }

    [HttpGet]
    public async Task<IActionResult> DonHang(string? ngay, string? chon, CancellationToken ct)
    {
        var d = DateTime.TryParseExact(ngay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var x) ? x : DateTime.Today;
        var sellers = await _access.SellersAsync(ct);
        var orders = await _db.PosOrders.AsNoTracking().Include(o => o.Lines).Include(o => o.Station).Include(o => o.Shop)
            .Where(o => o.TaoLuc >= d && o.TaoLuc < d.AddDays(1))
            .OrderByDescending(o => o.TaoLuc).ToListAsync(ct);
        // Chỉ đơn của người bán được phép (nhân viên quán không thấy đơn quán khác / quầy trạm).
        var allowed = sellers.Select(SellerKey).ToHashSet();
        orders = orders.Where(o => (_access.LaChuTram || allowed.Contains(SellerKey(o.StationId, o.ShopId)))
                                   && (chon == null || SellerKey(o.StationId, o.ShopId) == chon)).ToList();
        return View(new PosOrdersViewModel { Ngay = d, Chon = chon, Sellers = sellers, Orders = orders });
    }

    /// <summary>Nhân viên quán (và chủ đầu tư) xác nhận mã quà đổi điểm khách nhận TẠI QUÁN (quà gắn <c>Reward.QuanId</c>).</summary>
    [HttpGet, RequireModule(SourceModule.Loyalty)]
    public async Task<IActionResult> MaQua(string? ma, CancellationToken ct)
    {
        var shops = await ShopIdsAsync(ct);
        var vm = new ShopCodeViewModel { Ma = ma };
        if (!string.IsNullOrWhiteSpace(ma))
        {
            var code = TramHub.Core.Loyalty.RedemptionCode.Normalize(ma);
            if (code == null) vm.Loi = "Mã không đúng định dạng (VD EV-AB12-CD34).";
            else
            {
                await TramHub.Infrastructure.Loyalty.RedemptionService.ExpireOverdueAsync(_db);
                var red = await _db.Redemptions.AsNoTracking().Include(r => r.Customer).Include(r => r.Reward)
                    .FirstOrDefaultAsync(r => r.MaKhuyenMai == code, ct);
                if (red?.Reward?.QuanId is not int q || !shops.Contains(q))
                    vm.Loi = red == null ? "Không tìm thấy mã này." : "Mã này không phải quà nhận tại quán của bạn.";
                else
                {
                    vm.Redemption = red;
                    vm.Quan = await _db.PosShops.AsNoTracking().FirstOrDefaultAsync(s => s.Id == q, ct);
                }
            }
        }
        var today = DateTime.Today;
        var rewardIds = await _db.Rewards.Where(r => r.QuanId != null && shops.Contains(r.QuanId.Value)).Select(r => r.Id).ToListAsync(ct);
        vm.DungHomNay = await _db.Redemptions.AsNoTracking()
            .Where(r => r.TrangThai == TramHub.Core.Loyalty.RedemptionStatus.DaDung && r.DungLuc >= today && rewardIds.Contains(r.RewardId))
            .OrderByDescending(r => r.DungLuc).Take(50).ToListAsync(ct);
        return View(vm);
    }

    // Chế độ chỉ xem vẫn xác nhận mã quà đã cấp — khách không mất quyền lợi.
    [HttpPost, ValidateAntiForgeryToken, AllowWhenReadOnly, RequireModule(SourceModule.Loyalty)]
    public async Task<IActionResult> DungQua(long id, CancellationToken ct)
    {
        var shops = await ShopIdsAsync(ct);
        var red = await _db.Redemptions.AsNoTracking().Include(r => r.Reward).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (red?.Reward?.QuanId is not int q || !shops.Contains(q)) return NotFound();
        var stationId = await _db.PosShops.Where(s => s.Id == q).Select(s => s.StationId).FirstAsync(ct);
        var uid = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var r = await TramHub.Infrastructure.Loyalty.RedemptionService.UseAsync(_db, id, stationId, uid, NguoiThu, ct);
        if (r.Ok)
        {
            _audit.Add("Xác nhận dùng mã khuyến mãi", $"{TramHub.Core.Loyalty.RedemptionCode.Display(r.Value!.MaKhuyenMai)} – {r.Value.TenQua} (tại quán)");
            await _db.SaveChangesAsync(ct);
            TempData["Success"] = $"Đã xác nhận khách nhận \"{r.Value.TenQua}\". Mã không dùng lại được.";
        }
        else TempData["Error"] = r.Error;
        return RedirectToAction(nameof(MaQua), new { ma = red.MaKhuyenMai });
    }

    /// <summary>Quán người dùng được bán (chủ đầu tư: mọi quán).</summary>
    private async Task<HashSet<int>> ShopIdsAsync(CancellationToken ct) => _access.LaChuTram
        ? (await _db.PosShops.Select(s => s.Id).ToListAsync(ct)).ToHashSet()
        : (await _access.SellersAsync(ct)).Where(s => s.ShopId != null).Select(s => s.ShopId!.Value).ToHashSet();

    public static string SellerKey(PosSeller s) => SellerKey(s.StationId, s.ShopId);
    public static string SellerKey(int stationId, int? shopId) => $"{stationId}-{shopId ?? 0}";

    private async Task<PosOrder?> LoadAsync(long id, CancellationToken ct)
    {
        var order = await _db.PosOrders.AsNoTracking().Include(o => o.Lines).Include(o => o.Station).Include(o => o.Shop)
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        return order != null && (_access.LaChuTram || await _access.FindAsync(order.StationId, order.ShopId, ct) != null) ? order : null;
    }
}
