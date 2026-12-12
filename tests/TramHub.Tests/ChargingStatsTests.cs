using ClosedXML.Excel;
using TramHub.Core.Loyalty;

namespace TramHub.Tests;

public class ChargingStatsTests
{
    private static ChargingStatRow Session(
        long id,
        DateTime start,
        int chargeMinutes,
        decimal kwh,
        decimal? money = null,
        string? model = "SC_120kW_L_SAS",
        int idleMinutes = 0,
        int stationId = 1,
        string stationName = "Trạm A",
        decimal? unitPrice = 3858m,
        int? ports = 4)
    {
        var stop = chargeMinutes > 0 ? start.AddMinutes(chargeMinutes) : (DateTime?)null;
        var end = stop != null ? stop.Value.AddMinutes(idleMinutes) : (DateTime?)null;
        return new ChargingStatRow(id, stationId, stationName, unitPrice, ports, model, start, stop, end, kwh, money);
    }

    [Fact]
    public void Evn_tier_classification_respects_weekday_peak_and_sunday_no_peak()
    {
        var wed = new DateTime(2026, 12, 9);
        Assert.Equal(EvnTariffTier.CaoDiem, ChargingProfitSetting.ClassifyEvnTier(wed.AddHours(10)));
        Assert.Equal(EvnTariffTier.CaoDiem, ChargingProfitSetting.ClassifyEvnTier(wed.AddHours(18)));
        Assert.Equal(EvnTariffTier.ThapDiem, ChargingProfitSetting.ClassifyEvnTier(wed.AddHours(23)));
        Assert.Equal(EvnTariffTier.ThapDiem, ChargingProfitSetting.ClassifyEvnTier(wed.AddHours(2)));
        Assert.Equal(EvnTariffTier.BinhThuong, ChargingProfitSetting.ClassifyEvnTier(wed.AddHours(14)));

        var sun = new DateTime(2026, 12, 6);
        Assert.Equal(EvnTariffTier.BinhThuong, ChargingProfitSetting.ClassifyEvnTier(sun.AddHours(10)));
        Assert.Equal(EvnTariffTier.BinhThuong, ChargingProfitSetting.ClassifyEvnTier(sun.AddHours(18)));
        Assert.Equal(EvnTariffTier.ThapDiem, ChargingProfitSetting.ClassifyEvnTier(sun.AddHours(22).AddMinutes(30)));
    }

    [Fact]
    public void Vin_franchise_mode_pays_by_charger_power_and_solar_by_evn_hour()
    {
        // Thứ 4 09/12/2026:
        // Phiên 1: Trụ 120kW, 10:00–11:00 (Cao điểm EVN + có nắng), 100 kWh
        //   - Chia sẻ Vin: 100 × 850 = 85.000đ
        //   - ĐMT (70% = 70 kWh) bán giá cao điểm 4.587đ = 321.090đ
        // Phiên 2: Trụ 60kW, 22:00–23:00 (Đêm, không nắng), 100 kWh
        //   - Chia sẻ Vin: 100 × 750 = 75.000đ
        //   - ĐMT: 0đ; điện lưới Vin hoàn 100% → chi phí điện = 0đ
        var wed = new DateTime(2026, 12, 9);
        var cfg = ChargingProfitSetting.Default();
        var rows = new[]
        {
            Session(1, wed.AddHours(10), 60, 100m, 385_800m, model: "SC_120kW_L_SAS"),
            Session(2, wed.AddHours(22), 60, 100m, 385_800m, model: "SC_60kW_V3"),
        };

        var report = ChargingStats.Build(rows, wed, wed, cfg);

        Assert.Equal(100m, report.KwhTruLon);
        Assert.Equal(100m, report.KwhTruNho);
        Assert.Equal(70m, report.KwhDienMatTroi);
        Assert.Equal(160_000m, report.DoanhThuChiaSeVin); // 85.000 + 75.000
        Assert.Equal(70m * cfg.GiaDienCaoDiem, report.DoanhThuDienMatTroi);
        Assert.Equal(160_000m + 70m * cfg.GiaDienCaoDiem, report.DoanhThuThucNhan);
        Assert.Equal(0m, report.TongChiPhiDien);
        Assert.Equal(report.DoanhThuThucNhan, report.LoiNhuanGop);

        var solarPeak = report.TheoKhungGiaEvn.Single(t => t.Khung == EvnTariffTier.DienMatTroiCaoDiem);
        Assert.Equal(70m, solarPeak.Kwh);
        Assert.Equal(cfg.GiaDienCaoDiem, solarPeak.DonGiaDienApDung);
        Assert.Equal(850m + cfg.GiaDienCaoDiem, solarPeak.LoiNhuanMoiKwh);

        var ch120 = report.TheoTruSac.Single(c => c.Model == "SC_120kW_L_SAS");
        var ch60 = report.TheoTruSac.Single(c => c.Model == "SC_60kW_V3");
        Assert.Equal(850m, ch120.DonGiaChiaSeApDung);
        Assert.Equal(750m, ch60.DonGiaChiaSeApDung);
    }

    [Fact]
    public void Vin_franchise_solar_on_sunday_morning_sells_at_normal_evn_rate()
    {
        // Chủ nhật 06/12/2026 10:00–11:00: Chủ nhật không có giờ cao điểm → ĐMT bán giá bình thường (2.666đ)
        var sun = new DateTime(2026, 12, 6);
        var cfg = ChargingProfitSetting.Default();
        cfg.TyLeDienMatTroiPhanTram = 100m;
        cfg.GiaDienMatTroi = 500m; // khấu hao ĐMT 500đ/kWh

        var rows = new[] { Session(1, sun.AddHours(10), 60, 100m, 385_800m, model: "SC_60kW_V3") };
        var report = ChargingStats.Build(rows, sun, sun, cfg);

        Assert.Equal(75_000m, report.DoanhThuChiaSeVin);
        Assert.Equal(100m * cfg.GiaDienBinhThuong, report.DoanhThuDienMatTroi);
        Assert.Equal(50_000m, report.TongChiPhiDien); // 100 × 500đ khấu hao ĐMT
        Assert.Equal(75_000m + 100m * cfg.GiaDienBinhThuong - 50_000m, report.LoiNhuanGop);
    }

    [Fact]
    public void Self_operated_mode_splits_session_crossing_evn_boundary_accurately()
    {
        var day = new DateTime(2026, 12, 9);
        var cfg = new ChargingProfitSetting
        {
            CheDoTinh = ChargingProfitMode.GiaBanTruDienEvn,
            CoDienMatTroi = false,
        };
        var rows = new[] { Session(1, day.AddHours(16).AddMinutes(30), 60, 60m, 240_000m) };

        var report = ChargingStats.Build(rows, day, day, cfg);

        var normal = report.TheoKhungGiaEvn.Single(t => t.Khung == EvnTariffTier.BinhThuong);
        var peak = report.TheoKhungGiaEvn.Single(t => t.Khung == EvnTariffTier.CaoDiem);

        Assert.Equal(30m, normal.Kwh);
        Assert.Equal(30m, peak.Kwh);
        Assert.Equal(30m * cfg.GiaDienBinhThuong + 30m * cfg.GiaDienCaoDiem, report.TongChiPhiDien);
        Assert.Equal(30m, report.TheoGio[16].Kwh);
        Assert.Equal(30m, report.TheoGio[17].Kwh);
    }

    [Fact]
    public void Parses_rated_power_from_charger_model_and_computes_efficiency_and_idle()
    {
        Assert.Equal(120m, ChargingStats.ParseRatedPowerKw("SC_120kW_L_SAS"));
        Assert.Equal(60m, ChargingStats.ParseRatedPowerKw("SC_60kW_V3"));
        Assert.Equal(7.4m, ChargingStats.ParseRatedPowerKw("AC_7.4kW_Home"));
        Assert.Null(ChargingStats.ParseRatedPowerKw("UnknownModel"));

        var day = new DateTime(2026, 12, 9);
        var rows = new[] { Session(1, day.AddHours(14), 30, 30m, 115_740m, model: "SC_120kW_L_SAS", idleMinutes: 18) };

        var report = ChargingStats.Build(rows, day, day);
        var ch = Assert.Single(report.TheoTruSac);

        Assert.Equal(120m, ch.CongSuatDanhDinhKw);
        Assert.Equal(60.0, ch.CongSuatThucTeTrungBinhKw);
        Assert.Equal(50.0, ch.HieuSuatCongSuatPhanTram);
        Assert.Equal(18.0, ch.ThoiGianCamChoTrungBinhPhut);
    }

    [Fact]
    public void Weekday_analysis_normalizes_by_day_count_and_detects_busy_and_slow_days()
    {
        var from = new DateTime(2026, 12, 1);
        var to = new DateTime(2026, 12, 14);
        var rows = new List<ChargingStatRow>();
        long id = 1;

        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var kwh = d.DayOfWeek switch
            {
                DayOfWeek.Saturday => 200m,
                DayOfWeek.Tuesday => 40m,
                _ => 100m,
            };
            rows.Add(Session(id++, d.AddHours(18), 60, kwh, kwh * 3858m));
        }

        var report = ChargingStats.Build(rows, from, to);

        Assert.Equal(7, report.TheoThuTrongTuan.Count);
        Assert.Equal(7 * 24, report.BanDoNhiet.Count);
        Assert.Equal(DayOfWeek.Saturday, report.ThuDongNhat!.Thu);
        Assert.Equal(200m, report.ThuDongNhat.KwhTrungBinhNgay);
        Assert.Equal(TrafficLevel.CaoDiem, report.ThuDongNhat.MucLuuLuong);

        Assert.Equal(DayOfWeek.Tuesday, report.ThuThapNhat!.Thu);
        Assert.Equal(40m, report.ThuThapNhat.KwhTrungBinhNgay);
        Assert.Equal(TrafficLevel.ThapDiem, report.ThuThapNhat.MucLuuLuong);
    }

    [Fact]
    public void Vin_franchise_recommendations_highlight_solar_peak_charger_mix_and_slow_days()
    {
        var from = new DateTime(2026, 12, 1);
        var to = new DateTime(2026, 12, 7);
        var prevFrom = new DateTime(2026, 11, 24);

        // Kỳ hiện tại: sạc tối 18h (không nắng), 50% trụ 60kW + 50% trụ 120kW, Thứ 3 thấp nhất
        var current = new List<ChargingStatRow>();
        long id = 1;
        for (var i = 0; i < 7; i++)
        {
            var d = from.AddDays(i);
            var kwh = d.DayOfWeek == DayOfWeek.Tuesday ? 10m : 50m;
            var model = i % 2 == 0 ? "SC_60kW_V3" : "SC_120kW_L_SAS";
            current.Add(Session(id++, d.AddHours(18), 45, kwh, kwh * 3858m, model: model));
        }
        var previous = new[] { Session(999, prevFrom.AddHours(14), 60, 155m, 155m * 3858m) };

        var activeRules = new[]
        {
            new PointRateRule { Ten = "ĐMT sáng", TuGio = new TimeSpan(9, 30, 0), DenGio = new TimeSpan(11, 30, 0), DiemMoiKwh = 2.0m, DangBat = true }
        };

        var report = ChargingStats.Build(current, from, to, ChargingProfitSetting.Default(), previous, activeRules);

        Assert.NotNull(report.SoSanhKyTruoc);
        Assert.Equal(100.0, report.SoSanhKyTruoc!.TangTruongKwhPhanTram);

        var solarPeakRec = report.DeXuatKhuyenMai.FirstOrDefault(r => r.Ma == "solar-peak-morning");
        Assert.NotNull(solarPeakRec);
        Assert.True(solarPeakRec!.DaCoKhungGio);
        Assert.Equal(2.0m, solarPeakRec.GoiYDiemMoiKwh);

        Assert.Contains(report.DeXuatKhuyenMai, r => r.Ma == "midday-solar");
        Assert.Contains(report.DeXuatKhuyenMai, r => r.Ma == "charger-mix-120kw");
        Assert.Contains(report.DeXuatKhuyenMai, r => r.Ma == "slow-weekday");
    }

    [Fact]
    public void Export_excel_generates_six_valid_worksheets()
    {
        var day = new DateTime(2026, 12, 9);
        var rows = new[]
        {
            Session(1, day.AddHours(10), 40, 35.5m, 136_959m, "SC_120kW_L_SAS"),
            Session(2, day.AddHours(23), 35, 28.0m, 108_024m, "SC_60kW_V3"),
        };
        var report = ChargingStats.Build(rows, day.AddDays(-6), day);

        var bytes = ChargingStats.ExportExcel(report, "Trạm Kiến Đức");
        Assert.True(bytes.Length > 0);

        using var ms = new MemoryStream(bytes);
        using var wb = new XLWorkbook(ms);
        Assert.Equal(6, wb.Worksheets.Count);
        Assert.Contains(wb.Worksheets, ws => ws.Name == "Tổng quan & EVN");
        Assert.Contains(wb.Worksheets, ws => ws.Name == "Xu hướng ngày");
        Assert.Contains(wb.Worksheets, ws => ws.Name == "Khung giờ 24h");
        Assert.Contains(wb.Worksheets, ws => ws.Name == "Thứ trong tuần");
        Assert.Contains(wb.Worksheets, ws => ws.Name == "Hiệu suất trụ & Trạm");
        Assert.Contains(wb.Worksheets, ws => ws.Name == "Bản đồ nhiệt 7x24");
    }

    [Fact]
    public void Effective_dated_schedules_preserve_historical_rates_and_apply_new_rates_after_change_date()
    {
        // Mốc 1 từ 01/12/2026: trụ 120kW = 850đ, trụ 60kW = 750đ, chi phí cố định 3.000.000đ/tháng (100.000đ/ngày)
        // Mốc 2 từ 06/12/2026: Vin đổi sang trụ 120kW = 800đ, trụ 60kW = 700đ, chi phí cố định 6.000.000đ/tháng (200.000đ/ngày)
        var s1 = new ChargingProfitSetting
        {
            Id = 1,
            ApDungTuNgay = new DateTime(2026, 12, 1),
            GhiChu = "Chính sách cũ",
            CheDoTinh = ChargingProfitMode.NhuongQuyenVin,
            NguongCongSuatTruLonKw = 120m,
            TienChiaSeTruLon = 850m,
            TienChiaSeTruNho = 750m,
            CoDienMatTroi = false,
            ChiPhiCoDinhThang = 3_000_000m,
        };
        var s2 = new ChargingProfitSetting
        {
            Id = 2,
            ApDungTuNgay = new DateTime(2026, 12, 6),
            GhiChu = "Vin điều chỉnh 06/12",
            CheDoTinh = ChargingProfitMode.NhuongQuyenVin,
            NguongCongSuatTruLonKw = 120m,
            TienChiaSeTruLon = 800m,
            TienChiaSeTruNho = 700m,
            CoDienMatTroi = false,
            ChiPhiCoDinhThang = 6_000_000m,
        };

        var from = new DateTime(2026, 12, 1);
        var to = new DateTime(2026, 12, 10); // 5 ngày mốc 1 (01–05) + 5 ngày mốc 2 (06–10)

        var rows = new[]
        {
            // Ngày 03/12 (thuộc mốc 1): 100 kWh trụ 120kW → 85.000đ; 100 kWh trụ 60kW → 75.000đ
            Session(1, new DateTime(2026, 12, 3, 21, 0, 0), 60, 100m, 385_800m, model: "SC_120kW_L_SAS"),
            Session(2, new DateTime(2026, 12, 3, 22, 0, 0), 60, 100m, 385_800m, model: "SC_60kW_V3"),
            // Ngày 08/12 (thuộc mốc 2): 100 kWh trụ 120kW → 80.000đ; 100 kWh trụ 60kW → 70.000đ
            Session(3, new DateTime(2026, 12, 8, 21, 0, 0), 60, 100m, 385_800m, model: "SC_120kW_L_SAS"),
            Session(4, new DateTime(2026, 12, 8, 22, 0, 0), 60, 100m, 385_800m, model: "SC_60kW_V3"),
        };

        // Truyền ngược thứ tự để xác nhận hàm tự sắp xếp đúng theo ngày hiệu lực
        var report = ChargingStats.Build(rows, from, to, [s2, s1]);

        Assert.Equal(2, report.SoMocApDungTrongKy);
        Assert.Equal(85_000m + 75_000m + 80_000m + 70_000m, report.DoanhThuChiaSeVin); // 310.000đ
        Assert.Equal(310_000m, report.LoiNhuanGop);
        // Chi phí cố định: 5 ngày × 100.000đ + 5 ngày × 200.000đ = 1.500.000đ
        Assert.Equal(1_500_000m, report.ChiPhiCoDinhPhanBo);

        // Đơn giá chia sẻ bình quân của trụ 120kW = (85.000 + 80.000) / 200 = 825đ
        var ch120 = report.TheoTruSac.Single(c => c.Model == "SC_120kW_L_SAS");
        Assert.Equal(825m, ch120.DonGiaChiaSeApDung);

        // Phiên sớm hơn mốc đầu tiên (VD 25/11) vẫn fallback về mốc đầu tiên (s1 = 850đ)
        var resolvedEarly = ChargingProfitSetting.ResolveForDate([s1, s2], new DateTime(2026, 11, 25));
        Assert.Equal(850m, resolvedEarly.TienChiaSeTruLon);

        // Xuất Excel có chứa bảng lịch sử mốc áp dụng trong kỳ
        var excelBytes = ChargingStats.ExportExcel(report);
        using var ms = new MemoryStream(excelBytes);
        using var wb = new XLWorkbook(ms);
        var ws1Text = string.Join(" ", wb.Worksheet("Tổng quan & EVN").CellsUsed().Select(c => c.GetString()));
        Assert.Contains("LỊCH SỬ MỐC CHIA SẺ", ws1Text);
        Assert.Contains("Vin điều chỉnh 06/12", ws1Text);
    }
}
