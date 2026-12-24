using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Core.Loyalty;
using TramHub.Core.Channels.Zalo;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Channels.Zalo;

public static class ZaloReports
{
    /// <summary>Số liệu trong ngày của một chủ đầu tư (db cấp hệ thống — lọc thẳng theo TenantId).</summary>
    public static async Task<DailyReport> BuildAsync(AppDbContext db, int tenantId, DateTime day, CancellationToken ct = default)
    {
        var startOfDay = day.Date;
        var endOfDay = startOfDay.AddDays(1);
        var claims = db.PointClaims.Where(c => c.TenantId == tenantId);
        var latest = await db.ChargingSessions.Where(s => s.TenantId == tenantId)
            .MaxAsync(s => (DateTime?)(s.KetThuc ?? s.Dung ?? s.BatDau), ct);
        int phienMoi = 0;
        decimal kwhMoi = 0;
        if (latest != null)
        {
            var d0 = latest.Value.Date;
            var d1 = d0.AddDays(1);
            var q = db.ChargingSessions.Where(s => s.TenantId == tenantId
                && s.BatDau >= d0.AddDays(-SessionDay.LuiLocBatDau.Days)
                && (s.KetThuc ?? s.Dung ?? s.BatDau) >= d0
                && (s.KetThuc ?? s.Dung ?? s.BatDau) < d1);
            phienMoi = await q.CountAsync(ct);
            kwhMoi = await q.SumAsync(s => s.Kwh, ct);
        }

        var sessions = db.ChargingSessions.AsNoTracking().Where(s => s.TenantId == tenantId);
        var sessionsToday = sessions.Where(s =>
            s.BatDau >= startOfDay.AddDays(-SessionDay.LuiLocBatDau.Days)
            && (s.KetThuc ?? s.Dung ?? s.BatDau) >= startOfDay
            && (s.KetThuc ?? s.Dung ?? s.BatDau) < endOfDay);

        var sessionRowsToday = await sessionsToday
            .Select(s => new { s.StationId, s.Kwh, TongTien = s.TongTien ?? 0m })
            .ToListAsync(ct);
        var stationNames = sessionRowsToday.Count == 0
            ? new Dictionary<int, string>()
            : await db.Stations.AsNoTracking()
                .Where(st => st.TenantId == tenantId)
                .ToDictionaryAsync(st => st.Id, st => st.TenTram, ct);
        var theoTram = sessionRowsToday
            .GroupBy(s => s.StationId)
            .Select(g => new StationDailyStat(
                stationNames.GetValueOrDefault(g.Key, $"Trạm #{g.Key}"),
                g.Count(),
                g.Sum(x => x.Kwh),
                g.Sum(x => x.TongTien)))
            .OrderByDescending(x => x.Kwh)
            .ThenByDescending(x => x.SoPhien)
            .ToList();

        var confirmedClaims = db.PointClaims.AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.TrangThai == ClaimStatus.DaXacNhan && c.SessionId != null);
        // Khách = người có phiếu được cộng điểm TRONG NGÀY (khớp dòng "Phiếu được cộng điểm").
        // Không dựa vào phiên kết thúc hôm nay: Excel thường nhập trễ 1 ngày nên sẽ luôn ra 0.
        var customerIds = await confirmedClaims
            .Where(c => c.NgayXuLy >= startOfDay && c.NgayXuLy < endOfDay)
            .Select(c => c.CustomerId)
            .Distinct()
            .ToListAsync(ct);

        // Khách cũ = đã có phiếu được cộng điểm trước hôm nay ở chủ đầu tư này.
        var returningCustomers = customerIds.Count == 0 ? 0 : await confirmedClaims
            .Where(c => customerIds.Contains(c.CustomerId) && c.NgayXuLy < startOfDay)
            .Select(c => c.CustomerId)
            .Distinct()
            .CountAsync(ct);

        var pointsByModule = await db.PointLedgers.AsNoTracking()
            .Where(l => l.TenantId == tenantId && l.Loai == LedgerType.Tru
                && l.ThoiGian >= startOfDay && l.ThoiGian < endOfDay
                && (l.SourceModule == SourceModule.PartnerRedeem
                    || l.SourceModule == SourceModule.Pos
                    || l.SourceModule == SourceModule.CarWash))
            .GroupBy(l => l.SourceModule)
            .Select(g => new { Module = g.Key, Points = -g.Sum(l => l.SoDiem) })
            .ToListAsync(ct);
        int PointsFor(SourceModule module) => pointsByModule.FirstOrDefault(x => x.Module == module)?.Points ?? 0;

        return new DailyReport
        {
            TenChuDauTu = await db.Tenants.Where(t => t.Id == tenantId).Select(t => t.Ten).FirstOrDefaultAsync(ct) ?? "",
            Ngay = startOfDay,
            PhieuGui = await claims.CountAsync(c => c.NgayGui >= startOfDay && c.NgayGui < endOfDay, ct),
            PhieuCongDiem = await claims.CountAsync(c => c.TrangThai == ClaimStatus.DaXacNhan && c.NgayXuLy >= startOfDay && c.NgayXuLy < endOfDay, ct),
            DiemDaCong = await db.PointLedgers.Where(l => l.TenantId == tenantId && l.Loai == LedgerType.Cong && l.ThoiGian >= startOfDay && l.ThoiGian < endOfDay)
                .SumAsync(l => (int?)l.SoDiem, ct) ?? 0,
            ChoDoiSoat = await claims.CountAsync(c => c.TrangThai == ClaimStatus.ChoDoiSoat, ct),
            CanXemLai = await claims.CountAsync(c => c.TrangThai == ClaimStatus.CanXemLai || c.TrangThai == ClaimStatus.KhongTimThay, ct),
            MaDaDung = await db.Redemptions.CountAsync(r => r.TenantId == tenantId && r.TrangThai == RedemptionStatus.DaDung && r.DungLuc >= startOfDay && r.DungLuc < endOfDay, ct),
            KhachLanDauTichDiem = customerIds.Count - returningCustomers,
            KhachCuQuayLai = returningCustomers,
            DiemDoiQua = PointsFor(SourceModule.PartnerRedeem),
            DiemDungPos = PointsFor(SourceModule.Pos),
            DiemDungRuaXe = PointsFor(SourceModule.CarWash),
            PhienSacTrongNgay = sessionRowsToday.Count,
            KwhTrongNgay = sessionRowsToday.Sum(x => x.Kwh),
            DoanhThuSacTrongNgay = sessionRowsToday.Sum(x => x.TongTien),
            TheoTram = theoTram,
            NgayDuLieuMoiNhat = latest?.Date,
            PhienNgayMoiNhat = phienMoi,
            KwhNgayMoiNhat = kwhMoi,
        };
    }

    /// <summary>Chủ đầu tư đang hoạt động gắn với Zalo; OA riêng chỉ được xem số liệu của chính chủ đó.</summary>
    public static async Task<int?> OwnerTenantIdAsync(AppDbContext db, string? userId, int? oaTenantId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;
        var tenantId = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId && u.DangHoatDong)
            .Select(u => u.TenantId)
            .FirstOrDefaultAsync(ct);
        if (tenantId is not int tid || (oaTenantId != null && oaTenantId != tid)) return null;

        var roleId = await db.Roles.Where(r => r.Name == Roles.ChuDauTu).Select(r => r.Id).FirstOrDefaultAsync(ct);
        if (roleId == null) return null;
        return await db.UserRoles.AnyAsync(r => r.UserId == userId && r.RoleId == roleId, ct) ? tid : null;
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
