using EVStation.Core.Shared;
using EVStation.Core.Loyalty;
using EVStation.Core.Shared.Text;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Loyalty;
using EVStation.Infrastructure.Shared;
using EVStation.Infrastructure.Channels.Zalo;
using EVStation.Web.Infrastructure;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using EVStation.Infrastructure.Shared.Wallet;

namespace EVStation.Web.Controllers;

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

    public KhachController(CustomerAccountService accounts, RedemptionService redeem, SystemDbFactory dbf, StorageOptions storage,
        ZaloLinkService zaloLinks, ZaloOtpDelivery otpDelivery, OtpService otp)
    {
        _accounts = accounts;
        _redeem = redeem;
        _dbf = dbf;
        _storage = storage;
        _zaloLinks = zaloLinks;
        _otpDelivery = otpDelivery;
        _otp = otp;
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
        return View(vm);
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
                ? await db.Rewards.AsNoTracking().Where(r => r.TenantId == id && r.DangMo && (r.SoLuongCon == null || r.SoLuongCon > 0))
                    .OrderBy(r => r.ThuTu).ThenBy(r => r.SoDiem).ToListAsync()
                : new(),
        };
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
        return View(list.Select(r => new MaKhachItem
        {
            Ma = r,
            TenChuDauTu = names.GetValueOrDefault(r.TenantId, ""),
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
