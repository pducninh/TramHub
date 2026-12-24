using Microsoft.EntityFrameworkCore;
using TramHub.Core.CarWash;
using TramHub.Core.Loyalty;
using TramHub.Core.Pos;
using TramHub.Core.Shared;

namespace TramHub.Infrastructure.Data;

/// <summary>
/// Gom số liệu từng trạm cho báo cáo hợp nhất chuỗi (<see cref="ChainReport"/>). Đặt ở Data (nơi ghép) vì đọc nhiều module;
/// chạy trên <see cref="AppDbContext"/> theo chủ đầu tư nên bộ lọc tự áp.
/// </summary>
public static class ChainMetrics
{
    /// <summary>Số liệu từng trạm trong [from, to). Sự cố đang mở chỉ tính cho kỳ hiện tại.</summary>
    public static async Task<List<StationMetrics>> LoadAsync(AppDbContext db, IReadOnlyList<Station> trams, DateTime from, DateTime to, bool hienTai, CancellationToken ct)
    {
        var map = trams.ToDictionary(s => s.Id, s => new StationMetrics { StationId = s.Id, TenTram = s.TenTram, TinhThanh = s.TinhThanh, DangHoatDong = s.DangHoatDong });
        StationMetrics? Of(int id) => map.GetValueOrDefault(id);
        var lui = from - SessionDay.LuiLocBatDau;

        // Sạc điện: ngày của phiên = ngày kết thúc (SessionDay).
        var sessions = (await db.ChargingSessions.AsNoTracking()
                .Where(s => s.BatDau >= lui && s.BatDau < to)
                .Select(s => new { s.StationId, s.BatDau, s.Dung, s.KetThuc, s.Kwh, s.TongTien, s.TienPhatQuaGio })
                .ToListAsync(ct))
            .Where(s => SessionDay.Of(s.BatDau, s.Dung, s.KetThuc) is var d && d >= from && d < to);
        foreach (var s in sessions)
        {
            if (Of(s.StationId) is not { } m) continue;
            m.SoPhien++;
            m.Kwh += s.Kwh;
            m.DoanhThuSac += (s.TongTien ?? 0) + s.TienPhatQuaGio;
        }

        // Tích điểm: phiếu đã xác nhận gắn với phiên trong kỳ.
        var claims = (await (from c in db.PointClaims.AsNoTracking()
                             join s in db.ChargingSessions.AsNoTracking() on c.SessionId equals s.Id
                             where c.TrangThai == ClaimStatus.DaXacNhan && s.BatDau >= lui && s.BatDau < to
                             select new { c.StationId, c.CustomerId, c.DiemCong, s.BatDau, s.Dung, s.KetThuc })
                .ToListAsync(ct))
            .Where(c => SessionDay.Of(c.BatDau, c.Dung, c.KetThuc) is var d && d >= from && d < to)
            .ToList();
        foreach (var g in claims.GroupBy(c => c.StationId))
        {
            if (Of(g.Key) is not { } m) continue;
            m.PhienTichDiem = g.Count();
            m.KhachTichDiem = g.Select(c => c.CustomerId).Distinct().Count();
            m.DiemCong = g.Sum(c => c.DiemCong ?? 0);
        }

        // Dịch vụ: bán hàng + rửa xe, chỉ phần tiền (giống sổ thu chi).
        var pos = await db.PosOrders.AsNoTracking()
            .Where(o => o.TrangThai == PosOrderStatus.DaThanhToan && o.ThanhToanLuc >= from && o.ThanhToanLuc < to
                        && (o.ShopId == null || o.Shop!.LaCuaChuTram)) // quán của chủ khác: tiền của quán, không phải của chủ trạm
            .GroupBy(o => o.StationId).Select(g => new { g.Key, Tien = g.Sum(o => o.TienMat + o.ChuyenKhoan) })
            .ToListAsync(ct);
        foreach (var x in pos) if (Of(x.Key) is { } m) m.DoanhThuDichVu += x.Tien;
        var wash = await db.CarWashSessions.AsNoTracking()
            .Where(s => (s.TrangThai == CarWashSessionStatus.HoanThanh || s.TrangThai == CarWashSessionStatus.DangRua)
                        && s.HinhThucThanhToan != CarWashPaymentMethod.BatThu && s.TaoLuc >= from && s.TaoLuc < to)
            .GroupBy(s => s.StationId).Select(g => new { g.Key, Tien = g.Sum(s => s.SoTien) })
            .ToListAsync(ct);
        foreach (var x in wash) if (Of(x.Key) is { } m) m.DoanhThuDichVu += x.Tien;

        var qua = await db.Redemptions.AsNoTracking()
            .Where(r => r.TrangThai == RedemptionStatus.DaDung && r.StationIdDung != null && r.DungLuc >= from && r.DungLuc < to)
            .GroupBy(r => r.StationIdDung!.Value).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct);
        foreach (var x in qua) if (Of(x.Key) is { } m) m.QuaDaDung = x.N;

        var suCo = await db.Incidents.AsNoTracking()
            .Where(i => i.Loai == IncidentKind.SuCo && i.BaoLuc >= from && i.BaoLuc < to)
            .GroupBy(i => i.StationId).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct);
        foreach (var x in suCo) if (Of(x.Key) is { } m) m.SuCoMoi = x.N;
        if (hienTai)
        {
            var mo = await db.Incidents.AsNoTracking()
                .Where(i => i.Loai == IncidentKind.SuCo && i.TrangThai != IncidentStatus.DaXong)
                .GroupBy(i => i.StationId).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct);
            foreach (var x in mo) if (Of(x.Key) is { } m) m.SuCoDangMo = x.N;
        }

        // Đánh giá: cộng dồn tới hết kỳ (đánh giá không ẩn).
        var dg = await db.StationReviews.AsNoTracking()
            .Where(r => !r.An && r.TaoLuc < to)
            .GroupBy(r => r.StationId).Select(g => new { g.Key, N = g.Count(), Tong = g.Sum(r => r.SoSao) }).ToListAsync(ct);
        foreach (var x in dg)
            if (Of(x.Key) is { } m && x.N > 0)
            {
                m.SoDanhGia = x.N;
                m.SaoTrungBinh = Math.Round((decimal)x.Tong / x.N, 1);
            }

        // Trạm đã tắt và không có số liệu trong kỳ thì không đưa vào báo cáo.
        return map.Values.Where(m => m.DangHoatDong || m.SoPhien > 0 || m.DoanhThuDichVu > 0).ToList();
    }
}
