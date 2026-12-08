using EVStation.Core.Shared;
using EVStation.Core.Shared.Wallet;
using EVStation.Core.Loyalty;
using EVStation.Core.Channels.Zalo;
using EVStation.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Infrastructure.Channels.Zalo;

public static class ZaloReports
{
    /// <summary>Số liệu trong ngày của một chủ đầu tư (db cấp hệ thống — lọc thẳng theo TenantId).</summary>
    public static async Task<DailyReport> BuildAsync(AppDbContext db, int tenantId, DateTime day, CancellationToken ct = default)
    {
        var from = day.Date;
        var to = from.AddDays(1);
        var claims = db.PointClaims.Where(c => c.TenantId == tenantId);
        var latest = await db.ChargingSessions.Where(s => s.TenantId == tenantId).MaxAsync(s => (DateTime?)s.BatDau, ct);
        int phienMoi = 0;
        decimal kwhMoi = 0;
        if (latest != null)
        {
            var d0 = latest.Value.Date;
            var d1 = d0.AddDays(1);
            var q = db.ChargingSessions.Where(s => s.TenantId == tenantId && s.BatDau >= d0 && s.BatDau < d1);
            phienMoi = await q.CountAsync(ct);
            kwhMoi = await q.SumAsync(s => s.Kwh, ct);
        }
        return new DailyReport
        {
            TenChuDauTu = await db.Tenants.Where(t => t.Id == tenantId).Select(t => t.Ten).FirstOrDefaultAsync(ct) ?? "",
            Ngay = from,
            PhieuGui = await claims.CountAsync(c => c.NgayGui >= from && c.NgayGui < to, ct),
            PhieuCongDiem = await claims.CountAsync(c => c.TrangThai == ClaimStatus.DaXacNhan && c.NgayXuLy >= from && c.NgayXuLy < to, ct),
            DiemDaCong = await db.PointLedgers.Where(l => l.TenantId == tenantId && l.Loai == LedgerType.Cong && l.ThoiGian >= from && l.ThoiGian < to)
                .SumAsync(l => (int?)l.SoDiem, ct) ?? 0,
            ChoDoiSoat = await claims.CountAsync(c => c.TrangThai == ClaimStatus.ChoDoiSoat, ct),
            CanXemLai = await claims.CountAsync(c => c.TrangThai == ClaimStatus.CanXemLai || c.TrangThai == ClaimStatus.KhongTimThay, ct),
            MaDaDung = await db.Redemptions.CountAsync(r => r.TenantId == tenantId && r.TrangThai == RedemptionStatus.DaDung && r.DungLuc >= from && r.DungLuc < to, ct),
            NgayDuLieuMoiNhat = latest?.Date,
            PhienNgayMoiNhat = phienMoi,
            KwhNgayMoiNhat = kwhMoi,
        };
    }

    /// <summary>Id tài khoản chủ đầu tư (đang hoạt động) của một chủ đầu tư.</summary>
    public static async Task<List<string>> OwnerUserIdsAsync(AppDbContext db, int tenantId, CancellationToken ct = default)
    {
        var roleId = await db.Roles.Where(r => r.Name == Roles.ChuDauTu).Select(r => r.Id).FirstOrDefaultAsync(ct);
        if (roleId == null) return new();
        return await (from u in db.Users
                      join ur in db.UserRoles on u.Id equals ur.UserId
                      where ur.RoleId == roleId && u.TenantId == tenantId && u.DangHoatDong
                      select u.Id).ToListAsync(ct);
    }
}
