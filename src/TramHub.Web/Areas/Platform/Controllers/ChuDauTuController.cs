using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Core.Shared.Discovery;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Platform.Controllers;

/// <summary>Quản trị nền tảng: tạo / sửa / tạm ngưng chủ đầu tư.</summary>
[Area("Platform"), Authorize(Policy = Policies.SuperAdmin)]
public class ChuDauTuController : Controller
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly AuditWriter _audit;
    private readonly BillingService _billing;

    public ChuDauTuController(AppDbContext db, UserManager<ApplicationUser> users, AuditWriter audit, BillingService billing)
    {
        _db = db;
        _users = users;
        _audit = audit;
        _billing = billing;
    }

    public async Task<IActionResult> Index(string? tinh = null, string? trangThai = null, string? q = null)
    {
        var all = await _db.Tenants.AsNoTracking()
            .OrderByDescending(t => t.DangHoatDong).ThenBy(t => t.Ten)
            .Select(t => new TenantListItem
            {
                Id = t.Id,
                Ten = t.Ten,
                Slug = t.Slug,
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
                HetHan = t.HetHan,
                LaDungThu = t.LaDungThu,
                TenGoi = t.Plan != null ? t.Plan.Ten : null,
            })
            .ToListAsync();

        var stations = await _db.Stations.AsNoTracking()
            .Select(s => new { s.Id, s.TenantId, s.TinhThanh })
            .ToListAsync();

        var sessionsByStation = await _db.ChargingSessions.AsNoTracking()
            .GroupBy(c => c.StationId)
            .Select(g => new { StationId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.StationId, x => x.Count);

        var provincesByTenant = stations
            .Where(s => !string.IsNullOrWhiteSpace(s.TinhThanh))
            .GroupBy(s => s.TenantId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(s => s.TinhThanh!).Distinct().OrderBy(p => p).ToList());

        foreach (var item in all)
            if (provincesByTenant.TryGetValue(item.Id, out var list))
                item.TinhThanh = list;

        // Thống kê toàn nền tảng theo tỉnh/thành (dựa trên trạm của các chủ đầu tư).
        var stats = stations
            .Where(s => !string.IsNullOrWhiteSpace(s.TinhThanh))
            .GroupBy(s => s.TinhThanh!)
            .Select(g => new ProvinceTenantStat
            {
                Ten = g.Key,
                FilterValue = g.Key,
                SoChuDauTu = g.Select(s => s.TenantId).Distinct().Count(),
                SoTram = g.Count(),
                SoPhien = g.Sum(s => sessionsByStation.GetValueOrDefault(s.Id)),
            })
            .OrderByDescending(x => x.SoTram)
            .ThenByDescending(x => x.SoChuDauTu)
            .ThenBy(x => x.Ten)
            .ToList();

        var unmappedTenants = all.Where(t => t.TinhThanh.Count == 0).ToList();
        if (unmappedTenants.Count > 0)
        {
            var unmappedStations = stations.Where(s => string.IsNullOrWhiteSpace(s.TinhThanh)).ToList();
            stats.Add(new ProvinceTenantStat
            {
                Ten = "Chưa khai báo tỉnh/thành",
                FilterValue = TenantIndexViewModel.ChuaKhaiBao,
                SoChuDauTu = unmappedTenants.Count,
                SoTram = unmappedStations.Count,
                SoPhien = unmappedStations.Sum(s => sessionsByStation.GetValueOrDefault(s.Id)),
            });
        }

        // Lọc danh sách hiển thị
        IEnumerable<TenantListItem> filtered = all;
        var normTinh = tinh == TenantIndexViewModel.ChuaKhaiBao ? TenantIndexViewModel.ChuaKhaiBao : Provinces.Normalize(tinh);
        if (normTinh == TenantIndexViewModel.ChuaKhaiBao)
            filtered = filtered.Where(t => t.TinhThanh.Count == 0);
        else if (normTinh != null)
            filtered = filtered.Where(t => t.TinhThanh.Contains(normTinh));

        if (trangThai == "active") filtered = filtered.Where(t => t.DangHoatDong);
        else if (trangThai == "inactive") filtered = filtered.Where(t => !t.DangHoatDong);

        var key = TextNormalizer.Key(q);
        if (!string.IsNullOrEmpty(key))
        {
            filtered = filtered.Where(t =>
                TextNormalizer.Key(t.Ten).Contains(key)
                || TextNormalizer.Key(t.NguoiLienHe).Contains(key)
                || TextNormalizer.Key(t.SoDienThoai).Contains(key)
                || TextNormalizer.Key(t.Slug).Contains(key));
        }

        var listOut = filtered.ToList();
        return View(new TenantIndexViewModel
        {
            Tinh = normTinh,
            TrangThai = trangThai,
            TuKhoa = q,
            TongChuDauTu = listOut.Count,
            DangHoatDong = listOut.Count(t => t.DangHoatDong),
            TongTram = listOut.Sum(t => t.SoTram),
            TongPhien = listOut.Sum(t => t.SoPhien),
            SoTinhCoTram = stats.Count(s => s.FilterValue != TenantIndexViewModel.ChuaKhaiBao),
            ThongKeTinh = stats,
            DanhSach = listOut,
        });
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
        var slug = TextNormalizer.Slug(string.IsNullOrWhiteSpace(vm.Slug) ? vm.Ten : vm.Slug);
        if (string.IsNullOrEmpty(slug))
            ModelState.AddModelError(nameof(vm.Slug), "Đường dẫn ngắn chỉ gồm chữ thường, số và dấu gạch ngang.");
        else if (await _db.Tenants.AnyAsync(x => x.Slug == slug))
            ModelState.AddModelError(nameof(vm.Slug), $"Đường dẫn \"{slug}\" đã được chủ đầu tư khác sử dụng.");
        if (!ModelState.IsValid) return View("Form", vm);

        await using var tx = await _db.Database.BeginTransactionAsync();
        var tenant = new Tenant
        {
            Ten = vm.Ten.Trim(),
            Slug = slug,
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

        // Chủ đầu tư mới bắt đầu bằng gói dùng thử (đổi gói ở trang Gói của chủ đầu tư).
        var trial = await _billing.StartTrialAsync(_db, tenant, User.Identity?.Name ?? "");
        if (!trial.Ok)
        {
            ModelState.AddModelError(string.Empty, trial.Error!);
            return View("Form", vm); // tx tự hoàn tác khi dispose
        }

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
            Id = t.Id, Ten = t.Ten, Slug = t.Slug, NguoiLienHe = t.NguoiLienHe ?? "", SoDienThoai = t.SoDienThoai ?? "",
            Email = t.Email, DiaChi = t.DiaChi,
            EnableLoyalty = t.EnableLoyalty, EnablePos = t.EnablePos, EnableCarWashIoT = t.EnableCarWashIoT,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, TenantFormViewModel vm)
    {
        var t = await _db.Tenants.FindAsync(id);
        if (t == null) return NotFound();
        var slug = TextNormalizer.Slug(string.IsNullOrWhiteSpace(vm.Slug) ? vm.Ten : vm.Slug);
        if (string.IsNullOrEmpty(slug))
            ModelState.AddModelError(nameof(vm.Slug), "Đường dẫn ngắn chỉ gồm chữ thường, số và dấu gạch ngang.");
        else if (await _db.Tenants.AnyAsync(x => x.Id != id && x.Slug == slug))
            ModelState.AddModelError(nameof(vm.Slug), $"Đường dẫn \"{slug}\" đã được chủ đầu tư khác sử dụng.");
        if (!ModelState.IsValid) return View("Form", vm);

        t.Ten = vm.Ten.Trim();
        t.Slug = slug;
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

    // ------------------------------------------------------------------ gói dịch vụ của chủ đầu tư

    public async Task<IActionResult> Goi(int id, CancellationToken ct)
    {
        var t = await _db.Tenants.AsNoTracking().Include(x => x.Plan).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t == null) return NotFound();
        return View(new TenantBillingViewModel
        {
            Tenant = t,
            Access = SubscriptionRules.Evaluate(t, DateTime.Now),
            Plans = await _db.Plans.AsNoTracking().OrderBy(p => p.ThuTu).ToListAsync(ct),
            Invoices = await _db.Invoices.AsNoTracking().Where(i => i.TenantId == id).OrderByDescending(i => i.Id).Take(50).ToListAsync(ct),
            History = await _db.SubscriptionHistories.AsNoTracking().Where(h => h.TenantId == id).OrderByDescending(h => h.Id).Take(50).ToListAsync(ct),
            SoTramHoatDong = await _db.Stations.CountAsync(s => s.TenantId == id && s.DangHoatDong, ct),
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GiaHanDungThu(int id, string? lyDo, CancellationToken ct)
    {
        var r = await _billing.ExtendTrialAsync(_db, id, lyDo ?? "", User.Identity?.Name ?? "", ct);
        return await AfterBillingChangeAsync(id, r.Ok ? null : r.Error, "Gia hạn dùng thử", lyDo, ct,
            r.Ok ? $"Đã gia hạn dùng thử đến hết {r.Value!.HetHan:dd/MM/yyyy}." : null);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TangNgay(int id, int soNgay, string? lyDo, CancellationToken ct)
    {
        var r = await _billing.GrantDaysAsync(_db, id, soNgay, lyDo ?? "", User.Identity?.Name ?? "", ct);
        return await AfterBillingChangeAsync(id, r.Ok ? null : r.Error, "Tặng ngày sử dụng", $"+{soNgay} ngày: {lyDo}", ct,
            r.Ok ? $"Đã tặng {soNgay} ngày — dùng đến hết {r.Value!.HetHan:dd/MM/yyyy}." : null);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DatGoi(int id, int planId, DateTime? hetHan, bool khongGioiHan, string? lyDo, CancellationToken ct)
    {
        if (!khongGioiHan && hetHan == null)
            return await AfterBillingChangeAsync(id, "Chọn ngày hết hạn hoặc đánh dấu không giới hạn.", "", null, ct, null);
        var r = await _billing.SetPlanAsync(_db, id, planId, khongGioiHan ? null : hetHan, lyDo ?? "", User.Identity?.Name ?? "", ct);
        return await AfterBillingChangeAsync(id, r.Ok ? null : r.Error, "Đổi gói / hạn",
            $"{(khongGioiHan ? "không giới hạn" : $"hết hạn {hetHan:dd/MM/yyyy}")}: {lyDo}", ct, r.Ok ? "Đã cập nhật gói và hạn dùng." : null);
    }

    private async Task<IActionResult> AfterBillingChangeAsync(int id, string? error, string action, string? detail, CancellationToken ct, string? success)
    {
        if (error != null) TempData["Error"] = error;
        else
        {
            var ten = await _db.Tenants.Where(t => t.Id == id).Select(t => t.Ten).FirstAsync(ct);
            _audit.Add(action, $"{ten} – {detail}", id);
            await _db.SaveChangesAsync(ct);
            TempData["Success"] = success;
        }
        return RedirectToAction(nameof(Goi), new { id });
    }
}
