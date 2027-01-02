using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Loyalty;

/// <summary>
/// Truy vấn dữ liệu cho thống kê khách hàng / dịch vụ / doanh nghiệp (trang quản trị, AppDbContext đã lọc chủ đầu tư).
/// Lượt sạc của khách = phiếu ĐÃ XÁC NHẬN và đã khớp phiên Excel; ngày = ngày ghi nhận của phiên (<see cref="SessionDay"/>).
/// <paramref name="stationIds"/> = null → mọi trạm của chủ đầu tư; khác null → chỉ các trạm này (phạm vi nhân viên / bộ lọc trạm).
/// </summary>
public static class LoyaltyInsightQueries
{
    internal static IQueryable<PointClaim> Verified(AppDbContext db, IReadOnlyCollection<int>? stationIds)
    {
        var q = db.PointClaims.AsNoTracking().Where(c => c.TrangThai == ClaimStatus.DaXacNhan && c.SessionId != null);
        if (stationIds != null) q = q.Where(c => stationIds.Contains(c.StationId));
        return q;
    }

    /// <summary>Lượt sạc đã xác minh có ngày ghi nhận trong [from, to] (theo ngày).</summary>
    public static async Task<List<LoyaltyClaimRow>> ClaimRowsAsync(AppDbContext db, DateTime from, DateTime to,
        IReadOnlyCollection<int>? stationIds, CancellationToken ct = default)
    {
        var fromDate = from.Date;
        var toExclusive = to.Date.AddDays(1);
        var batDauTu = fromDate - SessionDay.LuiLocBatDau;
        var rows = await Verified(db, stationIds)
            .Where(c => c.Session!.BatDau >= batDauTu && c.Session.BatDau < toExclusive)
            .Where(c => (c.Session!.KetThuc ?? c.Session.Dung ?? c.Session.BatDau) >= fromDate
                        && (c.Session!.KetThuc ?? c.Session.Dung ?? c.Session.BatDau) < toExclusive)
            .Select(c => new
            {
                c.Id, c.CustomerId, c.Customer!.SoDienThoai, c.Customer.HoTen, c.BienSo, c.StationId,
                SessionId = c.Session!.Id, c.Session.BatDau, c.Session.Dung, c.Session.KetThuc, c.Session.Kwh,
                TongTien = (c.Session.TongTien ?? 0m) + c.Session.TienPhatQuaGio,
                DiemCong = c.DiemCong ?? 0,
            })
            .ToListAsync(ct);
        return rows.Select(r => new LoyaltyClaimRow(r.Id, r.CustomerId, r.SoDienThoai, r.HoTen, r.BienSo, r.StationId, r.SessionId,
                SessionDay.Of(r.BatDau, r.Dung, r.KetThuc), r.Kwh, r.TongTien, r.BatDau, r.Dung, r.KetThuc, r.DiemCong))
            .OrderBy(r => r.BatDau)
            .ToList();
    }

    /// <summary>Lịch sử sạc (mọi thời gian) của từng khách — để biết khách mới / quay lại / vắng lâu.</summary>
    public static async Task<List<CustomerHistory>> CustomerHistoryAsync(AppDbContext db, IReadOnlyCollection<int>? stationIds,
        CancellationToken ct = default)
    {
        var rows = await Verified(db, stationIds)
            .GroupBy(c => c.CustomerId)
            .Select(g => new
            {
                CustomerId = g.Key,
                LanDau = g.Min(c => c.Session!.KetThuc ?? c.Session.Dung ?? c.Session.BatDau),
                LanCuoi = g.Max(c => c.Session!.KetThuc ?? c.Session.Dung ?? c.Session.BatDau),
                SoPhien = g.Count(),
                Kwh = g.Sum(c => c.Session!.Kwh),
            })
            .ToListAsync(ct);
        return rows.Select(r => new CustomerHistory(r.CustomerId, r.LanDau.Date, r.LanCuoi.Date, r.SoPhien, r.Kwh)).ToList();
    }

    /// <summary>Điểm phát / đổi / hoàn trong kỳ và điểm tồn hiện tại của chủ đầu tư (từ sổ cái).</summary>
    public static async Task<PointFlow> PointFlowAsync(AppDbContext db, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var fromDate = from.Date;
        var toExclusive = to.Date.AddDays(1);
        var inRange = await db.PointLedgers.AsNoTracking()
            .Where(l => l.ThoiGian >= fromDate && l.ThoiGian < toExclusive)
            .GroupBy(l => l.Loai)
            .Select(g => new { Loai = g.Key, Diem = g.Sum(l => l.SoDiem) })
            .ToListAsync(ct);
        var balances = await db.PointLedgers.AsNoTracking()
            .GroupBy(l => l.CustomerId)
            .Select(g => g.Sum(l => l.SoDiem))
            .ToListAsync(ct);
        int Sum(LedgerType t) => inRange.Where(x => x.Loai == t).Sum(x => x.Diem);
        return new PointFlow(
            DiemPhatTrongKy: Sum(LedgerType.Cong),
            DiemDoiTrongKy: -Sum(LedgerType.Tru),
            DiemHoanTrongKy: Sum(LedgerType.Hoan),
            DiemTon: balances.Where(b => b > 0).Sum(),
            SoViCoDiem: balances.Count(b => b > 0));
    }

    /// <summary>Phiếu đang chờ đối soát / cần nhân viên xem lại.</summary>
    public static Task<int> PendingClaimsAsync(AppDbContext db, IReadOnlyCollection<int>? stationIds, CancellationToken ct = default)
    {
        var q = db.PointClaims.AsNoTracking().Where(c => c.TrangThai == ClaimStatus.ChoDoiSoat || c.TrangThai == ClaimStatus.CanXemLai);
        if (stationIds != null) q = q.Where(c => stationIds.Contains(c.StationId));
        return q.CountAsync(ct);
    }

    /// <summary>Lượt đổi quà trong kỳ (mã khuyến mãi), kèm loại quà.</summary>
    public static async Task<List<RedemptionStatRow>> RedemptionsAsync(AppDbContext db, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var fromDate = from.Date;
        var toExclusive = to.Date.AddDays(1);
        return await db.Redemptions.AsNoTracking()
            .Where(r => r.NgayDoi >= fromDate && r.NgayDoi < toExclusive)
            .Select(r => new RedemptionStatRow(r.Id, r.CustomerId,
                r.Reward != null ? r.Reward.LoaiQua : RewardCategory.Khac,
                r.TenQua, r.SoDiem, r.NgayDoi, r.TrangThai, r.DungLuc))
            .ToListAsync(ct);
    }

    /// <summary>Lần sạc cuối (ngày ghi nhận) của từng biển số trong danh sách.</summary>
    public static async Task<Dictionary<string, DateTime>> LastSeenByPlateAsync(AppDbContext db, IReadOnlyCollection<string> plates,
        IReadOnlyCollection<int>? stationIds, CancellationToken ct = default)
    {
        if (plates.Count == 0) return new();
        var rows = await Verified(db, stationIds)
            .Where(c => c.BienSo != null && plates.Contains(c.BienSo))
            .GroupBy(c => c.BienSo!)
            .Select(g => new { BienSo = g.Key, LanCuoi = g.Max(c => c.Session!.KetThuc ?? c.Session.Dung ?? c.Session.BatDau) })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.BienSo, r => r.LanCuoi.Date);
    }
}
