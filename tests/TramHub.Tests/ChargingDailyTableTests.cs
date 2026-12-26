using ClosedXML.Excel;
using TramHub.Core.Loyalty;

namespace TramHub.Tests;

/// <summary>Bảng "Chi tiết từng ngày" của Thống kê sạc (tầng 2 báo cáo) + trang "Xu hướng ngày" trong Excel.</summary>
public class ChargingDailyTableTests
{
    private static ChargingStatRow S(long id, DateTime start, int minutes, decimal kwh, bool thieuKwh = false) =>
        new(id, 1, "Trạm A", 3858m, 4, "SC_120kW_L_SAS", start, start.AddMinutes(minutes), start.AddMinutes(minutes), kwh, kwh * 3858m, thieuKwh);

    private static readonly DateTime D1 = new(2026, 12, 1); // Thứ Ba

    [Fact]
    public void Total_row_matches_report_kpis_and_empty_days_count_in_average()
    {
        // 10 ngày, chỉ 2 ngày có lượt → trung bình chia 10, không chia 2.
        var rows = new[]
        {
            S(1, D1.AddHours(8), 60, 30m),
            S(2, D1.AddHours(20), 60, 20m),
            S(3, D1.AddDays(3).AddHours(9), 60, 50m),
        };
        var report = ChargingStats.Build(rows, D1, D1.AddDays(9));
        var b = ChargingDailyTables.Build(report);

        Assert.False(b.TheoThang);
        Assert.Equal(10, b.Dong.Count);
        Assert.Equal(D1.AddDays(9), b.Dong[0].TuNgay); // mới nhất trước
        Assert.Equal(report.TongPhien, b.Tong.SoPhien);
        Assert.Equal(report.TongKwh, b.Tong.Kwh);
        Assert.Equal(report.DoanhThuThucNhan, b.Tong.DoanhThuThucNhan);
        Assert.Equal(report.LoiNhuanGop, b.Tong.LaiGop);
        Assert.Equal(report.KwhSacUocTinhTrongKhungGioMatTroi, b.Tong.KwhGioDmt);
        Assert.Equal(10m, b.TrungBinhNgay.Kwh);       // 100 kWh / 10 ngày
        Assert.Equal(0.3m, b.TrungBinhNgay.SoPhien);  // 3 lượt / 10 ngày
        Assert.Equal(report.KwhTrungBinhMoiNgay, b.TrungBinhNgay.Kwh);
    }

    [Fact]
    public void Kwh_per_session_ignores_sessions_missing_kwh()
    {
        var rows = new[]
        {
            S(1, D1.AddHours(8), 60, 30m),
            S(2, D1.AddHours(9), 60, 0m, thieuKwh: true),
        };
        var b = ChargingDailyTables.Build(ChargingStats.Build(rows, D1, D1));
        Assert.Equal(2, b.Dong[0].SoPhien);
        Assert.Equal(30m, b.Dong[0].KwhMoiLuot);
    }

    [Fact]
    public void Flags_empty_low_and_high_days_only_when_period_is_long_enough()
    {
        var rows = new List<ChargingStatRow>();
        long id = 1;
        for (var i = 0; i < 7; i++)
        {
            if (i == 2) continue;                                    // ngày trống
            var kwh = i == 4 ? 5m : i == 6 ? 60m : 20m;              // ngày 4 thấp, ngày 6 cao
            rows.Add(S(id++, D1.AddDays(i).AddHours(20), 60, kwh));
        }
        var b = ChargingDailyTables.Build(ChargingStats.Build(rows, D1, D1.AddDays(6)));
        ChargingDayFlag F(int i) => b.Dong.Single(d => d.TuNgay == D1.AddDays(i)).DanhDau;

        Assert.Equal(ChargingDayFlag.KhongCoLuot, F(2));
        Assert.Equal(ChargingDayFlag.Thap, F(4));
        Assert.Equal(ChargingDayFlag.Cao, F(6));
        Assert.Equal(ChargingDayFlag.BinhThuong, F(0));
        Assert.Equal(3, b.SoNgayBatThuong);

        var shortPeriod = ChargingDailyTables.Build(ChargingStats.Build(rows, D1, D1.AddDays(3)));
        Assert.Equal(0, shortPeriod.SoNgayBatThuong);
    }

    [Fact]
    public void Long_period_groups_by_month_with_partial_months()
    {
        var rows = new[]
        {
            S(1, new DateTime(2026, 10, 20, 9, 0, 0), 60, 10m),
            S(2, new DateTime(2026, 12, 5, 9, 0, 0), 60, 40m),
        };
        var report = ChargingStats.Build(rows, new DateTime(2026, 10, 15), new DateTime(2026, 12, 31));
        var b = ChargingDailyTables.Build(report);

        Assert.True(b.TheoThang);
        Assert.Equal(["Tháng 12/2026", "Tháng 11/2026", "Tháng 10/2026"], b.Dong.Select(d => d.Nhan));
        Assert.Equal(17, b.Dong[2].SoNgay); // 15–31/10
        Assert.Equal(40m, b.Dong[0].Kwh);
        Assert.Equal(b.Tong.Kwh, b.Dong.Sum(d => d.Kwh));
    }

    [Fact]
    public void Solar_production_and_fill_rate_use_entered_days_and_capacity()
    {
        var rows = new[] { S(1, D1.AddHours(10), 60, 48m), S(2, D1.AddDays(1).AddHours(10), 60, 24m) };
        var report = ChargingStats.Build(rows, D1, D1.AddDays(1));
        var b = ChargingDailyTables.Build(report, [(D1, 100m)], congSuatKw: 100, congSuatUocTinh: true);

        Assert.True(b.CoDmtPhat);
        Assert.True(b.CoCongSuat && b.CongSuatUocTinh);
        var d1 = b.Dong.Single(d => d.TuNgay == D1);
        var d2 = b.Dong.Single(d => d.TuNgay == D1.AddDays(1));
        Assert.Equal(100m, d1.KwhDmtPhat);
        Assert.Null(d2.KwhDmtPhat);                   // chưa nhập ≠ phát 0 kWh
        Assert.Equal(100m, b.TrungBinhNgay.KwhDmtPhat); // chia cho số ngày đã nhập
        Assert.Equal(2.0, d1.LapDayDienPhanTram);     // 48 / (100 × 24)
        Assert.Equal(1.5, b.Tong.LapDayDienPhanTram); // 72 / (100 × 24 × 2)

        var noCap = ChargingDailyTables.Build(report);
        Assert.False(noCap.CoCongSuat);
        Assert.Null(noCap.Dong[0].LapDayDienPhanTram);
    }

    [Fact]
    public void Excel_daily_sheet_has_rows_total_and_average()
    {
        var rows = new[] { S(1, D1.AddHours(10), 60, 30m), S(2, D1.AddDays(2).AddHours(10), 60, 10m) };
        var report = ChargingStats.Build(rows, D1, D1.AddDays(2));

        using var ms = new MemoryStream(ChargingStats.ExportExcel(report, "Trạm A"));
        using var wb = new XLWorkbook(ms);
        var ws = wb.Worksheet("Xu hướng ngày");
        var labels = ws.Column(1).CellsUsed().Select(c => c.GetString()).ToList();

        Assert.Contains("Tổng", labels);
        Assert.Contains("Trung bình / ngày", labels);
        Assert.Contains(labels, l => l.EndsWith("02/12/2026")); // ngày trống vẫn có dòng
        var total = ws.Column(1).CellsUsed().Single(c => c.GetString() == "Tổng").Address.RowNumber;
        Assert.Equal(40m, ws.Cell(total, 4).GetValue<decimal>());
    }
}
