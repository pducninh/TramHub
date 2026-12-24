using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using TramHub.Core.Loyalty;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Loyalty;

/// <summary>
/// Thống kê độ đông công khai của một trạm (trang /tram/{mã}) từ phiên sạc Excel 30 ngày gần nhất có dữ liệu.
/// Chỉ trả số liệu tổng hợp (không mã phiên, không khách). Giữ trong bộ nhớ 30 phút.
/// </summary>
public sealed class StationBusyQueries
{
    private readonly SystemDbFactory _dbf;
    private readonly IMemoryCache _cache;

    public StationBusyQueries(SystemDbFactory dbf, IMemoryCache cache)
    {
        _dbf = dbf;
        _cache = cache;
    }

    public async Task<IReadOnlyList<StationBusyResult>> LoadAsync(int stationId, CancellationToken ct)
    {
        var key = $"station-busy:{stationId}";
        if (_cache.TryGetValue(key, out IReadOnlyList<StationBusyResult>? hit) && hit != null) return hit;

        await using var db = _dbf.Create();
        var st = await db.Stations.AsNoTracking().Where(s => s.Id == stationId)
            .Select(s => new { s.SoCongSac, s.TongCongSuatKw, s.CongSuatToiDaKw }).FirstOrDefaultAsync(ct);
        var moiNhat = await db.ChargingSessions.AsNoTracking()
            .Where(s => s.StationId == stationId)
            .MaxAsync(s => (DateTime?)s.BatDau, ct);
        IReadOnlyList<StationBusyResult> result = [];
        if (st != null && moiNhat is DateTime m)
        {
            var phien = await RowsAsync(db.ChargingSessions.AsNoTracking()
                .Where(s => s.StationId == stationId && s.BatDau >= m.Date.AddDays(-31)), ct);
            var (kw, uocTinh) = StationCapacity.Of(st.TongCongSuatKw, st.SoCongSac, st.CongSuatToiDaKw);
            result = StationBusyStats.ComputeAll(phien, st.SoCongSac, kw, uocTinh);
        }
        _cache.Set(key, result, TimeSpan.FromMinutes(30));
        return result;
    }

    /// <summary>
    /// Trang quản lý Thống kê sạc: độ đông trong kỳ [từ, đến] của các trạm được xem (db theo chủ đầu tư,
    /// ids = phạm vi StationScope hoặc trạm đã chọn; null = mọi trạm). Số cổng / công suất = tổng các trạm;
    /// thiếu ở một trạm thì không tính chỉ số đó (tránh tỷ lệ sai).
    /// </summary>
    public static async Task<StationBusyResult?> ForPeriodAsync(AppDbContext db, DateTime tu, DateTime den,
        IReadOnlyCollection<int>? ids, CancellationToken ct)
    {
        var from = tu.Date;
        var to = den.Date.AddDays(1);
        var q = db.ChargingSessions.AsNoTracking()
            .Where(s => s.BatDau >= from.AddHours(-24) && s.BatDau < to);
        if (ids != null) q = q.Where(s => ids.Contains(s.StationId));
        var phien = await RowsAsync(q, ct);

        var sq = db.Stations.AsNoTracking().Where(s => ids != null || s.DangHoatDong);
        if (ids != null) sq = sq.Where(s => ids.Contains(s.Id));
        var sts = await sq.Select(s => new { s.SoCongSac, s.TongCongSuatKw, s.CongSuatToiDaKw }).ToListAsync(ct);
        int? soCong = sts.Count > 0 && sts.All(c => c.SoCongSac > 0) ? sts.Sum(c => c.SoCongSac) : null;
        var caps = sts.Select(s => StationCapacity.Of(s.TongCongSuatKw, s.SoCongSac, s.CongSuatToiDaKw)).ToList();
        double? kw = caps.Count > 0 && caps.All(c => c.Kw > 0) ? caps.Sum(c => c.Kw!.Value) : null;

        var soNgay = Math.Max(1, (int)(den.Date - from).TotalDays + 1);
        var r = StationBusyStats.Compute(phien, den.Date, soNgay, soCong, kw, caps.Any(c => c.UocTinh));
        return r.SoPhien > 0 ? r : null;
    }

    private static async Task<List<BusyInterval>> RowsAsync(IQueryable<ChargingSession> q, CancellationToken ct) =>
        (await q.Select(s => new { s.BatDau, Het = s.KetThuc ?? s.Dung, s.Kwh }).ToListAsync(ct))
            .Where(r => r.Het is DateTime h && h > r.BatDau)
            .Select(r => new BusyInterval(r.BatDau, r.Het!.Value, r.Kwh))
            .ToList();
}
