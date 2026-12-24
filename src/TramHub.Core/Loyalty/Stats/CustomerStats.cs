namespace TramHub.Core.Loyalty;

public sealed record CustomerDayStat(DateTime Ngay, int TongPhien, int PhienTichDiem)
{
    public double TyLePhanTram => TongPhien == 0 ? 0 : Math.Round(100d * PhienTichDiem / TongPhien, 1);
}

public sealed record TopCustomerStat(int CustomerId, string SoDienThoai, string? HoTen, string? BienSo, int SoPhien, decimal Kwh, decimal TongTien, DateTime LanCuoi);

public sealed record LapsedCustomerStat(int CustomerId, string SoDienThoai, string? HoTen, int SoPhienTong, decimal KwhTong, DateTime LanCuoi, int SoNgayVang);

public sealed record InsightNote(string MucDo, string NoiDung);

public sealed class CustomerStatsReport
{
    public int TongPhien { get; init; }
    public int PhienTichDiem { get; init; }
    public double TyLeTichDiemPhanTram => TongPhien == 0 ? 0 : Math.Round(100d * PhienTichDiem / TongPhien, 1);
    public int PhieuDangCho { get; init; }

    public int SoKhach { get; init; }
    public int KhachMoi { get; init; }
    public int KhachCu => SoKhach - KhachMoi;
    public int KhachQuayLai { get; init; }
    public double TyLeQuayLaiPhanTram => SoKhach == 0 ? 0 : Math.Round(100d * KhachQuayLai / SoKhach, 1);
    public double PhienMoiKhach => SoKhach == 0 ? 0 : Math.Round((double)PhienTichDiem / SoKhach, 1);

    /// <summary>Khoảng cách trung bình (ngày) giữa 2 lần sạc liên tiếp của cùng khách trong kỳ.</summary>
    public double? KhoangCachSacTrungBinhNgay { get; init; }

    public PointFlow Diem { get; init; } = new(0, 0, 0, 0, 0);

    public List<CustomerDayStat> TheoNgay { get; init; } = new();
    public List<TopCustomerStat> TopKhach { get; init; } = new();
    public List<LapsedCustomerStat> KhachVangLau { get; init; } = new();
    public List<InsightNote> GoiY { get; init; } = new();
}

/// <summary>Thống kê khách hàng & tích điểm: tỷ lệ phiên có tích điểm, khách quay lại, điểm phát/đổi/tồn.</summary>
public static class CustomerStats
{
    public const int SoNgayVang = 30;
    public const int SoNgayVangToiDa = 180;

    public static CustomerStatsReport Build(
        DateTime tuNgay,
        DateTime denNgay,
        IReadOnlyList<ChargingDayTrendStat> phienTheoNgay,
        IReadOnlyList<LoyaltyClaimRow> claimsTrongKy,
        IReadOnlyList<CustomerHistory> lichSuKhach,
        PointFlow diem,
        int phieuDangCho)
    {
        var from = tuNgay.Date;
        var to = denNgay.Date < from ? from : denNgay.Date;
        var claims = claimsTrongKy.Where(c => c.Ngay.Date >= from && c.Ngay.Date <= to).ToList();
        var tongPhien = phienTheoNgay.Sum(d => d.SoPhien);

        var claimByDay = claims.GroupBy(c => c.Ngay.Date).ToDictionary(g => g.Key, g => g.Count());
        var theoNgay = phienTheoNgay
            .Select(d => new CustomerDayStat(d.Ngay, d.SoPhien, claimByDay.GetValueOrDefault(d.Ngay.Date)))
            .ToList();

        var byCustomer = claims.GroupBy(c => c.CustomerId).ToList();
        var history = lichSuKhach.ToDictionary(h => h.CustomerId);
        var khachMoi = byCustomer.Count(g => history.TryGetValue(g.Key, out var h) ? h.LanDau.Date >= from : true);
        var quayLai = byCustomer.Count(g => g.Count() >= 2);

        var gaps = new List<double>();
        foreach (var g in byCustomer)
        {
            var days = g.Select(c => c.Ngay).OrderBy(x => x).ToList();
            for (var i = 1; i < days.Count; i++) gaps.Add((days[i] - days[i - 1]).TotalDays);
        }

        var top = byCustomer
            .Select(g =>
            {
                var last = g.OrderByDescending(c => c.Ngay).First();
                var plate = g.Where(c => c.BienSo != null).OrderByDescending(c => c.Ngay).Select(c => c.BienSo).FirstOrDefault();
                return new TopCustomerStat(g.Key, last.SoDienThoai, last.HoTen, plate, g.Count(), g.Sum(c => c.Kwh), g.Sum(c => c.TongTien), last.Ngay);
            })
            .OrderByDescending(x => x.Kwh).ThenByDescending(x => x.SoPhien)
            .Take(10)
            .ToList();

        // Khách từng sạc ≥ 2 lần, lần cuối cách cuối kỳ 30–180 ngày → nên nhắn mời quay lại.
        var vang = lichSuKhach
            .Where(h => h.SoPhien >= 2)
            .Select(h => (h, Ngay: (int)(to - h.LanCuoi.Date).TotalDays))
            .Where(x => x.Ngay >= SoNgayVang && x.Ngay <= SoNgayVangToiDa)
            .OrderByDescending(x => x.h.Kwh)
            .Take(20)
            .ToList();

        var report = new CustomerStatsReport
        {
            TongPhien = tongPhien,
            PhienTichDiem = claims.Count,
            PhieuDangCho = phieuDangCho,
            SoKhach = byCustomer.Count,
            KhachMoi = khachMoi,
            KhachQuayLai = quayLai,
            KhoangCachSacTrungBinhNgay = gaps.Count == 0 ? null : Math.Round(gaps.Average(), 1),
            Diem = diem,
            TheoNgay = theoNgay,
            TopKhach = top,
        };
        report.KhachVangLau.AddRange(vang.Select(x => new LapsedCustomerStat(
            x.h.CustomerId, "", null, x.h.SoPhien, x.h.Kwh, x.h.LanCuoi, x.Ngay)));
        report.GoiY.AddRange(Insights(report));
        return report;
    }

    /// <summary>Gắn SĐT / tên cho danh sách khách vắng (tầng dữ liệu tra riêng vì khách không có phiếu trong kỳ).</summary>
    public static void AttachLapsedInfo(CustomerStatsReport report, IReadOnlyDictionary<int, (string SoDienThoai, string? HoTen)> khach)
    {
        for (var i = 0; i < report.KhachVangLau.Count; i++)
        {
            var x = report.KhachVangLau[i];
            if (khach.TryGetValue(x.CustomerId, out var k))
                report.KhachVangLau[i] = x with { SoDienThoai = k.SoDienThoai, HoTen = k.HoTen };
        }
    }

    private static IEnumerable<InsightNote> Insights(CustomerStatsReport r)
    {
        if (r.TongPhien == 0) yield break;
        var rate = r.TyLeTichDiemPhanTram;
        if (rate < 20)
            yield return new("cao", $"Chỉ {rate:0.#}% phiên sạc có tích điểm. Đặt bảng hướng dẫn + mã QR ngay tại trụ sạc và nhắc khách gửi ảnh qua Zalo khi đang chờ sạc.");
        else if (rate < 40)
            yield return new("tb", $"{rate:0.#}% phiên sạc có tích điểm. Có thể tăng bằng quà đổi ít điểm (VD ly nước 20 điểm) để khách thấy lợi ích ngay lần đầu.");
        else
            yield return new("tot", $"{rate:0.#}% phiên sạc có tích điểm — mức tốt. Tập trung giữ chân khách quay lại.");

        if (r.SoKhach >= 5 && r.TyLeQuayLaiPhanTram < 30)
            yield return new("tb", $"Chỉ {r.TyLeQuayLaiPhanTram:0.#}% khách sạc từ 2 lần trong kỳ. Thử chương trình \"sạc 5 lần tặng 1 ly cà phê\" hoặc nhân điểm vào giờ vắng.");
        if (r.KhachVangLau.Count > 0)
            yield return new("tb", $"{r.KhachVangLau.Count} khách quen đã hơn {SoNgayVang} ngày chưa quay lại — xem danh sách bên dưới để nhắn mời qua Zalo.");
        if (r.Diem.DiemTon > 0 && r.Diem.DiemPhatTrongKy > 0 && r.Diem.DiemDoiTrongKy < r.Diem.DiemPhatTrongKy * 0.2m)
            yield return new("tb", "Khách tích nhiều nhưng ít đổi quà: điểm tồn là khoản trạm còn nợ khách. Nên thêm quà ít điểm, dễ đổi.");
    }
}
