using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>Chủ đầu tư quản lý tài khoản nhân viên và trạm được gán.</summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu)]
public class NhanVienController : Controller
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly ITenantContext _tenant;
    private readonly AuditWriter _audit;

    public NhanVienController(AppDbContext db, UserManager<ApplicationUser> users, ITenantContext tenant, AuditWriter audit)
    {
        _db = db;
        _users = users;
        _tenant = tenant;
        _audit = audit;
    }

    private int TenantId => _tenant.TenantId!.Value;

    public async Task<IActionResult> Index()
    {
        var staff = (await _users.GetUsersInRoleAsync(Roles.NhanVien)).Where(u => u.TenantId == TenantId).ToList();
        var ids = staff.Select(u => u.Id).ToList();
        var assigned = await _db.StaffStations.AsNoTracking().Include(s => s.Station)
            .Where(s => ids.Contains(s.UserId)).ToListAsync();
        var items = staff.OrderByDescending(u => u.DangHoatDong).ThenBy(u => u.HoTen).Select(u => new StaffListItem
        {
            Id = u.Id,
            HoTen = u.HoTen,
            SoDienThoai = u.UserName,
            DangHoatDong = u.DangHoatDong,
            Trams = assigned.Where(a => a.UserId == u.Id).Select(a => a.Station!.TenTram).OrderBy(t => t).ToList(),
        }).ToList();
        return View(items);
    }

    [HttpGet]
    public async Task<IActionResult> Create() =>
        View("Form", new StaffFormViewModel { TatCaTram = await AllStationsAsync() });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(StaffFormViewModel vm)
    {
        var phone = TextNormalizer.Phone(vm.SoDienThoai);
        if (phone == null) ModelState.AddModelError(nameof(vm.SoDienThoai), "Số điện thoại không hợp lệ (10 số, bắt đầu bằng 0).");
        else if (await _users.FindByNameAsync(phone) != null) ModelState.AddModelError(nameof(vm.SoDienThoai), "Số điện thoại này đã có tài khoản.");
        if (string.IsNullOrWhiteSpace(vm.MatKhau)) ModelState.AddModelError(nameof(vm.MatKhau), "Vui lòng đặt mật khẩu.");
        if (vm.DangHoatDong && await PlanLimits.CanAddStaffAsync(_db, TenantId) is { } gioiHan) ModelState.AddModelError(string.Empty, gioiHan);
        if (!ModelState.IsValid)
        {
            vm.TatCaTram = await AllStationsAsync();
            return View("Form", vm);
        }

        await using var tx = await _db.Database.BeginTransactionAsync();
        var user = new ApplicationUser
        {
            UserName = phone, PhoneNumber = phone, HoTen = vm.HoTen.Trim(), TenantId = TenantId, DangHoatDong = vm.DangHoatDong,
        };
        var r = await _users.CreateAsync(user, vm.MatKhau!);
        if (!r.Succeeded)
        {
            foreach (var e in r.Errors) ModelState.AddModelError(string.Empty, e.Description);
            vm.TatCaTram = await AllStationsAsync();
            return View("Form", vm);
        }
        await _users.AddToRoleAsync(user, Roles.NhanVien);
        await SetStationsAsync(user.Id, vm.TramIds);
        _audit.Add("Thêm nhân viên", $"{user.HoTen} – {phone}");
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        TempData["Success"] = $"Đã tạo tài khoản nhân viên {user.HoTen} ({phone}).";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var u = await FindStaffAsync(id);
        if (u == null) return NotFound();
        return View("Form", new StaffFormViewModel
        {
            Id = u.Id, HoTen = u.HoTen, SoDienThoai = u.UserName ?? "", DangHoatDong = u.DangHoatDong,
            TramIds = await _db.StaffStations.Where(s => s.UserId == u.Id).Select(s => s.StationId).ToListAsync(),
            TatCaTram = await AllStationsAsync(),
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, StaffFormViewModel vm)
    {
        var u = await FindStaffAsync(id);
        if (u == null) return NotFound();
        if (!u.DangHoatDong && vm.DangHoatDong && await PlanLimits.CanAddStaffAsync(_db, TenantId) is { } gioiHan)
            ModelState.AddModelError(string.Empty, gioiHan);
        if (!ModelState.IsValid)
        {
            vm.TatCaTram = await AllStationsAsync();
            return View("Form", vm);
        }

        var wasActive = u.DangHoatDong;
        u.HoTen = vm.HoTen.Trim();
        u.DangHoatDong = vm.DangHoatDong;
        await _users.UpdateAsync(u);

        if (!string.IsNullOrWhiteSpace(vm.MatKhau))
        {
            var token = await _users.GeneratePasswordResetTokenAsync(u);
            var r = await _users.ResetPasswordAsync(u, token, vm.MatKhau);
            if (!r.Succeeded)
            {
                foreach (var e in r.Errors) ModelState.AddModelError(string.Empty, e.Description);
                vm.TatCaTram = await AllStationsAsync();
                return View("Form", vm);
            }
        }
        if (wasActive && !u.DangHoatDong) await _users.UpdateSecurityStampAsync(u);

        await SetStationsAsync(u.Id, vm.TramIds);
        _audit.Add("Sửa nhân viên", $"{u.HoTen} – {u.UserName}");
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu thông tin nhân viên.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<ApplicationUser?> FindStaffAsync(string id)
    {
        var u = await _users.FindByIdAsync(id);
        if (u == null || u.TenantId != TenantId || !await _users.IsInRoleAsync(u, Roles.NhanVien)) return null;
        return u;
    }

    private Task<List<Station>> AllStationsAsync() =>
        _db.Stations.AsNoTracking().OrderBy(s => s.TenTram).ToListAsync();

    private async Task SetStationsAsync(string userId, List<int> stationIds)
    {
        var valid = await _db.Stations.Where(s => stationIds.Contains(s.Id)).Select(s => s.Id).ToListAsync();
        var current = await _db.StaffStations.Where(s => s.UserId == userId).ToListAsync();
        _db.StaffStations.RemoveRange(current.Where(c => !valid.Contains(c.StationId)));
        foreach (var sid in valid.Where(v => current.All(c => c.StationId != v)))
            _db.StaffStations.Add(new StaffStation { UserId = userId, StationId = sid });
    }
}
