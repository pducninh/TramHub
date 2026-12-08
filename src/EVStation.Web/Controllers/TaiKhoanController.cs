using EVStation.Core.Shared.Text;
using EVStation.Infrastructure.Data;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Web.Controllers;

public class TaiKhoanController : Controller
{
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly UserManager<ApplicationUser> _users;
    private readonly AppDbContext _db;

    public TaiKhoanController(SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users, AppDbContext db)
    {
        _signIn = signIn;
        _users = users;
        _db = db;
    }

    [AllowAnonymous, HttpGet]
    public IActionResult DangNhap(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true) return LocalRedirect(SafeReturn(returnUrl));
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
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

        var result = await _signIn.PasswordSignInAsync(user, vm.MatKhau, vm.GhiNho, lockoutOnFailure: true);
        if (result.Succeeded) return LocalRedirect(SafeReturn(vm.ReturnUrl));
        if (result.IsLockedOut)
            ModelState.AddModelError(string.Empty, "Nhập sai quá nhiều lần. Vui lòng thử lại sau 10 phút.");
        else
            ModelState.AddModelError(string.Empty, wrong);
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

    [AllowAnonymous]
    public IActionResult TuChoi() => View();

    private string SafeReturn(string? url) => !string.IsNullOrEmpty(url) && Url.IsLocalUrl(url) ? url : "~/quan-ly";
}
