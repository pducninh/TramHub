using TramHub.Core.Shared;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Web.Controllers;

/// <summary>Ví điểm & đổi quà của khách — bắt buộc đăng nhập (cookie khách riêng).</summary>
[Authorize(Policy = CustomerAuth.Policy)]
public class KhachController : Controller
{
    private readonly CustomerAccountService _accounts;
    private readonly RedemptionService _redeem;
    private readonly SystemDbFactory _dbf;
    private readonly StorageOptions _storage;
    private readonly ZaloLinkService _zaloLinks;
    private readonly ZaloOtpDelivery _otpDelivery;
    private readonly OtpService _otp;
    private readonly SiteOptions _site;

    public KhachController(CustomerAccountService accounts, RedemptionService redeem, SystemDbFactory dbf, StorageOptions storage,
        ZaloLinkService zaloLinks, ZaloOtpDelivery otpDelivery, OtpService otp, SiteOptions site)
    {
        _accounts = accounts;
        _redeem = redeem;
        _dbf = dbf;
        _storage = storage;
        _zaloLinks = zaloLinks;
        _otpDelivery = otpDelivery;
        _otp = otp;
        _site = site;
    }

    private int Me => CustomerAuth.CustomerId(User) ?? throw new InvalidOperationException("Chưa đăng nhập.");

    // ---------------- Đăng nhập / kích hoạt ----------------

    [AllowAnonymous, HttpGet]
    public IActionResult DangNhap(string? returnUrl) => View(new KhachDangNhapViewModel { ReturnUrl = returnUrl });

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> DangNhap(KhachDangNhapViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var phone = TextNormalizer.Phone(vm.SoDienThoai);
        var r = phone == null
            ? ServiceResult<Customer>.Fail("Số điện thoại chưa đúng.")
            : await _accounts.LoginAsync(phone, vm.MatKhau);
        if (!r.Ok)
        {
            ModelState.AddModelError(string.Empty, r.Error!);
            return View(vm);
        }
        await SignInAsync(r.Value!);
        return LocalRedirect(Url.IsLocalUrl(vm.ReturnUrl) ? vm.ReturnUrl! : Url.Action(nameof(Index))!);
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DangXuat()
    {
        await HttpContext.SignOutAsync(CustomerAuth.Scheme);
        return Redirect("/TichDiem");
    }

    /// <summary>Khách quét QR nhân viên cấp tại quầy (hạn 10 phút) → đặt mật khẩu.</summary>
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> KichHoat(string? t)
    {
        var c = await _accounts.FindByActivationAsync(t);
        if (c == null) return View("KichHoatHetHan");
        return View(new KichHoatViewModel { Token = t!, SoDienThoaiChe = Masking.Phone(c.SoDienThoai) });
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> KichHoat(KichHoatViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var r = await _accounts.ActivateAsync(vm.Token, vm.MatKhau);
        if (!r.Ok)
        {
            ModelState.AddModelError(string.Empty, r.Error!);
            return View(vm);
        }
        await SignInAsync(r.Value!);
        TempData["Success"] = "Đã kích hoạt tài khoản. Từ nay bạn đăng nhập bằng số điện thoại và mật khẩu vừa đặt.";
        return RedirectToAction(nameof(Index));
    }

    // ---------------- Đăng nhập bằng mã OTP qua Zalo (kích hoạt / quên mật khẩu) ----------------

    [AllowAnonymous, HttpGet]
    public IActionResult DangNhapOtp(bool datLai = false, string? sdt = null) =>
        View(new KhachOtpViewModel { DatLai = datLai, SoDienThoai = sdt, DaGui = !string.IsNullOrEmpty(sdt) });

    /// <summary>Gửi mã tới Zalo đã liên kết. Không nói rõ số có tồn tại hay không (chống dò số).</summary>
    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> GuiOtp(KhachOtpViewModel vm, CancellationToken ct)
    {
        var phone = TextNormalizer.Phone(vm.SoDienThoai);
        if (phone == null)
        {
            vm.Loi = "Số điện thoại chưa đúng. Vui lòng nhập số di động 10 chữ số.";
            return View("DangNhapOtp", vm);
        }
        var r = await _otpDelivery.SendAsync(phone, ct);
        vm.SoDienThoai = phone;
        vm.DaGui = true;
        vm.ThongBao = r switch
        {
            OtpDeliveryResult.DaGui => "Đã gửi mã 6 số tới Zalo của bạn. Mở Zalo để xem mã (hiệu lực 5 phút).",
            OtpDeliveryResult.QuaGioiHan => "Bạn đã lấy mã quá nhiều lần trong 1 giờ. Vui lòng thử lại sau.",
            _ => "Nếu số này đã liên kết Zalo, mã đã được gửi. Chưa nhận được? Mở Zalo, nhắn \"otp\" tới Zalo OA của trạm để nhận mã.",
        };
        return View("DangNhapOtp", vm);
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> XacNhanOtp(KhachOtpViewModel vm)
    {
        var phone = TextNormalizer.Phone(vm.SoDienThoai);
        var r = phone == null ? ServiceResult<Customer>.Fail("Số điện thoại chưa đúng.") : await _otp.VerifyAsync(phone, vm.MaOtp);
        if (!r.Ok)
        {
            vm.DaGui = true;
            vm.Loi = r.Error;
            vm.MaOtp = null;
            return View("DangNhapOtp", vm);
        }
        var c = r.Value!;
        if (!c.DaKichHoat || vm.DatLai)
        {
            // Đã xác minh chủ số qua Zalo → đặt mật khẩu (kích hoạt lần đầu / quên mật khẩu).
            var token = await _accounts.IssueActivationAsync(c.Id);
            return token == null ? RedirectToAction(nameof(DangNhap)) : RedirectToAction(nameof(KichHoat), new { t = token });
        }
        await SignInAsync(c);
        return RedirectToAction(nameof(Index));
    }

    private Task SignInAsync(Customer c) =>
        HttpContext.SignInAsync(CustomerAuth.Scheme, CustomerAuth.Principal(c), new AuthenticationProperties { IsPersistent = true });

    // ---------------- Ví & lịch sử ----------------

    public async Task<IActionResult> Index()
    {
        await using var db = _dbf.Create();
        await RedemptionService.ExpireOverdueAsync(db, Me);
        var c = await db.Customers.AsNoTracking().FirstAsync(x => x.Id == Me);
        var claims = await db.PointClaims.AsNoTracking().Include(x => x.Station)
            .Where(x => x.CustomerId == Me).OrderByDescending(x => x.NgayGui).Take(30).ToListAsync();
        var vm = new ViKhachViewModel
        {
            SoDienThoai = c.SoDienThoai,
            HoTen = c.HoTen,
            Vi = await LoyaltyWallets.ListAsync(db, Me),
            PhieuGanDay = claims,
            SoMaChuaDung = await db.Redemptions.CountAsync(r => r.CustomerId == Me && r.TrangThai == RedemptionStatus.ChuaDung),
        };
        var tids = claims.Select(x => x.TenantId).Distinct().ToList();
        vm.TenChuDauTu = await db.Tenants.Where(t => tids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Ten);
        vm.ZaloDaLienKet = await _zaloLinks.LinkedOaNamesAsync(Me, null);
        vm.MaLienKetZalo = TempData["MaLienKetZalo"] as string;
        vm.Xe = await CustomerVehicles.ListAsync(db, Me);
        vm.MaGioiThieu = await TramHub.Infrastructure.Shared.Wallet.Referrals.EnsureCodeAsync(db, Me);
        vm.LinkGioiThieu = _site.Url("/TichDiem?gt=" + vm.MaGioiThieu);
        vm.SoBanDaGioiThieu = await db.Customers.CountAsync(x => x.GioiThieuBoiId == Me);
        return View(vm);
    }

    // ---------------- Đánh giá trạm ----------------

    /// <summary>Khách chỉ đánh giá trạm đã sạc (phiếu được xác nhận) hoặc đã mua hàng ở đó.</summary>
    private static async Task<Station?> ReviewableStationAsync(AppDbContext db, string? maTram, int me, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(maTram)) return null;
        var st = await db.Stations.AsNoTracking().FirstOrDefaultAsync(s => s.MaTram == maTram.Trim().ToUpper() && s.DangHoatDong, ct);
        if (st == null) return null;
        var daDung = await db.PointClaims.AnyAsync(c => c.CustomerId == me && c.StationId == st.Id && c.TrangThai == ClaimStatus.DaXacNhan, ct)
                     || await db.PosOrders.AnyAsync(o => o.CustomerId == me && o.StationId == st.Id && o.TrangThai == TramHub.Core.Pos.PosOrderStatus.DaThanhToan, ct);
        return daDung ? st : null;
    }

    [HttpGet]
    public async Task<IActionResult> DanhGia(string? tram, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var st = await ReviewableStationAsync(db, tram, Me, ct);
        if (st == null)
        {
            TempData["Error"] = "Bạn chỉ đánh giá được trạm mình đã sạc (phiếu tích điểm đã được xác nhận) hoặc đã mua hàng.";
            return RedirectToAction(nameof(Index));
        }
        var old = await db.StationReviews.AsNoTracking().FirstOrDefaultAsync(r => r.StationId == st.Id && r.CustomerId == Me, ct);
        ViewBag.Tram = st;
        return View(old ?? new StationReview { StationId = st.Id, SoSao = 5 });
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> DanhGia(string? tram, int soSao, string? nhanXet, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var st = await ReviewableStationAsync(db, tram, Me, ct);
        if (st == null || !ReviewRules.ValidStars(soSao)) return RedirectToAction(nameof(Index));
        var r = await db.StationReviews.FirstOrDefaultAsync(x => x.StationId == st.Id && x.CustomerId == Me, ct);
        if (r == null)
        {
            r = new StationReview { TenantId = st.TenantId, StationId = st.Id, CustomerId = Me };
            db.StationReviews.Add(r);
        }
        else r.SuaLuc = DateTime.Now;
        r.SoSao = soSao;
        var text = nhanXet?.Trim();
        r.NhanXet = string.IsNullOrEmpty(text) ? null : text.Length > ReviewRules.MaxNhanXet ? text[..ReviewRules.MaxNhanXet] : text;
        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Cảm ơn bạn đã đánh giá!";
        return Redirect("/tram/" + Uri.EscapeDataString(st.MaTram) + "#danh-gia");
    }

    // ---------------- Xe của tôi ----------------

    /// <summary>Thêm xe mới hoặc chọn xe đã có làm "xe đang dùng" (phiếu không ghi biển số sẽ gắn xe này).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DungXe(string? bienSo, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var c = await db.Customers.FirstAsync(x => x.Id == Me, ct);
        var r = await CustomerVehicles.UseAsync(db, c, bienSo, DateTime.Now, boXeCuNhat: false, ct);
        switch (r)
        {
            case VehicleUseResult.KhongHopLe:
                TempData["Error"] = "Biển số chưa đúng. Ghi như trên biển xe, VD 51K-123.45.";
                break;
            case VehicleUseResult.QuaGioiHan:
                TempData["Error"] = $"Bạn đã lưu đủ {CustomerVehicle.ToiDaMoiKhach} xe. Xóa bớt một xe rồi thêm lại.";
                break;
            default:
                await db.SaveChangesAsync(ct);
                TempData["Success"] = $"Đang dùng xe {c.BienSo}.";
                break;
        }
        return RedirectToAction(nameof(Index), null, "xe");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> XoaXe(string? bienSo, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        if (await CustomerVehicles.RemoveAsync(db, Me, bienSo, ct))
        {
            await db.SaveChangesAsync(ct);
            TempData["Success"] = "Đã xóa xe khỏi danh sách.";
        }
        return RedirectToAction(nameof(Index), null, "xe");
    }

    /// <summary>Ảnh phiếu của chính khách.</summary>
    public async Task<IActionResult> Anh(long id)
    {
        await using var db = _dbf.Create();
        var path = await db.PointClaims.Where(c => c.Id == id && c.CustomerId == Me).Select(c => c.AnhPath).FirstOrDefaultAsync();
        return ReceiptFile.Serve(this, _storage, path);
    }

    // ---------------- Liên kết Zalo ----------------

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoMaLienKetZalo()
    {
        TempData["MaLienKetZalo"] = await _zaloLinks.CreateCodeAsync(Me, null);
        return RedirectToAction(nameof(Index), null, "zalo");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> HuyLienKetZalo()
    {
        await _zaloLinks.UnlinkCustomerAsync(Me);
        TempData["Success"] = "Đã hủy liên kết Zalo.";
        return RedirectToAction(nameof(Index));
    }

    // ---------------- Đổi quà ----------------

    public async Task<IActionResult> Qua(int id)
    {
        await using var db = _dbf.Create();
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (tenant == null) return NotFound();
        var vm = new QuaKhachViewModel
        {
            TenantId = id,
            TenChuDauTu = tenant.Ten,
            SoDu = await WalletLedger.AvailableAsync(db, Me, id),
            Qua = tenant.DangHoatDong
                ? await LoyaltyCatalog.OpenRewards(db, id).ToListAsync()
                : new(),
        };
        ViewData[RewardPlaces.ViewDataKey] = await RewardPlaces.LoadAsync(db, vm.Qua.Select(q => q.QuanId));
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DoiQua(int rewardId, int tenantId)
    {
        var r = await _redeem.RedeemAsync(Me, rewardId);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction(nameof(Qua), new { id = tenantId });
        }
        TempData["Success"] = $"Đổi quà thành công! Đưa mã {RedemptionCode.Display(r.Value!.MaKhuyenMai)} cho nhân viên khi sử dụng.";
        return RedirectToAction(nameof(Ma));
    }

    public async Task<IActionResult> Ma()
    {
        await using var db = _dbf.Create();
        await RedemptionService.ExpireOverdueAsync(db, Me);
        var list = await db.Redemptions.AsNoTracking().Where(r => r.CustomerId == Me)
            .OrderBy(r => r.TrangThai).ThenByDescending(r => r.NgayDoi).Take(100).ToListAsync();
        var tids = list.Select(r => r.TenantId).Distinct().ToList();
        var names = await db.Tenants.Where(t => tids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Ten);
        var rids = list.Select(r => r.RewardId).Distinct().ToList();
        var quanOf = await db.Rewards.Where(x => rids.Contains(x.Id) && x.QuanId != null).ToDictionaryAsync(x => x.Id, x => x.QuanId);
        var places = await RewardPlaces.LoadAsync(db, quanOf.Values);
        return View(list.Select(r => new MaKhachItem
        {
            Ma = r,
            TenChuDauTu = names.GetValueOrDefault(r.TenantId, ""),
            NoiNhan = quanOf.GetValueOrDefault(r.RewardId) is int q ? places.GetValueOrDefault(q) : null,
            QrDataUri = r.TrangThai == RedemptionStatus.ChuaDung ? QrImage.DataUri(RedemptionCode.Display(r.MaKhuyenMai), 6) : null,
        }).ToList());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> HuyMa(long id)
    {
        var r = await _redeem.CancelAsync(Me, id);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? $"Đã hủy mã và hoàn {r.Value!.SoDiem:N0} điểm." : r.Error;
        return RedirectToAction(nameof(Ma));
    }
}

/// <summary>Trả ảnh phiếu từ App_Data (ngoài wwwroot).</summary>
public static class ReceiptFile
{
    public static IActionResult Serve(ControllerBase c, StorageOptions storage, string? relative)
    {
        if (string.IsNullOrEmpty(relative)) return c.NotFound();
        string full;
        try { full = storage.Resolve(relative); }
        catch (InvalidOperationException) { return c.NotFound(); }
        if (!System.IO.File.Exists(full)) return c.NotFound();
        var mime = Path.GetExtension(full).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg",
        };
        c.Response.Headers.CacheControl = "private, max-age=3600";
        return c.PhysicalFile(full, mime);
    }
}
