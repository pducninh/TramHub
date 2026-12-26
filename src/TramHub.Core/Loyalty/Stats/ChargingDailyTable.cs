namespace TramHub.Core.Loyalty;

/// <summary>Đánh dấu dòng bất thường trong bảng chi tiết (so với trung bình kWh/ngày của kỳ).</summary>
public enum ChargingDayFlag
{
    BinhThuong = 0,
    /// <summary>Không có lượt sạc nào (trụ hỏng, mất điện, chưa nhập Excel?).</summary>
    KhongCoLuot = 1,
    /// <summary>kWh dưới 50% trung bình ngày của kỳ.</summary>
    Thap = 2,
    /// <summary>kWh trên 150% trung bình ngày của kỳ.</summary>
    Cao = 3,
}

/// <summary>Một dòng của bảng "Chi tiết từng ngày" (hoặc một tháng khi kỳ dài).</summary>
public sealed record ChargingDailyRow(
    string Nhan,
    DateTime TuNgay,
    DateTime DenNgay,
    int SoNgay,
    bool LaCuoiTuan,
    int SoPhien,
    int SoPhienThieuKwh,
    decimal Kwh,
    decimal DoanhThuThucNhan,
    decimal ChiPhiTrucTiep,
    decimal LaiGop,
    int PhienGioDmt,
    decimal KwhGioDmt,
    decimal? KwhDmtPhat,
    double? LapDayDienPhanTram,
    ChargingDayFlag DanhDau = ChargingDayFlag.BinhThuong)
{
    /// <summary>kWh trung bình mỗi lượt — chỉ chia cho lượt có kWh trong Excel.</summary>
    public decimal KwhMoiLuot => SoPhien - SoPhienThieuKwh <= 0 ? 0m : Math.Round(Kwh / (SoPhien - SoPhienThieuKwh), 1);

    public decimal LaiMoiKwh => Kwh <= 0 ? 0m : Math.Round(LaiGop / Kwh, 0);

    /// <summary>Tỷ trọng kWh sạc (ước tính) rơi vào khung giờ điện mặt trời.</summary>
    public double PhanTramGioDmt => Kwh <= 0 ? 0d : Math.Round((double)(100m * KwhGioDmt / Kwh), 1);

    public double? TyLeLaiPhanTram => DoanhThuThucNhan <= 0 ? null : Math.Round((double)(100m * LaiGop / DoanhThuThucNhan), 1);
}

/// <summary>Bảng chi tiết theo thời gian (tầng 2 của báo cáo): các dòng mới nhất trước + dòng Tổng + dòng Trung bình/ngày.</summary>
public sealed class ChargingDailyTable
{
    public bool TheoThang { get; init; }
    public int SoNgayTrongKy { get; init; }
    public List<ChargingDailyRow> Dong { get; init; } = new();
    public ChargingDailyRow Tong { get; init; } = null!;
    /// <summary>Tổng ÷ số ngày trong kỳ (tính cả ngày không có lượt — không bỏ ngày trống).</summary>
    public ChargingDailyAverage TrungBinhNgay { get; init; } = null!;
    /// <summary>Có số điện mặt trời phát đã nhập trong kỳ (không có thì ẩn cột).</summary>
    public bool CoDmtPhat { get; init; }
    /// <summary>Có công suất trạm để tính lấp đầy theo điện.</summary>
    public bool CoCongSuat { get; init; }
    public bool CongSuatUocTinh { get; init; }
    public int SoNgayBatThuong => Dong.Count(d => d.DanhDau != ChargingDayFlag.BinhThuong);
}

public static class ChargingDailyTables
{
    /// <summary>Kỳ dài hơn số ngày này thì gộp theo tháng (365 dòng theo ngày không ai đọc).</summary>
    public const int GopThangKhiQuaNgay = 62;

    /// <summary>Đánh dấu bất thường chỉ khi kỳ đủ dài để trung bình có nghĩa.</summary>
    public const int SoNgayToiThieuDanhDau = 7;

    public const decimal NguongThap = 0.5m;
    public const decimal NguongCao = 1.5m;

    /// <param name="report">Báo cáo đã dựng bằng <c>ChargingStats.Build</c> (TheoNgay đã gồm cả ngày không có lượt).</param>
    /// <param name="dmtPhat">kWh điện mặt trời phát chủ trạm đã nhập (mỗi trạm × ngày một dòng; cộng theo ngày).</param>
    /// <param name="congSuatKw">Tổng công suất các trạm đang xem (<see cref="StationCapacity"/>); null = không tính lấp đầy.</param>
    public static ChargingDailyTable Build(
        ChargingStatsReport report,
        IEnumerable<(DateTime Ngay, decimal Kwh)>? dmtPhat = null,
        double? congSuatKw = null,
        bool congSuatUocTinh = false)
    {
        var from = report.TuNgay.Date;
        var to = report.DenNgay.Date;
        var soNgay = Math.Max(1, report.SoNgayTrongKy > 0 ? report.SoNgayTrongKy : (int)(to - from).TotalDays + 1);
        var kw = congSuatKw is > 0 ? congSuatKw : null;

        var gioDmt = report.TheoNgayKhungGioMatTroi
            .GroupBy(x => x.Ngay.Date)
            .ToDictionary(g => g.Key, g => (Phien: g.Sum(x => x.SoPhien), Kwh: g.Sum(x => x.KwhSacUocTinh)));
        var phat = (dmtPhat ?? [])
            .Where(x => x.Ngay.Date >= from && x.Ngay.Date <= to)
            .GroupBy(x => x.Ngay.Date)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Kwh));

        var ngay = report.TheoNgay.Select(d =>
        {
            gioDmt.TryGetValue(d.Ngay.Date, out var g);
            return new ChargingDailyRow(
                $"{ChargingStats.WeekdayShortLabel(d.Ngay.DayOfWeek)} {d.Ngay:dd/MM}",
                d.Ngay.Date, d.Ngay.Date, 1,
                d.Ngay.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday,
                d.SoPhien, d.SoPhienThieuKwh, d.Kwh,
                d.DoanhThuThucNhan, d.ChiPhiDien + d.ChiPhiKhac, d.LoiNhuanGop,
                g.Phien, g.Kwh,
                phat.TryGetValue(d.Ngay.Date, out var p) ? p : null,
                LapDay(d.Kwh, kw, 1));
        }).ToList();

        // Dòng Tổng lấy ĐÚNG số của thẻ chỉ số (đã làm tròn đến đồng) để hai nơi không lệch vài đồng.
        var tong = Sum("Tổng", from, to, soNgay, ngay, kw) with
        {
            Kwh = report.TongKwh,
            DoanhThuThucNhan = report.DoanhThuThucNhan,
            ChiPhiTrucTiep = report.TongChiPhiTrucTiep,
            LaiGop = report.LoiNhuanGop,
        };
        var tb = Average(tong, soNgay, phat.Count);

        var theoThang = soNgay > GopThangKhiQuaNgay;
        List<ChargingDailyRow> dong;
        if (theoThang)
        {
            dong = ngay.GroupBy(d => new DateTime(d.TuNgay.Year, d.TuNgay.Month, 1))
                .Select(g => Sum($"Tháng {g.Key:MM/yyyy}", g.Min(x => x.TuNgay), g.Max(x => x.DenNgay), g.Count(), g.ToList(), kw))
                .ToList();
        }
        else
        {
            dong = ngay.Select(d => d with { DanhDau = Flag(d, tb.Kwh, soNgay) }).ToList();
        }
        dong.Reverse(); // mới nhất trước

        return new ChargingDailyTable
        {
            TheoThang = theoThang,
            SoNgayTrongKy = soNgay,
            Dong = dong,
            Tong = tong,
            TrungBinhNgay = tb,
            CoDmtPhat = phat.Count > 0,
            CoCongSuat = kw != null,
            CongSuatUocTinh = kw != null && congSuatUocTinh,
        };
    }

    /// <summary>Đánh dấu một ngày so với trung bình kWh/ngày của kỳ.</summary>
    public static ChargingDayFlag Flag(ChargingDailyRow d, decimal kwhTrungBinhNgay, int soNgayTrongKy)
    {
        if (soNgayTrongKy < SoNgayToiThieuDanhDau || kwhTrungBinhNgay <= 0) return ChargingDayFlag.BinhThuong;
        if (d.SoPhien == 0) return ChargingDayFlag.KhongCoLuot;
        if (d.Kwh < kwhTrungBinhNgay * NguongThap) return ChargingDayFlag.Thap;
        if (d.Kwh > kwhTrungBinhNgay * NguongCao) return ChargingDayFlag.Cao;
        return ChargingDayFlag.BinhThuong;
    }

    public static string FlagLabel(ChargingDayFlag f) => f switch
    {
        ChargingDayFlag.KhongCoLuot => "Không có lượt",
        ChargingDayFlag.Thap => "Thấp bất thường",
        ChargingDayFlag.Cao => "Cao bất thường",
        _ => "",
    };

    private static double? LapDay(decimal kwh, double? kw, int soNgay) =>
        kw is double c ? Math.Round(100d * (double)kwh / (c * 24d * soNgay), 1) : null;

    private static ChargingDailyRow Sum(string nhan, DateTime tu, DateTime den, int soNgay, IReadOnlyList<ChargingDailyRow> rows, double? kw)
    {
        var kwh = rows.Sum(x => x.Kwh);
        var coPhat = rows.Any(x => x.KwhDmtPhat != null);
        return new ChargingDailyRow(
            nhan, tu, den, soNgay, false,
            rows.Sum(x => x.SoPhien), rows.Sum(x => x.SoPhienThieuKwh), kwh,
            rows.Sum(x => x.DoanhThuThucNhan), rows.Sum(x => x.ChiPhiTrucTiep), rows.Sum(x => x.LaiGop),
            rows.Sum(x => x.PhienGioDmt), rows.Sum(x => x.KwhGioDmt),
            coPhat ? rows.Sum(x => x.KwhDmtPhat ?? 0m) : null,
            LapDay(kwh, kw, soNgay));
    }

    /// <summary>
    /// Trung bình mỗi ngày = tổng ÷ MỌI ngày trong kỳ (kể cả ngày không có lượt).
    /// Riêng điện mặt trời phát chia cho số ngày ĐÃ nhập (ngày chưa nhập không phải ngày phát 0 kWh).
    /// </summary>
    private static ChargingDailyAverage Average(ChargingDailyRow t, int soNgay, int soNgayCoDmtPhat) => new(
        Math.Round((decimal)t.SoPhien / soNgay, 1),
        Math.Round(t.Kwh / soNgay, 1),
        Math.Round(t.DoanhThuThucNhan / soNgay, 0),
        Math.Round(t.ChiPhiTrucTiep / soNgay, 0),
        Math.Round(t.LaiGop / soNgay, 0),
        Math.Round((decimal)t.PhienGioDmt / soNgay, 1),
        Math.Round(t.KwhGioDmt / soNgay, 1),
        t.KwhDmtPhat is decimal p && soNgayCoDmtPhat > 0 ? Math.Round(p / soNgayCoDmtPhat, 1) : null);
}

/// <summary>Dòng "Trung bình / ngày". Các tỷ lệ (kWh/lượt, lãi/kWh, % giờ ĐMT, lấp đầy) lấy theo dòng Tổng.</summary>
public sealed record ChargingDailyAverage(
    decimal SoPhien,
    decimal Kwh,
    decimal DoanhThuThucNhan,
    decimal ChiPhiTrucTiep,
    decimal LaiGop,
    decimal PhienGioDmt,
    decimal KwhGioDmt,
    decimal? KwhDmtPhat);
