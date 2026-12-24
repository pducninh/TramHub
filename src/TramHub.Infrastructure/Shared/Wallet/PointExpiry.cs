using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Shared.Wallet;

/// <summary>
/// Trừ điểm hết hạn (bút toán <see cref="LedgerType.HetHan"/>) cho chủ đầu tư đã bật <see cref="Tenant.HanDiemThang"/>.
/// Chạy hằng ngày; mã tham chiếu theo khách + ngày nên chạy lặp trong ngày không trừ hai lần.
/// </summary>
public static class PointExpiry
{
    /// <param name="db">DbContext hệ thống.</param>
    /// <returns>Số ví bị trừ điểm.</returns>
    public static async Task<int> RunAsync(AppDbContext db, DateTime now, CancellationToken ct = default)
    {
        var tenants = await db.Tenants.AsNoTracking()
            .Where(t => t.DangHoatDong && t.HanDiemThang != null && t.HanDiemThang > 0)
            .Select(t => new { t.Id, Thang = t.HanDiemThang!.Value }).ToListAsync(ct);
        var n = 0;
        foreach (var t in tenants)
        {
            var cutoff = now.AddMonths(-t.Thang);
            // Chỉ những ví còn điểm cộng trước mốc hạn mới có thể có điểm hết hạn.
            var customers = await db.PointLedgers.Where(l => l.TenantId == t.Id && l.SoDiem > 0 && l.ThoiGian < cutoff)
                .Select(l => l.CustomerId).Distinct().ToListAsync(ct);
            foreach (var cid in customers)
            {
                var entries = await db.PointLedgers.Where(l => l.TenantId == t.Id && l.CustomerId == cid)
                    .Select(l => new { l.ThoiGian, l.SoDiem }).ToListAsync(ct);
                var het = PointExpiryRules.Expired(entries.Select(e => (e.ThoiGian, e.SoDiem)), cutoff);
                if (het <= 0) continue;
                var reference = PointExpiryRules.Reference(cid, now.Date);
                if (await db.PointLedgers.AnyAsync(l => l.SourceModule == SourceModule.Loyalty && l.ReferenceId == reference && l.Loai == LedgerType.HetHan, ct))
                    continue;
                WalletLedger.Add(db, t.Id, cid, LedgerType.HetHan, -het, SourceModule.Loyalty, reference,
                    $"Điểm tích trước {cutoff:dd/MM/yyyy} hết hạn (quá {t.Thang} tháng).", "Hệ thống", now);
                n++;
            }
            await db.SaveChangesAsync(ct);
        }
        return n;
    }

    /// <summary>Điểm của ví sẽ hết hạn trong 30 ngày tới (0 nếu chủ đầu tư không bật hết hạn).</summary>
    public static async Task<int> ExpiringSoonAsync(AppDbContext db, int customerId, int tenantId, int? hanThang, DateTime now, CancellationToken ct = default)
    {
        if (hanThang is not int thang || thang <= 0) return 0;
        var entries = await db.PointLedgers.Where(l => l.TenantId == tenantId && l.CustomerId == customerId)
            .Select(l => new { l.ThoiGian, l.SoDiem }).ToListAsync(ct);
        return PointExpiryRules.ExpiringSoon(entries.Select(e => (e.ThoiGian, e.SoDiem)), now, thang);
    }

    /// <summary>Điểm tích được (bút toán cộng) trong 12 tháng gần nhất — để xếp hạng thành viên.</summary>
    public static Task<int> Earned12MonthsAsync(AppDbContext db, int customerId, int tenantId, DateTime now, CancellationToken ct = default)
    {
        var from = now.AddMonths(-12);
        return db.PointLedgers.Where(l => l.TenantId == tenantId && l.CustomerId == customerId && l.Loai == LedgerType.Cong && l.ThoiGian >= from)
            .SumAsync(l => l.SoDiem, ct);
    }
}
