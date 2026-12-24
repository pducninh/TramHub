using TramHub.Core.Shared.Billing;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Platform.Controllers;

/// <summary>Super Admin: doanh thu định kỳ, chủ đầu tư theo trạng thái gói, sắp hết hạn, tỷ lệ chuyển đổi dùng thử.</summary>
[Area("Platform"), Authorize(Policy = Policies.SuperAdmin)]
public class TongQuanController : Controller
{
    private readonly AppDbContext _db;

    public TongQuanController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var now = DateTime.Now;
        var tenants = await _db.Tenants.AsNoTracking().Include(t => t.Plan).Where(t => t.DangHoatDong).ToListAsync(ct);
        var access = tenants.ToDictionary(t => t.Id, t => SubscriptionRules.Evaluate(t, now));

        // Doanh thu định kỳ tháng (MRR): hóa đơn đã trả gần nhất của chủ đầu tư đang trả phí, chia đều theo số tháng (chưa thuế).
        var paying = tenants.Where(t => access[t.Id].TrangThai is TenantLifecycle.HoatDong or TenantLifecycle.AnHan).Select(t => t.Id).ToList();
        var lastPaid = await _db.Invoices.AsNoTracking()
            .Where(i => i.TrangThai == InvoiceStatus.DaThanhToan && paying.Contains(i.TenantId))
            .GroupBy(i => i.TenantId)
            .Select(g => g.OrderByDescending(i => i.NgayThanhToan).Select(i => new { i.TongTien, i.TienThue, i.SoThang }).First())
            .ToListAsync(ct);
        var mrr = lastPaid.Sum(i => (i.TongTien - i.TienThue) / Math.Max(1, i.SoThang));

        var monthStart = new DateTime(now.Year, now.Month, 1);
        var from6 = monthStart.AddMonths(-5);
        var payments = await _db.Payments.AsNoTracking().Where(p => p.ThoiGian >= from6).Select(p => new { p.ThoiGian, p.SoTien }).ToListAsync(ct);
        var byMonth = Enumerable.Range(0, 6).Select(k => from6.AddMonths(k))
            .Select(m => ($"{m:MM/yyyy}", payments.Where(p => p.ThoiGian >= m && p.ThoiGian < m.AddMonths(1)).Sum(p => p.SoTien)))
            .ToList();

        var trialTenants = await _db.SubscriptionHistories.AsNoTracking().Where(h => h.Loai == SubscriptionChange.DungThu)
            .Select(h => h.TenantId).Distinct().ToListAsync(ct);
        var converted = await _db.Invoices.AsNoTracking().Where(i => i.TrangThai == InvoiceStatus.DaThanhToan && trialTenants.Contains(i.TenantId))
            .Select(i => i.TenantId).Distinct().CountAsync(ct);

        var pending = await _db.Invoices.AsNoTracking().Where(i => i.TrangThai == InvoiceStatus.ChoThanhToan || i.TrangThai == InvoiceStatus.MotPhan)
            .Select(i => new { i.TenantId, i.TongTien, i.DaTra }).ToListAsync(ct);
        var pendingTenants = pending.Select(p => p.TenantId).ToHashSet();

        var expiring = tenants
            .Where(t => access[t.Id].CanNhac)
            .OrderBy(t => t.HetHan)
            .Select(t => new ExpiringTenant(t.Id, t.Ten, t.SoDienThoai, t.Plan?.Ten ?? "", access[t.Id], pendingTenants.Contains(t.Id)))
            .Take(50).ToList();

        return View(new PlatformDashboardViewModel
        {
            Mrr = mrr,
            DoanhThuThangNay = byMonth[^1].Item2,
            DoanhThuThangTruoc = byMonth[^2].Item2,
            TramTraPhi = tenants.Where(t => paying.Contains(t.Id)).Sum(t => t.SoTramDangKy),
            TheoTrangThai = access.Values.GroupBy(a => a.TrangThai).ToDictionary(g => g.Key, g => g.Count()),
            TongChuDauTu = tenants.Count,
            DaDungThu = trialTenants.Count,
            DungThuDaChuyenDoi = converted,
            HoaDonCho = pending.Count,
            TienCho = pending.Sum(p => Math.Max(0, p.TongTien - p.DaTra)),
            SapHetHan = expiring,
            DoanhThu6Thang = byMonth,
        });
    }
}
