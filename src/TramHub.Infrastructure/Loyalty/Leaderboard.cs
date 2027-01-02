using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Loyalty;

/// <summary>Bảng xếp hạng tháng của một chủ đầu tư. Chạy được trên cả CSDL hệ thống (khách, Zalo) lẫn CSDL theo chủ đầu tư.</summary>
public static class Leaderboard
{
    public static async Task<List<LeaderEntry>> LoadAsync(AppDbContext db, int tenantId, LeaderboardMode mode, DateTime thang, CancellationToken ct = default)
    {
        if (mode == LeaderboardMode.Tat) return [];
        var tu = LeaderboardRules.Thang(thang);
        var den = tu.AddMonths(1);
        var batDauTu = tu - SessionDay.LuiLocBatDau;
        var claims = LoyaltyInsightQueries.Verified(db, null)
            .Where(c => c.TenantId == tenantId && c.Session!.BatDau >= batDauTu && c.Session.BatDau < den)
            .Where(c => (c.Session!.KetThuc ?? c.Session.Dung ?? c.Session.BatDau) >= tu
                        && (c.Session!.KetThuc ?? c.Session.Dung ?? c.Session.BatDau) < den);
        var tong = await claims.GroupBy(c => c.CustomerId)
            .Select(g => new
            {
                CustomerId = g.Key, SoPhien = g.Count(), Kwh = g.Sum(c => c.Session!.Kwh),
                LanCuoi = g.Max(c => c.Session!.KetThuc ?? c.Session.Dung ?? c.Session.BatDau),
            }).ToListAsync(ct);

        var khach = db.Customers.AsNoTracking()
            .Where(c => c.DangHoatDong && !c.AnXepHang && claims.Any(x => x.CustomerId == c.Id));
        if (mode == LeaderboardMode.KhongDoiXe)
            khach = khach.Where(c => !db.FleetDrivers.Any(d => d.TenantId == tenantId && d.SoDienThoai == c.SoDienThoai && d.FleetCompany!.DangHoatDong));
        var info = await khach.Select(c => new { c.Id, c.SoDienThoai, c.HoTen, DaKichHoat = c.KichHoatLuc != null && c.MatKhauHash != null })
            .ToDictionaryAsync(c => c.Id, ct);

        return LeaderboardRules.Rank(tong.Where(t => info.ContainsKey(t.CustomerId)).Select(t =>
        {
            var k = info[t.CustomerId];
            return new LeaderRow(k.Id, k.SoDienThoai, k.HoTen, k.DaKichHoat, t.SoPhien, t.Kwh, t.LanCuoi);
        }));
    }

    /// <summary>Chủ đầu tư đang mở bảng xếp hạng cho khách (còn trạm nhận tích điểm).</summary>
    public static async Task<List<Tenant>> OpenTenantsAsync(AppDbContext db, IReadOnlyCollection<int> tenantIds, CancellationToken ct = default)
    {
        var active = ClaimService.ActiveStations(db);
        return await db.Tenants.AsNoTracking()
            .Where(t => tenantIds.Contains(t.Id) && t.BangXepHang != LeaderboardMode.Tat && active.Any(s => s.TenantId == t.Id))
            .OrderBy(t => t.Ten).ToListAsync(ct);
    }

    /// <summary>Phiếu của tháng chưa xử lý xong — chủ trạm nên duyệt hết trước khi trao giải.</summary>
    public static Task<int> PendingAsync(AppDbContext db, DateTime thang, CancellationToken ct = default)
    {
        var tu = LeaderboardRules.Thang(thang);
        var den = tu.AddMonths(1);
        return db.PointClaims.CountAsync(c => (c.TrangThai == ClaimStatus.ChoDoiSoat || c.TrangThai == ClaimStatus.CanXemLai)
            && c.BatDauTheoMa >= tu && c.BatDauTheoMa < den, ct);
    }

    public static async Task SetHiddenAsync(AppDbContext db, int customerId, bool an, CancellationToken ct = default)
    {
        var c = await db.Customers.FirstAsync(x => x.Id == customerId, ct);
        c.AnXepHang = an;
        await db.SaveChangesAsync(ct);
    }
}
