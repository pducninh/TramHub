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

    public async Task<IReadOnlyList<StationBusyResult>> LoadAsync(int stationId, int? soCong, CancellationToken ct)
    {
        var key = $"station-busy:{stationId}:{soCong}";
        if (_cache.TryGetValue(key, out IReadOnlyList<StationBusyResult>? hit) && hit != null) return hit;

        await using var db = _dbf.Create();
        var moiNhat = await db.ChargingSessions.AsNoTracking()
            .Where(s => s.StationId == stationId)
            .MaxAsync(s => (DateTime?)s.BatDau, ct);
        IReadOnlyList<StationBusyResult> result = [];
        if (moiNhat is DateTime m)
        {
            var tu = m.Date.AddDays(-31);
            var rows = await db.ChargingSessions.AsNoTracking()
                .Where(s => s.StationId == stationId && s.BatDau >= tu)
                .Select(s => new { s.BatDau, Het = s.KetThuc ?? s.Dung })
                .ToListAsync(ct);
            var phien = rows.Where(r => r.Het is DateTime h && h > r.BatDau)
                .Select(r => new BusyInterval(r.BatDau, r.Het!.Value))
                .ToList();
            result = StationBusyStats.ComputeAll(phien, soCong);
        }
        _cache.Set(key, result, TimeSpan.FromMinutes(30));
        return result;
    }

    /// <summary>
    /// Trang quản lý Thống kê sạc: độ đông trong kỳ [từ, đến] của các trạm được xem (db theo chủ đầu tư,
    /// ids = phạm vi StationScope hoặc trạm đã chọn; null = mọi trạm). Số cổng = tổng số cổng đã khai.
    /// </summary>
    public static async Task<StationBusyResult?> ForPeriodAsync(AppDbContext db, DateTime tu, DateTime den,
        IReadOnlyCollection<int>? ids, CancellationToken ct)
    {
        var from = tu.Date;
        var to = den.Date.AddDays(1);
        var q = db.ChargingSessions.AsNoTracking()
            .Where(s => s.BatDau >= from.AddHours(-24) && s.BatDau < to);
        if (ids != null) q = q.Where(s => ids.Contains(s.StationId));
        var rows = await q.Select(s => new { s.BatDau, Het = s.KetThuc ?? s.Dung }).ToListAsync(ct);
        var phien = rows.Where(r => r.Het is DateTime h && h > r.BatDau)
            .Select(r => new BusyInterval(r.BatDau, r.Het!.Value)).ToList();

        var sq = db.Stations.AsNoTracking().Where(s => ids != null || s.DangHoatDong);
        if (ids != null) sq = sq.Where(s => ids.Contains(s.Id));
        var congs = await sq.Select(s => s.SoCongSac).ToListAsync(ct);
        int? soCong = congs.Count > 0 && congs.All(c => c > 0) ? congs.Sum() : null;

        var soNgay = Math.Max(1, (int)(den.Date - from).TotalDays + 1);
        var r = StationBusyStats.Compute(phien, den.Date, soNgay, soCong);
        return r.SoPhien > 0 ? r : null;
    }
}
