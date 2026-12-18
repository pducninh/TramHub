using TramHub.Core.Shared.Security;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Controllers;

/// <summary>Tài khoản quản trị: đăng nhập (kèm xác thực 2 lớp nếu bật), đổi mật khẩu, bật / tắt 2 lớp.</summary>
public class TaiKhoanController : Controller
{
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly UserManager<ApplicationUser> _users;
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly SiteOptions _site;
    private readonly SecurityOptions _security;

    public TaiKhoanController(SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users, AppDbContext db,
        AuditWriter audit, SiteOptions site, SecurityOptions security)
    {
        _signIn = signIn;
        _users = users;
        _db = db;
        _audit = audit;
        _site = site;
        _security = security;
    }

    [AllowAnonymous, HttpGet]
    public IActionResult DangNhap(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect(SafeReturn(returnUrl));
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    /// <summary>
    /// Giới hạn theo IP (chống thử một mật khẩu cho nhiều tài khoản) + khóa tài khoản 10 phút sau 5 lần sai.
    /// Trạng thái tài khoản / chủ đầu tư CHỈ báo sau khi mật khẩu đúng — không để người lạ dò số nào là tài khoản quản trị.
    /// </summary>
    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> DangNhap(LoginViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var phone = TextNormalizer.Phone(vm.SoDienThoai) ?? vm.SoDienThoai.Trim();
        var user = await _users.FindByNameAsync(phone);
        const string wrong = "Số điện thoại hoặc mật khẩu không đúng.";
        if (user == null)
        {
            ModelState.AddModelError(string.Empty, wrong);
            return View(vm);
        }

        var check = await _signIn.CheckPasswordSignInAsync(user, vm.MatKhau, lockoutOnFailure: true);
        if (!check.Succeeded)
        {
            ModelState.AddModelError(string.Empty, check.IsLockedOut ? "Nhập sai quá nhiều lần. Vui lòng thử lại sau 10 phút." : wrong);
            return View(vm);
        }

        if (!user.DangHoatDong)
        {
            ModelState.AddModelError(string.Empty, "Tài khoản đã bị khóa. Vui lòng liên hệ quản lý.");
            return View(vm);
        }

        if (user.TenantId is int tid)
        {
            var tenantActive = await _db.Tenants.IgnoreQueryFilters().Where(t => t.Id == tid).Select(t => t.DangHoatDong).FirstOrDefaultAsync();
            if (!tenantActive)
            {
                ModelState.AddModelError(string.Empty, "Tài khoản chủ đầu tư đang tạm ngưng. Vui lòng liên hệ nhà cung cấp dịch vụ.");
                return View(vm);
            }
        }

        if (!user.TwoFactorEnabled)
        {
            await _signIn.SignInAsync(user, vm.GhiNho);
            return LocalRedirect(SafeReturn(vm.ReturnUrl));
        }

        // Có 2 lớp: để Identity xử lý (trình duyệt đã "nhớ thiết bị" thì vào thẳng, còn lại giữ cookie tạm chờ mã).
        var r = await _signIn.PasswordSignInAsync(user, vm.MatKhau, vm.GhiNho, lockoutOnFailure: true);
        if (r.Succeeded) return LocalRedirect(SafeReturn(vm.ReturnUrl));
        if (r.RequiresTwoFactor) return RedirectToAction(nameof(XacThuc2Lop), new { returnUrl = vm.ReturnUrl, ghiNho = vm.GhiNho });
        ModelState.AddModelError(string.Empty, r.IsLockedOut ? "Nhập sai quá nhiều lần. Vui lòng thử lại sau 10 phút." : wrong);
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DangXuat()
    {
        await _signIn.SignOutAsync();
        return Redirect("~/");
    }

    [HttpGet]
    public IActionResult DoiMatKhau() => View(new ChangePasswordViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DoiMatKhau(ChangePasswordViewModel vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(DangNhap));

        var result = await _users.ChangePasswordAsync(user, vm.MatKhauCu, vm.MatKhauMoi);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError(string.Empty, e.Description);
            return View(vm);
        }
        await _signIn.RefreshSignInAsync(user);
        TempData["Success"] = "Đã đổi mật khẩu.";
        return Redirect("~/quan-ly");
    }

    // ---------------- Xác thực 2 lớp ----------------

    /// <summary>Bước 2 khi đăng nhập: mật khẩu đã đúng, Identity giữ người dùng trong cookie tạm (5 phút) chờ mã.</summary>
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> XacThuc2Lop(string? returnUrl, bool ghiNho = false, bool duPhong = false)
    {
        if (await _signIn.GetTwoFactorAuthenticationUserAsync() == null) return RedirectToAction(nameof(DangNhap), new { returnUrl });
        return View(new TwoFactorLoginViewModel { ReturnUrl = returnUrl, GhiNho = ghiNho, DungMaDuPhong = duPhong });
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> XacThuc2Lop(TwoFactorLoginViewModel vm)
    {
        var user = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (user == null)
        {
            TempData["Error"] = "Phiên đăng nhập đã quá 5 phút. Vui lòng đăng nhập lại.";
            return RedirectToAction(nameof(DangNhap), new { returnUrl = vm.ReturnUrl });
        }

        Microsoft.AspNetCore.Identity.SignInResult r;
        if (vm.DungMaDuPhong)
        {
            var code = TwoFactorRules.NormalizeRecoveryCode(vm.Ma);
            r = code == null ? Microsoft.AspNetCore.Identity.SignInResult.Failed : await _signIn.TwoFactorRecoveryCodeSignInAsync(code);
        }
        else
        {
            var code = TwoFactorRules.NormalizeCode(vm.Ma);
            r = code == null ? Microsoft.AspNetCore.Identity.SignInResult.Failed : await _signIn.TwoFactorAuthenticatorSignInAsync(code, vm.GhiNho, vm.NhoThietBi);
        }
        if (r.Succeeded)
        {
            if (vm.DungMaDuPhong)
            {
                var left = await _users.CountRecoveryCodesAsync(user);
                TempData["Error"] = $"Bạn vừa dùng mã dự phòng (còn {left} mã). Nếu đã mất điện thoại, hãy vào Xác thực 2 lớp để tắt rồi bật lại với điện thoại mới.";
            }
            return LocalRedirect(SafeReturn(vm.ReturnUrl));
        }
        ModelState.AddModelError(string.Empty, r.IsLockedOut
            ? "Nhập sai quá nhiều lần. Vui lòng thử lại sau 10 phút."
            : vm.DungMaDuPhong ? "Mã dự phòng không đúng hoặc đã dùng rồi." : "Mã không đúng hoặc đã hết hạn. Mở ứng dụng xác thực và nhập mã đang hiện.");
        vm.Ma = null;
        return View(vm);
    }

    /// <summary>Bật / tắt xác thực 2 lớp, tạo lại mã dự phòng (mọi tài khoản quản trị).</summary>
    [HttpGet]
    public async Task<IActionResult> BaoMat2Lop()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(DangNhap));
        return View(await SetupAsync(user));
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> BatHaiLop(string? ma)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(DangNhap));
        if (user.TwoFactorEnabled) return RedirectToAction(nameof(BaoMat2Lop));
        if (!await CodeValidAsync(user, ma))
        {
            var vm = await SetupAsync(user);
            vm.Loi = "Mã không đúng. Kiểm tra giờ trên điện thoại đã tự động, rồi nhập mã 6 số đang hiện trong ứng dụng.";
            return View(nameof(BaoMat2Lop), vm);
        }
        await _users.SetTwoFactorEnabledAsync(user, true);
        var codes = await _users.GenerateNewTwoFactorRecoveryCodesAsync(user, TwoFactorRules.RecoveryCodeCount);
        await _signIn.RefreshSignInAsync(user);
        _audit.Add("Bật xác thực 2 lớp", user.UserName);
        await _db.SaveChangesAsync();
        return View("MaDuPhong", codes?.ToList() ?? []);
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> TaoLaiMaDuPhong(string? ma)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(DangNhap));
        if (!user.TwoFactorEnabled || !await CodeValidAsync(user, ma))
        {
            TempData["Error"] = "Mã không đúng — chưa tạo lại mã dự phòng.";
            return RedirectToAction(nameof(BaoMat2Lop));
        }
        var codes = await _users.GenerateNewTwoFactorRecoveryCodesAsync(user, TwoFactorRules.RecoveryCodeCount);
        _audit.Add("Tạo lại mã dự phòng 2 lớp", user.UserName);
        await _db.SaveChangesAsync();
        return View("MaDuPhong", codes?.ToList() ?? []);
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> TatHaiLop(string? ma)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(DangNhap));
        if (!user.TwoFactorEnabled || !await CodeValidAsync(user, ma))
        {
            TempData["Error"] = "Mã không đúng — xác thực 2 lớp vẫn đang bật.";
            return RedirectToAction(nameof(BaoMat2Lop));
        }
        await _users.SetTwoFactorEnabledAsync(user, false);
        await _users.ResetAuthenticatorKeyAsync(user); // khóa cũ trong ứng dụng hết dùng được
        await _signIn.ForgetTwoFactorClientAsync();
        await _signIn.RefreshSignInAsync(user);
        _audit.Add("Tắt xác thực 2 lớp", user.UserName);
        await _db.SaveChangesAsync();
        TempData["Success"] = _security.Required(User)
            ? "Đã tắt xác thực 2 lớp cũ. Tài khoản của bạn bắt buộc dùng 2 lớp — quét mã mới bên dưới bằng điện thoại đang dùng."
            : "Đã tắt xác thực 2 lớp.";
        return RedirectToAction(nameof(BaoMat2Lop));
    }

    /// <summary>Mã 6 số hiện tại từ ứng dụng (KHÔNG nhận mã dự phòng cho thao tác đổi cấu hình).</summary>
    private async Task<bool> CodeValidAsync(ApplicationUser user, string? raw) =>
        TwoFactorRules.NormalizeCode(raw) is { } code
        && await _users.VerifyTwoFactorTokenAsync(user, _users.Options.Tokens.AuthenticatorTokenProvider, code);

    private async Task<TwoFactorSetupViewModel> SetupAsync(ApplicationUser user)
    {
        var vm = new TwoFactorSetupViewModel { DaBat = user.TwoFactorEnabled, BatBuoc = _security.Required(User) };
        if (vm.DaBat)
        {
            vm.SoMaDuPhongConLai = await _users.CountRecoveryCodesAsync(user);
            return vm;
        }
        var key = await _users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await _users.ResetAuthenticatorKeyAsync(user);
            key = await _users.GetAuthenticatorKeyAsync(user);
            await _signIn.RefreshSignInAsync(user); // đặt khóa làm đổi SecurityStamp — giữ phiên hiện tại
        }
        vm.KhoaHienThi = TwoFactorRules.FormatKey(key!);
        vm.QrCode = QrImage.DataUri(TwoFactorRules.AuthenticatorUri(_site.Ten, user.UserName ?? user.Id, key!), 5);
        return vm;
    }

    [AllowAnonymous]
    public IActionResult TuChoi() => View();

    private string SafeReturn(string? url) => !string.IsNullOrEmpty(url) && Url.IsLocalUrl(url) ? url : "~/quan-ly";
}
