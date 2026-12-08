using EVStation.Core.Shared;
using EVStation.Core.Shared.Text;
using EVStation.Infrastructure.Data;
using EVStation.Web.Infrastructure;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Web.Areas.Platform.Controllers;

/// <summary>Quản trị nền tảng: tạo / sửa / tạm ngưng chủ đầu tư.</summary>
[Area("Platform"), Authorize(Policy = Policies.SuperAdmin)]
public class ChuDauTuController : Controller
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly AuditWriter _audit;

    public ChuDauTuController(AppDbContext db, UserManager<ApplicationUser> users, AuditWriter audit)
    {
        _db = db;
        _users = users;
        _audit = audit;
    }

    public async Task<IActionResult> Index()
    {
        var items = await _db.Tenants.AsNoTracking()
            .OrderByDescending(t => t.DangHoatDong).ThenBy(t => t.Ten)
            .Select(t => new TenantListItem
            {
                Id = t.Id,
                Ten = t.Ten,
                NguoiLienHe = t.NguoiLienHe,
                SoDienThoai = t.SoDienThoai,
                DangHoatDong = t.DangHoatDong,
                NgayTao = t.NgayTao,
                SoTram = _db.Stations.Count(s => s.TenantId == t.Id),
                SoPhien = _db.ChargingSessions.Count(s => s.TenantId == t.Id),
                SoTaiKhoan = _db.Users.Count(u => u.TenantId == t.Id),
                EnableLoyalty = t.EnableLoyalty,
                EnablePos = t.EnablePos,
                EnableCarWashIoT = t.EnableCarWashIoT,
            })
            .ToListAsync();
        return View(items);
    }

    [HttpGet]
    public IActionResult Create() => View("Form", new TenantFormViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TenantFormViewModel vm)
    {
        var phone = TextNormalizer.Phone(vm.SoDienThoai);
        if (phone == null) ModelState.AddModelError(nameof(vm.SoDienThoai), "Số điện thoại không hợp lệ (10 số, bắt đầu bằng 0).");
        if (string.IsNullOrWhiteSpace(vm.MatKhau)) ModelState.AddModelError(nameof(vm.MatKhau), "Vui lòng đặt mật khẩu cho chủ đầu tư.");
        if (phone != null && await _users.FindByNameAsync(phone) != null)
            ModelState.AddModelError(nameof(vm.SoDienThoai), "Số điện thoại này đã có tài khoản.");
        if (!ModelState.IsValid) return View("Form", vm);

        await using var tx = await _db.Database.BeginTransactionAsync();
        var tenant = new Tenant
        {
            Ten = vm.Ten.Trim(),
            NguoiLienHe = vm.NguoiLienHe.Trim(),
            SoDienThoai = phone,
            Email = vm.Email?.Trim(),
            DiaChi = vm.DiaChi?.Trim(),
            EnableLoyalty = vm.EnableLoyalty,
            EnablePos = vm.EnablePos,
            EnableCarWashIoT = vm.EnableCarWashIoT,
        };
        _db.Tenants.Add(tenant);
        await _db.SaveChangesAsync();

        var owner = new ApplicationUser
        {
            UserName = phone,
            PhoneNumber = phone,
            Email = vm.Email?.Trim(),
            HoTen = vm.NguoiLienHe.Trim(),
            TenantId = tenant.Id,
        };
        var result = await _users.CreateAsync(owner, vm.MatKhau!);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError(string.Empty, e.Description);
            return View("Form", vm); // tx tự hoàn tác khi dispose
        }
        await _users.AddToRoleAsync(owner, Roles.ChuDauTu);

        _audit.Add("Tạo chủ đầu tư", $"{tenant.Ten} – tài khoản {phone}", tenant.Id);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        TempData["Success"] = $"Đã tạo chủ đầu tư \"{tenant.Ten}\". Tài khoản đăng nhập: {phone}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var t = await _db.Tenants.FindAsync(id);
        if (t == null) return NotFound();
        return View("Form", new TenantFormViewModel
        {
            Id = t.Id, Ten = t.Ten, NguoiLienHe = t.NguoiLienHe ?? "", SoDienThoai = t.SoDienThoai ?? "",
            Email = t.Email, DiaChi = t.DiaChi,
            EnableLoyalty = t.EnableLoyalty, EnablePos = t.EnablePos, EnableCarWashIoT = t.EnableCarWashIoT,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, TenantFormViewModel vm)
    {
        var t = await _db.Tenants.FindAsync(id);
        if (t == null) return NotFound();
        if (!ModelState.IsValid) return View("Form", vm);

        t.Ten = vm.Ten.Trim();
        t.NguoiLienHe = vm.NguoiLienHe.Trim();
        t.Email = vm.Email?.Trim();
        t.DiaChi = vm.DiaChi?.Trim();
        var goiCu = TenantModules.Describe(t);
        t.EnableLoyalty = vm.EnableLoyalty;
        t.EnablePos = vm.EnablePos;
        t.EnableCarWashIoT = vm.EnableCarWashIoT;
        if (TenantModules.Describe(t) != goiCu) _audit.Add("Đổi gói dịch vụ", $"{t.Ten}: {goiCu} → {TenantModules.Describe(t)}", id);

        // Đặt lại mật khẩu tài khoản chủ đầu tư (nếu nhập).
        if (!string.IsNullOrWhiteSpace(vm.MatKhau))
        {
            var owners = await _users.GetUsersInRoleAsync(Roles.ChuDauTu);
            var owner = owners.FirstOrDefault(u => u.TenantId == id);
            if (owner != null)
            {
                var token = await _users.GeneratePasswordResetTokenAsync(owner);
                var r = await _users.ResetPasswordAsync(owner, token, vm.MatKhau);
                if (!r.Succeeded)
                {
                    foreach (var e in r.Errors) ModelState.AddModelError(string.Empty, e.Description);
                    return View("Form", vm);
                }
                _audit.Add("Đặt lại mật khẩu chủ đầu tư", owner.UserName, id);
            }
        }

        _audit.Add("Sửa chủ đầu tư", t.Ten, id);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu thông tin chủ đầu tư.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(int id)
    {
        var t = await _db.Tenants.FindAsync(id);
        if (t == null) return NotFound();
        t.DangHoatDong = !t.DangHoatDong;
        _audit.Add(t.DangHoatDong ? "Mở lại chủ đầu tư" : "Tạm ngưng chủ đầu tư", t.Ten, id);
        await _db.SaveChangesAsync();

        if (!t.DangHoatDong)
        {
            // Đăng xuất mọi tài khoản của chủ đầu tư trong vòng 1 phút.
            foreach (var u in await _db.Users.Where(u => u.TenantId == id).ToListAsync())
                await _users.UpdateSecurityStampAsync(u);
        }

        TempData["Success"] = t.DangHoatDong ? $"Đã mở lại \"{t.Ten}\"." : $"Đã tạm ngưng \"{t.Ten}\" — các tài khoản của họ sẽ bị đăng xuất.";
        return RedirectToAction(nameof(Index));
    }
}
