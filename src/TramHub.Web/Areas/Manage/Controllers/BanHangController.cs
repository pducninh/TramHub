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
    /// <summary>Mã các lựa chọn (size, topping).</summary>
    public List<int>? Options { get; set; }
    public string? GhiChu { get; set; }

    public PosCartItem ToCart() => new(ProductId, Qty, Options, GhiChu);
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
    /// <summary>Được sửa cài đặt thu tiền & in của người bán đang chọn.</summary>
    public bool CoQuyenCaiDat { get; set; }
    /// <summary>Đơn gọi tại xe chưa in phiếu bếp (khi bật tự in phiếu bếp) — trang tự mở bản in.</summary>
    public long? InBepId { get; set; }
    /// <summary>Đang ghi món cho bàn này (nhân viên gọi hộ khách) — đơn vào bàn, chưa thu tiền.</summary>
    public PosTable? Ban { get; set; }
    /// <summary>Đang thêm món vào hóa đơn tại quầy chưa thu này.</summary>
    public PosOrder? Don { get; set; }
    public int SoBan { get; set; }
    /// <summary>Chương trình tự áp dụng đang trong giờ (để tính trước số tiền).</summary>
    public List<PosPromotion> KhuyenMai { get; set; } = new();
    /// <summary>Đơn ra xe / tự lấy khách đã trả trước, món chưa giao.</summary>
    public int SoChoGiao { get; set; }
}

public class PosPayForm
{
    public int SoDiem { get; set; }
    public string? SoDienThoai { get; set; }
    public string? Otp { get; set; }
    public PosMoneyMethod HinhThuc { get; set; } = PosMoneyMethod.TienMat;
    /// <summary>Phần tiền mặt khi khách trả cả hai cách (chữ người dùng gõ, VD "50.000").</summary>
    public string? TienMat { get; set; }
    /// <summary>Tiền mặt khách đưa, để trống = đưa đủ.</summary>
    public string? KhachDua { get; set; }
    /// <summary>Tổng tiền đang hiện lúc bấm thu — hóa đơn vừa đổi ở máy khác thì không thu nhầm số.</summary>
    public decimal? Tong { get; set; }
    /// <summary>Đơn tại bàn: món đã mang ra đủ (bỏ chọn khi khách trả tiền trước).</summary>
    public bool DaMangRa { get; set; } = true;
}

public class PosPayViewModel
{
    public PosOrder Order { get; set; } = null!;
    public PosSetting Setting { get; set; } = null!;
    public PosCheckout Checkout { get; set; } = null!;
    public PosPayForm Form { get; set; } = new();
    /// <summary>Người này được giảm tay tối đa bao nhiêu phần trăm; null = không giới hạn, 0 = không được.</summary>
    public int? GiamToiDa { get; set; }
    /// <summary>SePay đang tự báo tiền về cho tài khoản nhận tiền của hóa đơn này.</summary>
    public bool TuNhanTien { get; set; }
    /// <summary>Chuyển khoản đã về (hóa đơn chưa thu đủ).</summary>
    public decimal DaNhan { get; set; }
    /// <summary>Kết nối hóa đơn điện tử của người bán (null = chưa có) và hóa đơn điện tử của đơn này.</summary>
    public PosEInvoiceConfig? EConfig { get; set; }
    public PosEInvoice? EInvoice { get; set; }
    /// <summary>Đang giảm tay hoặc theo mã (chương trình tự áp dụng thì không bỏ được).</summary>
    public bool BoGiamDuoc { get; set; }
}

public class PosReceiptViewModel
{
    public PosOrder Order { get; set; } = null!;
    public PosCheckout Checkout { get; set; } = null!;
    public string TenTram { get; set; } = "";
    /// <summary>Phiếu bếp (không giá) thay vì hóa đơn.</summary>
    public bool Bep { get; set; }
    /// <summary>Tự mở hộp thoại in khi tải trang.</summary>
    public bool Auto { get; set; }
    /// <summary>Bản in thử khi cài đặt máy in.</summary>
    public bool InThu { get; set; }
    /// <summary>QR chuyển khoản in trên hóa đơn chưa thu.</summary>
    public string? QrDataUri { get; set; }
    /// <summary>In xong quay về trang này.</summary>
    public string VeUrl { get; set; } = "";
}

public class PosCheckoutForm
{
    public int Tram { get; set; }
    public int? Quan { get; set; }
    public string? BankBin { get; set; }
    [System.ComponentModel.DataAnnotations.StringLength(32)] public string? BankAccountNo { get; set; }
    [System.ComponentModel.DataAnnotations.StringLength(100)] public string? BankAccountName { get; set; }
    public int KhoGiayMm { get; set; } = 80;
    public bool TuInHoaDon { get; set; }
    public bool InPhieuBep { get; set; }
    [System.ComponentModel.DataAnnotations.StringLength(200)] public string? ChanHoaDon { get; set; }
    [System.ComponentModel.DataAnnotations.Range(0, 100)] public int GiamGiaToiDa { get; set; }
}

public class PosCheckoutViewModel
{
    public PosCheckoutForm Form { get; set; } = new();
    public PosSeller Seller { get; set; } = null!;
    /// <summary>Quán của chủ khác — tài khoản phải là của chủ quán.</summary>
    public bool QuanChuKhac { get; set; }
    /// <summary>Logo riêng của quầy / quán đang sửa (null = chưa có; quán chủ trạm khi đó dùng logo quầy — xem Checkout.LogoUrl).</summary>
    public string? LogoRieng { get; set; }
    /// <summary>Tài khoản đang thực dùng (sau khi áp tài khoản chung / rửa xe).</summary>
    public PosCheckout Checkout { get; set; } = null!;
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
    /// <summary>Được xem nhật ký bớt món / hủy đơn.</summary>
    public bool XemNhatKy { get; set; }
}

public class PosSoldOutViewModel
{
    public PosSeller Seller { get; set; } = null!;
    public List<PosProduct> Menu { get; set; } = new();
    public List<PosOptionGroup> Nhom { get; set; } = new();
}

public class PosVoidsViewModel
{
    public DateTime Thang { get; set; }
    public List<PosVoid> Items { get; set; } = new();
    /// <summary>Đơn chưa thu từ hôm kia trở về trước — không còn hiện ở màn hình bán hàng.</summary>
    public List<PosOrder> BoQuen { get; set; } = new();
    public Dictionary<(int, int?), string> NoiBan { get; set; } = new();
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

    private readonly PosPhotos _photos;

    public BanHangController(AppDbContext db, PosAccess access, PosService pos, OtpService otp, AuditWriter audit, PosPhotos photos)
    {
        _db = db;
        _access = access;
        _pos = pos;
        _otp = otp;
        _audit = audit;
        _photos = photos;
    }

    private string? UserId => User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    private PosActor Actor => new(NguoiThu, UserId);
    private string NguoiThu => User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Nhân viên";

    public async Task<IActionResult> Index(int? tram, int? quan, int? ban, long? don, CancellationToken ct)
    {
        var sellers = await _access.SellersAsync(ct);
        var them = don == null ? null : await LoadAsync(don.Value, ct);
        if (them is { TrangThai: PosOrderStatus.ChoThanhToan } && !PosRules.CoNoiGiao(them)) (tram, quan) = (them.StationId, them.ShopId);
        else them = null;
        var se = (tram != null ? PosSellers.Find(sellers, tram.Value, quan) : null) ?? sellers.FirstOrDefault();
        var vm = new PosScreenViewModel { Sellers = sellers, Seller = se, Don = them, CoQuyenQuanLyMon = await _access.CanManageAsync(ct) };
        if (se != null)
        {
            var tid = _db.CurrentTenantId ?? 0;
            vm.Menu = await PosService.MenuAsync(_db, tid, se.StationId, se.ShopId, ct);
            // Thêm vào hóa đơn cũ: chương trình xét theo giờ gọi của hóa đơn đó.
            vm.KhuyenMai = (await PosService.PromotionsAsync(_db, tid, se.StationId, se.ShopId, ct)).Where(p => p.Ma == null && PosPriceRules.IsActive(p, DateTime.Now)).ToList();
            vm.ChoThanhToan = await _db.PosOrders.AsNoTracking().Include(o => o.Lines)
                .Where(o => o.StationId == se.StationId && o.ShopId == se.ShopId && o.TrangThai == PosOrderStatus.ChoThanhToan && o.TaoLuc >= DateTime.Today.AddDays(-1))
                .OrderBy(o => o.TaoLuc).ToListAsync(ct);
            var homNay = _db.PosOrders.Where(o => o.StationId == se.StationId && o.ShopId == se.ShopId && o.TrangThai == PosOrderStatus.DaThanhToan && o.ThanhToanLuc >= DateTime.Today);
            vm.SoDonHomNay = await homNay.CountAsync(ct);
            vm.DoanhThuHomNay = await homNay.SumAsync(o => (decimal?)o.TongTien, ct) ?? 0;
            vm.CoQuyenCaiDat = await _access.CanConfigureAsync(se.ShopId, ct);
            var tables = await PosTableBoard.TablesAsync(_db, se.StationId, se.ShopId, ct);
            vm.SoBan = tables.Count;
            vm.SoChoGiao = await _db.PosOrders.CountAsync(o => o.StationId == se.StationId && o.ShopId == se.ShopId && o.TrangThai == PosOrderStatus.DaThanhToan
                && o.TableId == null && o.Nguon != PosOrderSource.TaiQuay && o.PhucVuXongLuc == null && o.TaoLuc >= DateTime.Today.AddDays(-1), ct);
            vm.Ban = ban == null ? null : tables.FirstOrDefault(t => t.Id == ban);
            var checkout = await PosCheckouts.ForAsync(_db, tid, se.StationId, se.ShopId, ct);
            if (checkout.InPhieuBep)
                vm.InBepId = vm.ChoThanhToan.FirstOrDefault(o => PosRules.CoNoiGiao(o) && o.DaInBepLuc == null && o.TaoLuc >= DateTime.Today)?.Id;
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
    public async Task<IActionResult> Tao(int tram, int? quan, List<CartItemInput>? items, string? ghiChu, int? ban, long? don, CancellationToken ct)
    {
        if (await _access.FindAsync(tram, quan, ct) == null) return Forbid();
        var st = await _db.Stations.AsNoTracking().FirstOrDefaultAsync(s => s.Id == tram, ct);
        if (st == null) return Forbid();
        var table = ban == null ? null : await _db.PosTables.AsNoTracking().FirstOrDefaultAsync(t => t.Id == ban, ct);
        if (ban != null && table == null) return NotFound();
        var cart = PosCart.From((items ?? []).Select(i => i.ToCart()));
        if (don is long donId)
        {
            var cu = await LoadAsync(donId, ct);
            if (cu == null || cu.StationId != tram || cu.ShopId != quan) return NotFound();
            var a = await PosService.AddItemsAsync(_db, donId, cart, ct);
            TempData[a.Ok ? "Success" : "Error"] = a.Ok ? "Đã thêm món vào hóa đơn." : a.Error;
            return a.Ok ? RedirectToAction(nameof(ThanhToan), new { id = donId }) : RedirectToAction(nameof(Index), new { tram, quan, don });
        }
        var r = await _pos.CreateAsync(_db, st, quan, cart, PosOrderSource.TaiQuay, null, null, ghiChu, ct, table);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction(nameof(Index), new { tram, quan, ban });
        }
        if (table != null)
        {
            TempData["Success"] = $"Đã ghi món cho {table.Ten}.";
            return RedirectToAction("ChiTiet", "Ban", new { id = table.Id });
        }
        return RedirectToAction(nameof(ThanhToan), new { id = r.Value!.Id });
    }

    [HttpGet]
    public async Task<IActionResult> ThanhToan(long id, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();
        return View(await FillAsync(new PosPayViewModel
        {
            Order = order,
            GiamToiDa = await DiscountLimitAsync(order, ct),
            BoGiamDuoc = await CanClearDiscountAsync(order, ct),
            Setting = await PosService.SettingAsync(_db, order.TenantId, ct),
            Checkout = await PosCheckouts.ForAsync(_db, order.TenantId, order.StationId, order.ShopId, ct),
            // Vừa gọi mà đã trả tiền thường là trả trước → mặc định món CHƯA mang ra (đơn còn ở màn hình "Đơn theo bàn").
            Form = new PosPayForm
            {
                SoDienThoai = order.SoDienThoai,
                DaMangRa = order.TableId == null || order.PhucVuXongLuc != null || order.TaoLuc <= DateTime.Now.AddMinutes(-15),
            },
        }, ct));
    }

    private async Task<PosPayViewModel> FillAsync(PosPayViewModel vm, CancellationToken ct)
    {
        var o = vm.Order;
        if (o.TrangThai == PosOrderStatus.ChoThanhToan)
        {
            vm.TuNhanTien = PosBankRules.DangChay(PosBankRules.ConfigOf(o.Shop, vm.Setting));
            vm.DaNhan = await PosBankService.ReceivedAsync(_db, o.Id, 0, ct);
        }
        else
        {
            var nguoiBan = PosEInvoiceRules.SellerShopId(o.Shop);
            vm.EConfig = await _db.PosEInvoiceConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.ShopId == nguoiBan, ct);
            vm.EInvoice = await _db.PosEInvoices.AsNoTracking().FirstOrDefaultAsync(h => h.OrderId == o.Id, ct);
        }
        return vm;
    }

    /// <summary>Trang thu tiền hỏi vài giây / lần: hóa đơn đã được thu (SePay báo tiền về, hoặc máy khác) chưa.</summary>
    [HttpGet]
    public async Task<IActionResult> TrangThai(long id, CancellationToken ct)
    {
        var o = await LoadAsync(id, ct);
        if (o == null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        var nhan = o.TrangThai == PosOrderStatus.ChoThanhToan ? await PosBankService.ReceivedAsync(_db, id, 0, ct) : 0;
        var url = o.TrangThai == PosOrderStatus.DaThanhToan && (await PosCheckouts.ForAsync(_db, o.TenantId, o.StationId, o.ShopId, ct)).TuInHoaDon
            ? Url.Action(nameof(In), new { id, auto = true }) : null;
        return Json(new { cho = o.TrangThai == PosOrderStatus.ChoThanhToan, tong = (long)o.TongTien, nhan = (long)nhan, url });
    }

    /// <summary>Lưu SĐT khách ngay khi gõ, để tiền chuyển khoản tự thu vẫn cộng điểm cho khách.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GhiSdt(long id, string? sdt, CancellationToken ct)
    {
        if (await LoadAsync(id, ct) == null) return NotFound();
        return Json(new { ok = await PosService.SetPhoneAsync(_db, id, sdt, ct) });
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
        var tienMat = PosRules.ParseVnd(form.TienMat);
        var khachDua = PosRules.ParseVnd(form.KhachDua);
        if (error == null && form.HinhThuc != PosMoneyMethod.ChuyenKhoan && khachDua == null && !string.IsNullOrWhiteSpace(form.KhachDua))
            error = "Số tiền khách đưa chưa đúng.";

        if (error == null)
        {
            var r = await _pos.PayAsync(_db, id, Math.Max(0, form.SoDiem), verified, form.SoDienThoai, form.HinhThuc, NguoiThu, ct, UserId,
                form.Tong, order.TableId == null || form.DaMangRa, tienMat, khachDua);
            if (r.Ok)
            {
                var o = r.Value!;
                TempData["Success"] = (o.TienThoi > 0 ? $"Thối lại khách {PosRules.Money(o.TienThoi)}. " : "") + $"Đã thu {PosRules.Money(o.TienMat + o.ChuyenKhoan)}"
                    + (o.SoDiemTru > 0 ? $" + {o.SoDiemTru:N0} điểm" : "")
                    + (o.SoDiemCong > 0 ? $". Khách được cộng {o.SoDiemCong:N0} điểm." : ".");
                if ((await PosCheckouts.ForAsync(_db, o.TenantId, o.StationId, o.ShopId, ct)).TuInHoaDon)
                    return RedirectToAction(nameof(In), new { id = o.Id, auto = true });
                return Redirect(VeUrl(o));
            }
            error = r.Error;
            order = await LoadAsync(id, ct) ?? order;   // hóa đơn vừa đổi ở máy khác: hiện số mới
            ModelState.Remove(nameof(PosPayForm.Tong));
        }

        TempData["Error"] = error;
        form.Otp = null;
        return View(await FillAsync(new PosPayViewModel
        {
            Order = order, Form = form, GiamToiDa = await DiscountLimitAsync(order, ct), BoGiamDuoc = await CanClearDiscountAsync(order, ct),
            Setting = await PosService.SettingAsync(_db, order.TenantId, ct),
            Checkout = await PosCheckouts.ForAsync(_db, order.TenantId, order.StationId, order.ShopId, ct),
        }, ct));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Huy(long id, string? lyDo, string? khac, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();
        var daThu = order.TrangThai == PosOrderStatus.DaThanhToan;
        // Quán đối tác: tiền thuộc quán nên quản lý quán cũng hủy được.
        if (order.ChotCaId != null && !User.IsInRole(Roles.ChuDauTu)
            && !(order.Shop is { LaCuaChuTram: false } && await _access.CanConfigureAsync(order.ShopId, ct)))
        {
            TempData["Error"] = $"Tiền của hóa đơn này đã nộp khi chốt ca. Chỉ {(order.Shop is { LaCuaChuTram: false } ? "quản lý quán" : "chủ trạm")} hủy được.";
            return RedirectToAction(nameof(DonHang), new { ngay = order.TaoLuc.ToString("yyyy-MM-dd") });
        }
        lyDo = PosEditRules.LyDo(lyDo, khac);
        var r = await _pos.CancelAsync(_db, id, lyDo, Actor, ct);
        if (!r.Ok && !daThu)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction(nameof(ThanhToan), new { id });
        }
        if (r.Ok && daThu)
        {
            _audit.Add("Hủy hóa đơn bán hàng", $"{order.SoHoaDon} – {PosRules.Money(order.TongTien)} – {lyDo}");
            await _db.SaveChangesAsync(ct);
        }
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? $"Đã hủy hóa đơn {order.SoHoaDon}." : r.Error;
        if (r.Ok && daThu && await PosEInvoiceService.OrderCancelledAsync(_db, id, ct) is { } canhBao) TempData["Error"] = canhBao;
        return daThu ? RedirectToAction(nameof(DonHang), new { ngay = order.TaoLuc.ToString("yyyy-MM-dd") })
                     : Redirect(VeUrl(order));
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
        return View(new PosOrdersViewModel { Ngay = d, Chon = chon, Sellers = sellers, Orders = orders, XemNhatKy = await _access.CanManageAsync(ct) });
    }

    // ---------- Giảm giá ----------

    /// <summary>Hạn mức giảm tay: chủ trạm / quản lý quán không giới hạn; nhân viên theo cài đặt của quầy / quán.</summary>
    private async Task<int?> DiscountLimitAsync(PosOrder o, CancellationToken ct) =>
        await _access.CanConfigureAsync(o.ShopId, ct) ? null : o.Shop?.GiamGiaToiDa ?? (await PosService.SettingAsync(_db, o.TenantId, ct)).GiamGiaToiDa;

    private async Task<bool> CanClearDiscountAsync(PosOrder o, CancellationToken ct) => o.GiamPhanTram != null || o.GiamSoTien != null
        || (o.KhuyenMaiId is int km && await _db.PosPromotions.AnyAsync(p => p.Id == km && p.Ma != null, ct));

    /// <summary>Giảm tay (theo % hoặc số tiền), nhập mã, hoặc bỏ giảm giá — hóa đơn chưa thu.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GiamGia(long id, string? kieu, string? muc, string? ma, string? lyDo, string? khac, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();
        var so = PosRules.ParseVnd(muc?.Replace("%", ""));
        var r = kieu switch
        {
            "ma" => await PosService.ApplyCodeAsync(_db, id, ma, Actor, ct),
            "bo" => await PosService.ClearDiscountAsync(_db, id, ct),
            "tien" => await PosService.DiscountAsync(_db, id, null, so, PosEditRules.LyDo(lyDo, khac), Actor, await DiscountLimitAsync(order, ct), ct),
            _ => await PosService.DiscountAsync(_db, id, so is >= 1 and <= 100 ? (int)so : 0, null, PosEditRules.LyDo(lyDo, khac), Actor, await DiscountLimitAsync(order, ct), ct),
        };
        TempData[r.Ok ? "Success" : "Error"] = !r.Ok ? r.Error : kieu == "bo" ? "Đã bỏ giảm giá." : $"Đã giảm {PosRules.Money(r.Value!.GiamGia)}. Khách trả {PosRules.Money(r.Value.TongTien)}.";
        return RedirectToAction(nameof(ThanhToan), new { id });
    }

    // ---------- Sửa đơn chưa thu ----------

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BotMon(long id, long mon, int bot, string? lyDo, string? khac, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();
        var r = await PosService.ReduceLineAsync(_db, id, mon, bot, PosEditRules.LyDo(lyDo, khac), Actor, ct);
        TempData[r.Ok ? "Success" : "Error"] = !r.Ok ? r.Error : r.Value!.TrangThai == PosOrderStatus.DaHuy ? $"Đã bớt món cuối cùng nên hủy đơn {order.SoHoaDon}." : "Đã bớt món.";
        return r.Ok && r.Value!.TrangThai == PosOrderStatus.DaHuy ? Redirect(VeUrl(order)) : RedirectToAction(nameof(ThanhToan), new { id });
    }

    /// <summary>Chọn món tách sang hóa đơn riêng.</summary>
    [HttpGet]
    public async Task<IActionResult> Tach(long id, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();
        return order.TrangThai == PosOrderStatus.ChoThanhToan && order.Lines.Sum(l => l.SoLuong) > 1 ? View(order) : RedirectToAction(nameof(ThanhToan), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Tach(long id, Dictionary<long, int> lay, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();
        var r = await PosService.SplitAsync(_db, id, lay ?? [], ct);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction(nameof(Tach), new { id });
        }
        TempData["Success"] = $"Đã tách. Thu hóa đơn này trước, hóa đơn cũ {order.SoHoaDon} còn {PosRules.Money(order.TongTien - r.Value!.TongTien)}.";
        return RedirectToAction(nameof(ThanhToan), new { id = r.Value.Id });
    }

    // ---------- Hết món ----------

    /// <summary>Nhân viên báo hết món ở quầy / quán mình bán: khách và nhân viên không chọn được đến hết hôm nay.</summary>
    [HttpGet]
    public async Task<IActionResult> HetMon(int tram, int? quan, CancellationToken ct)
    {
        var se = await _access.FindAsync(tram, quan, ct);
        return se == null ? Forbid() : View(new PosSoldOutViewModel
        {
            Seller = se, Menu = await PosService.MenuAsync(_db, _db.CurrentTenantId ?? 0, tram, quan, ct),
            Nhom = await _db.PosOptionGroups.AsNoTracking().Include(g => g.Options).Where(g => g.ShopId == quan).OrderBy(g => g.ThuTu).ThenBy(g => g.Id).ToListAsync(ct),
        });
    }

    /// <summary>Báo hết / bán lại một lựa chọn (VD hết trân châu). Không tự bán lại vào hôm sau.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> HetLuaChon(int tram, int? quan, int chon, bool het, CancellationToken ct)
    {
        if (await _access.FindAsync(tram, quan, ct) == null) return Forbid();
        var o = await _db.PosOptions.FirstOrDefaultAsync(x => x.Id == chon && _db.PosOptionGroups.Any(g => g.Id == x.GroupId && g.ShopId == quan), ct);
        if (o == null) return NotFound();
        o.DangBan = !het;
        _audit.Add(het ? "Báo hết lựa chọn món" : "Bán lại lựa chọn món", o.Ten);
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = het ? $"Đã báo hết {o.Ten}. Có lại thì bấm \"Bán lại\"." : $"Đã bán lại {o.Ten}.";
        return RedirectToAction(nameof(HetMon), new { tram, quan });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> HetMon(int tram, int? quan, int mon, bool het, CancellationToken ct)
    {
        if (await _access.FindAsync(tram, quan, ct) == null) return Forbid();
        var r = await PosService.SetSoldOutAsync(_db, _db.CurrentTenantId ?? 0, tram, quan, mon, het, NguoiThu, ct);
        TempData[r.Ok ? "Success" : "Error"] = !r.Ok ? r.Error : het ? $"Đã báo hết {r.Value!.Ten}. Ngày mai tự bán lại." : $"Đã bán lại {r.Value!.Ten}.";
        return RedirectToAction(nameof(HetMon), new { tram, quan });
    }

    // ---------- Nhật ký bớt món / hủy đơn ----------

    /// <summary>Ai bớt món, hủy đơn, lý do, sau khi in phiếu tạm tính hay chưa. Chủ đầu tư thấy tất cả; quản lý quán chỉ quán mình.</summary>
    [HttpGet]
    public async Task<IActionResult> NhatKy(string? thang, CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        if (managed is { Count: 0 }) return Forbid();
        var m = DateTime.TryParseExact(thang, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var x) ? x : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var den = m.AddMonths(1);
        var ids = managed?.ToList();
        var homQua = DateTime.Today.AddDays(-1);
        return View(new PosVoidsViewModel
        {
            Thang = m,
            Items = await _db.PosVoids.AsNoTracking().Where(v => v.Luc >= m && v.Luc < den && (ids == null || (v.ShopId != null && ids.Contains(v.ShopId.Value))))
                .OrderByDescending(v => v.Luc).ToListAsync(ct),
            BoQuen = await _db.PosOrders.AsNoTracking().Include(o => o.Lines)
                .Where(o => o.TrangThai == PosOrderStatus.ChoThanhToan && o.TaoLuc >= m && o.TaoLuc < den && o.TaoLuc < homQua
                            && (ids == null || (o.ShopId != null && ids.Contains(o.ShopId.Value))))
                .OrderByDescending(o => o.TaoLuc).ToListAsync(ct),
            NoiBan = (await _access.SellersAsync(ct)).ToDictionary(s => (s.StationId, s.ShopId), s => $"{s.Ten} · {s.TenTram}"),
        });
    }

    /// <summary>Ảnh QR VietQR cho số tiền còn phải trả của hóa đơn chờ thu (sau khi trừ <paramref name="diem"/> điểm và <paramref name="tm"/> đồng tiền mặt).</summary>
    [HttpGet]
    public async Task<IActionResult> Qr(long id, int diem = 0, long tm = 0, CancellationToken ct = default)
    {
        var order = await LoadAsync(id, ct);
        if (order == null || order.TrangThai != PosOrderStatus.ChoThanhToan) return NotFound();
        var setting = await PosService.SettingAsync(_db, order.TenantId, ct);
        var max = PosShopRules.MaxPoints(order.Shop, order.TongTien, setting.GiaTriMotDiemVnd);
        var conLai = PosRules.Split(order.TongTien, Math.Clamp(diem, 0, max), setting.GiaTriMotDiemVnd).TienConLai;
        if (tm > 0) conLai -= tm;
        conLai -= await PosBankService.ReceivedAsync(_db, id, 0, ct);   // khách đã chuyển một phần thì chỉ đòi phần còn thiếu
        if (conLai <= 0) return NotFound();
        var checkout = await PosCheckouts.ForAsync(_db, order.TenantId, order.StationId, order.ShopId, ct);
        var payload = PosCheckouts.QrPayload(checkout, conLai, order.SoHoaDon);
        if (payload == null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return File(QrImage.Png(payload, 8), "image/png");
    }

    /// <summary>
    /// Bản in hóa đơn / phiếu bếp khổ 58 hoặc 80 mm (in qua trình duyệt ra máy in nhiệt). <paramref name="auto"/>: tự mở hộp thoại in,
    /// in xong quay lại màn hình bán hàng. Phiếu bếp tự in được đánh dấu để không in lặp.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> In(long id, bool bep = false, bool auto = false, string? ve = null, CancellationToken ct = default)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();
        if (bep && auto && order.DaInBepLuc == null)
            await _db.PosOrders.Where(o => o.Id == id && o.DaInBepLuc == null).ExecuteUpdateAsync(s => s.SetProperty(o => o.DaInBepLuc, DateTime.Now), ct);
        if (!bep && order.TrangThai == PosOrderStatus.ChoThanhToan && order.InTamTinhLuc == null)
            await _db.PosOrders.Where(o => o.Id == id && o.InTamTinhLuc == null).ExecuteUpdateAsync(s => s.SetProperty(o => o.InTamTinhLuc, DateTime.Now), ct);
        var checkout = await PosCheckouts.ForAsync(_db, order.TenantId, order.StationId, order.ShopId, ct);
        var thieu = !bep && order.TrangThai == PosOrderStatus.ChoThanhToan ? order.TongTien - await PosBankService.ReceivedAsync(_db, id, 0, ct) : 0;
        var qr = thieu > 0 ? PosCheckouts.QrPayload(checkout, thieu, order.SoHoaDon) : null;
        return View(new PosReceiptViewModel
        {
            Order = order, Checkout = checkout, Bep = bep, Auto = auto,
            TenTram = order.Station?.TenTram ?? "",
            QrDataUri = qr == null ? null : QrImage.DataUri(qr, 4),
            VeUrl = ve == "ban" ? BoardUrl(order) : ve == "quay" ? SalesUrl(order) : VeUrl(order),
        });
    }

    private string BoardUrl(PosOrder o) => Url.Action("Index", "Ban", new { tram = o.StationId, quan = o.ShopId }) ?? "/";

    /// <summary>Xử lý xong đơn thì về đâu: đơn của bàn → màn hình "Đơn theo bàn"; còn lại → màn hình bán hàng.</summary>
    private string VeUrl(PosOrder o) => o.TableId != null ? BoardUrl(o) : SalesUrl(o);

    private string SalesUrl(PosOrder o) => Url.Action(nameof(Index), new { tram = o.StationId, quan = o.ShopId }) ?? "/";

    /// <summary>In thử để chỉnh máy in (hóa đơn mẫu, không lưu).</summary>
    [HttpGet]
    public async Task<IActionResult> InThu(int tram, int? quan, CancellationToken ct)
    {
        var se = await _access.FindAsync(tram, quan, ct);
        if (se == null) return Forbid();
        var tid = _db.CurrentTenantId ?? 0;
        var checkout = await PosCheckouts.ForAsync(_db, tid, tram, quan, ct);
        var o = new PosOrder
        {
            SoHoaDon = "POS-IN-THU", TaoLuc = DateTime.Now, ThanhToanLuc = DateTime.Now, TrangThai = PosOrderStatus.DaThanhToan,
            TongTien = 70000, GiamGia = 10000, LyDoGiam = "Giờ vàng", TienTruBangDiem = 20000, SoDiemTru = 20000 / Math.Max(1, (await PosService.SettingAsync(_db, tid, ct)).GiaTriMotDiemVnd),
            TienMat = 50000, TienKhachDua = 100000, SoDiemCong = 2, SoDienThoai = "0912345678", NguoiThu = NguoiThu,
            Lines = [new PosOrderLine { TenMon = "Cà phê sữa đá", TuyChon = "Size L", GhiChu = "ít đá", DonGia = 30000, SoLuong = 2 }, new PosOrderLine { TenMon = "Bánh mì thịt", DonGia = 20000, SoLuong = 1 }],
        };
        return View(nameof(In), new PosReceiptViewModel
        {
            Order = o, Checkout = checkout, Auto = true, InThu = true, TenTram = se.TenTram,
            QrDataUri = PosCheckouts.QrPayload(checkout, 1000, "IN THU") is { } p ? QrImage.DataUri(p, 4) : null,
            VeUrl = Url.Action(nameof(CaiDat), new { tram, quan }) ?? "/",
        });
    }

    /// <summary>Cài đặt thu tiền & in: quầy của trạm (chỉ chủ đầu tư) hoặc một quán (chủ đầu tư / quản lý quán).</summary>
    [HttpGet]
    public async Task<IActionResult> CaiDat(int tram, int? quan, CancellationToken ct)
    {
        var se = await _access.FindAsync(tram, quan, ct);
        if (se == null || !await _access.CanConfigureAsync(quan, ct)) return Forbid();
        var tid = _db.CurrentTenantId ?? 0;
        IPosCheckoutConfig cfg = quan is int q ? await _db.PosShops.AsNoTracking().FirstAsync(s => s.Id == q, ct) : await PosService.SettingAsync(_db, tid, ct);
        return View(new PosCheckoutViewModel
        {
            Seller = se,
            QuanChuKhac = !se.CuaChuTram,
            LogoRieng = PosPhotoRules.LogoUrl(tid, cfg.LogoTep, thumb: false),
            Checkout = await PosCheckouts.ForAsync(_db, tid, tram, quan, ct),
            Form = new PosCheckoutForm
            {
                Tram = tram, Quan = quan, BankBin = cfg.BankBin, BankAccountNo = cfg.BankAccountNo, BankAccountName = cfg.BankAccountName,
                KhoGiayMm = cfg.KhoGiayMm == 58 ? 58 : 80, TuInHoaDon = cfg.TuInHoaDon, InPhieuBep = cfg.InPhieuBep, ChanHoaDon = cfg.ChanHoaDon,
                GiamGiaToiDa = cfg.GiamGiaToiDa,
            },
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CaiDat([Microsoft.AspNetCore.Mvc.Bind(Prefix = "Form")] PosCheckoutForm f, CancellationToken ct)
    {
        var se = await _access.FindAsync(f.Tram, f.Quan, ct);
        if (se == null || !await _access.CanConfigureAsync(f.Quan, ct)) return Forbid();
        var acc = f.BankAccountNo?.Trim().Replace(" ", "");
        var bin = string.IsNullOrWhiteSpace(f.BankBin) ? null : f.BankBin.Trim();
        string? err = null;
        if (bin != null && TramHub.Core.Shared.Payments.VietBanks.FindByBin(bin) == null) err = "Chọn ngân hàng trong danh sách.";
        else if (bin != null && string.IsNullOrEmpty(acc)) err = "Nhập số tài khoản nhận tiền.";
        else if (bin == null && !string.IsNullOrEmpty(acc)) err = "Chọn ngân hàng của số tài khoản.";
        else if (acc != null && !acc.All(char.IsAsciiLetterOrDigit)) err = "Số tài khoản chỉ gồm chữ số (và chữ cái nếu có).";
        if (err != null || !ModelState.IsValid)
        {
            TempData["Error"] = err ?? "Thông tin chưa hợp lệ.";
            return RedirectToAction(nameof(CaiDat), new { tram = f.Tram, quan = f.Quan });
        }

        var tid = _db.CurrentTenantId ?? 0;
        IPosCheckoutConfig cfg;
        if (f.Quan is int q) cfg = await _db.PosShops.FirstAsync(s => s.Id == q, ct);
        else
        {
            var setting = await PosService.SettingAsync(_db, tid, ct);
            if (setting.Id == 0) _db.PosSettings.Add(setting);
            cfg = setting;
        }
        // Đổi số tài khoản: kết nối SePay cũ không còn báo đúng tiền → chờ tin mới, đừng hứa "tự nhận tiền".
        if (PosBankRules.Account(cfg.BankAccountNo) != PosBankRules.Account(acc) || cfg.BankBin != bin) cfg.SePayTinCuoiLuc = null;
        cfg.BankBin = bin;
        cfg.BankAccountNo = string.IsNullOrEmpty(acc) ? null : acc;
        cfg.BankAccountName = string.IsNullOrWhiteSpace(f.BankAccountName) ? null : f.BankAccountName.Trim().ToUpperInvariant();
        cfg.KhoGiayMm = f.KhoGiayMm == 58 ? 58 : 80;
        cfg.TuInHoaDon = f.TuInHoaDon;
        cfg.InPhieuBep = f.InPhieuBep;
        cfg.GiamGiaToiDa = f.GiamGiaToiDa;
        cfg.ChanHoaDon = string.IsNullOrWhiteSpace(f.ChanHoaDon) ? null : f.ChanHoaDon.Trim();
        _audit.Add("Cài đặt thu tiền & in", $"{se.Ten} – {(bin == null ? "không có tài khoản" : $"{bin} {acc}")} – {cfg.KhoGiayMm} mm – nhân viên giảm tối đa {cfg.GiamGiaToiDa}%");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã lưu cài đặt thu tiền & in.";
        return RedirectToAction(nameof(CaiDat), new { tram = f.Tram, quan = f.Quan });
    }

    /// <summary>Đổi / bỏ logo in đầu hóa đơn: quầy của trạm (logo chung mọi quầy — chỉ chủ đầu tư) hoặc quán (chủ đầu tư / quản lý quán).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(PosPhotoRules.MaxUploadBytes + 256 * 1024), RequestFormLimits(MultipartBodyLengthLimit = PosPhotoRules.MaxUploadBytes + 256 * 1024)]
    public async Task<IActionResult> Logo(int tram, int? quan, IFormFile? logo, bool xoa, CancellationToken ct)
    {
        var se = await _access.FindAsync(tram, quan, ct);
        if (se == null || !await _access.CanConfigureAsync(quan, ct)) return Forbid();
        var back = RedirectToAction(nameof(CaiDat), new { tram, quan });
        if (logo is not { Length: > 0 } && !xoa)
        {
            TempData["Error"] = "Bạn chưa chọn logo.";
            return back;
        }
        await using var stream = logo is { Length: > 0 } ? logo.OpenReadStream() : null;
        var upload = stream == null ? null : new TramHub.Infrastructure.Shared.Media.PhotoUpload(stream, logo!.Length, logo.FileName);
        _audit.Add(stream == null ? "Bỏ logo bán hàng" : "Đổi logo bán hàng", se.Ten);
        ServiceResult<bool> r;
        if (quan is int q) r = await _photos.SaveLogoAsync(await _db.PosShops.FirstAsync(s => s.Id == q, ct), upload, xoa, ct);
        else
        {
            var setting = await PosService.SettingAsync(_db, _db.CurrentTenantId ?? 0, ct);
            if (setting.Id == 0) _db.PosSettings.Add(setting);
            r = await _photos.SaveLogoAsync(setting, upload, xoa, ct);
        }
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? (stream == null ? "Đã bỏ logo." : "Đã cập nhật logo.") : r.Error;
        return back;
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
