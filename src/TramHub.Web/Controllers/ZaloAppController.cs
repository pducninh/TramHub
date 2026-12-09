using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared.Wallet;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Controllers;

/// <summary>
/// Các đường dẫn đích (Deep-Link) gắn trực tiếp vào Menu của Zalo OA từng chủ đầu tư:
/// - /s/{tenantSlug}         : Tích điểm sạc
/// - /s/{tenantSlug}/rewards : Đổi quà / Gọi món
/// - /s/{tenantSlug}/carwash : Rửa xe tự động
/// </summary>
[AllowAnonymous]
public class ZaloAppController : Controller
{
    private readonly SystemDbFactory _dbf;

    public ZaloAppController(SystemDbFactory dbf) => _dbf = dbf;

    [HttpGet("/s/{tenantSlug}")]
    public async Task<IActionResult> TichDiem(string tenantSlug, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var tenant = await FindTenantAsync(db, tenantSlug, ct);
        if (tenant == null) return NotFoundTenant(tenantSlug);

        var customerId = await TryGetCustomerIdAsync();
        var shell = ZaloAppShell.From(tenant, "tich-diem", customerId != null);
        ViewData["ZaloShell"] = shell;

        var stations = await db.Stations.AsNoTracking()
            .Where(s => s.TenantId == tenant.Id && s.DangHoatDong)
            .OrderBy(s => s.TenTram)
            .ToListAsync(ct);

        string? phone = TempData["ZaloAppPhone"] as string;
        if (string.IsNullOrEmpty(phone) && customerId != null)
            phone = await db.Customers.Where(c => c.Id == customerId).Select(c => c.SoDienThoai).FirstOrDefaultAsync(ct);

        var vm = new ZaloAppTichDiemViewModel
        {
            Shell = shell,
            TramHoatDong = stations,
            MaTram = stations.Count == 1 ? stations[0].MaTram : null,
            TenTram = stations.Count == 1 ? stations[0].TenTram : null,
            SoDienThoai = phone,
            Loi = TempData["ZaloAppError"] as string,
        };
        return View(vm);
    }

    [HttpGet("/s/{tenantSlug}/rewards")]
    public async Task<IActionResult> Rewards(string tenantSlug, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var tenant = await FindTenantAsync(db, tenantSlug, ct);
        if (tenant == null) return NotFoundTenant(tenantSlug);

        var customerId = await TryGetCustomerIdAsync();
        var shell = ZaloAppShell.From(tenant, "rewards", customerId != null);
        ViewData["ZaloShell"] = shell;

        var vm = new ZaloAppRewardsViewModel
        {
            Shell = shell,
            DaDangNhap = customerId != null,
            Qua = TenantModules.IsEnabled(tenant, SourceModule.Loyalty)
                ? await LoyaltyCatalog.OpenRewards(db, tenant.Id).ToListAsync(ct)
                : new(),
        };

        if (customerId is int cid)
        {
            vm.SoDu = await WalletLedger.AvailableAsync(db, cid, tenant.Id);
            vm.SoDienThoai = await db.Customers.Where(c => c.Id == cid).Select(c => c.SoDienThoai).FirstOrDefaultAsync(ct);
        }

        return View(vm);
    }

    [HttpGet("/s/{tenantSlug}/carwash")]
    public async Task<IActionResult> CarWash(string tenantSlug, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var tenant = await FindTenantAsync(db, tenantSlug, ct);
        if (tenant == null) return NotFoundTenant(tenantSlug);

        var customerId = await TryGetCustomerIdAsync();
        var shell = ZaloAppShell.From(tenant, "carwash", customerId != null);
        ViewData["ZaloShell"] = shell;

        var vm = new ZaloAppCarWashViewModel
        {
            Shell = shell,
            DaDangNhap = customerId != null,
        };

        if (TenantModules.IsEnabled(tenant, SourceModule.CarWash))
        {
            vm.TramHoatDong = await db.Stations.AsNoTracking()
                .Where(s => s.TenantId == tenant.Id && s.DangHoatDong)
                .OrderBy(s => s.TenTram)
                .ToListAsync(ct);
            if (customerId is int cid)
                vm.SoDu = await WalletLedger.AvailableAsync(db, cid, tenant.Id);
        }

        return View(vm);
    }

    private static async Task<Tenant?> FindTenantAsync(AppDbContext db, string tenantSlug, CancellationToken ct)
    {
        var slug = TextNormalizer.Slug(tenantSlug);
        if (string.IsNullOrEmpty(slug)) return null;
        return await db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Slug == slug && t.DangHoatDong, ct);
    }

    private async Task<int?> TryGetCustomerIdAsync()
    {
        var auth = await HttpContext.AuthenticateAsync(CustomerAuth.Scheme);
        return auth.Succeeded && auth.Principal != null ? CustomerAuth.CustomerId(auth.Principal) : null;
    }

    private IActionResult NotFoundTenant(string tenantSlug)
    {
        Response.StatusCode = StatusCodes.Status404NotFound;
        return View("KhongTimThay", tenantSlug);
    }
}
