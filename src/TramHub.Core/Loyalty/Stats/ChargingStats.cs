using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace TramHub.Core.Loyalty;

/// <summary>Dữ liệu gọn của 1 phiên sạc dùng cho thống kê &amp; phân tích (không phụ thuộc EF Core).</summary>
public sealed record ChargingStatRow(
    long Id,
    int StationId,
    string TenTram,
    decimal? StationDonGiaKwh,
    int? StationSoCongSac,
    string? Model,
    DateTime BatDau,
    DateTime? Dung,
    DateTime? KetThuc,
    decimal Kwh,
    decimal? TongTien,
    bool ThieuKwh = false,
    decimal TienPhatQuaGio = 0m)
{
    /// <summary>Ngày ghi nhận theo lúc kết thúc phiên (giống V-Green) — xem <see cref="SessionDay"/>.</summary>
    public DateTime NgayGhiNhan => SessionDay.Of(BatDau, Dung, KetThuc);
}

public sealed record ChargingSolarWindowDailyStat(
    int StationId,
    string TenTram,
    DateTime Ngay,
    TimeSpan TuGio,
    TimeSpan DenGio,
    int SoPhien,
    decimal KwhSacUocTinh,
    int SoPhienThieuThoiLuong);

/// <summary>Phân loại mật độ lưu lượng (giờ hoặc ngày trong tuần).</summary>
public enum TrafficLevel
{
    ThapDiem = 1,
    BinhThuong = 2,
    CaoDiem = 3,
}

public enum PromoPriority
{
    Cao = 1,
    TrungBinh = 2,
    ThongTin = 3,
}

public sealed record ChargingDayTrendStat(
    DateTime Ngay,
    int SoPhien,
    decimal Kwh,
    decimal DoanhThuKhachTra,
    decimal DoanhThuThucNhan,
    decimal ChiPhiDien,
    decimal ChiPhiKhac,
    decimal LoiNhuanGop,
    decimal KwhTrungBinhTruot7Ngay,
    int SoPhienThieuKwh = 0);

public sealed record ChargingWeekTrendStat(
    DateTime TuanBatDau,
    DateTime TuanKetThuc,
    string NhanTuan,
    int SoPhien,
    decimal Kwh,
    decimal DoanhThuThucNhan,
    decimal LoiNhuanGop);

public sealed record ChargingEvnTierStat(
    EvnTariffTier Khung,
    string Nhan,
    string NhanNgan,
    decimal Kwh,
    double TyTrongKwhPhanTram,
    decimal DoanhThuThucNhan,
    decimal ChiPhiDien,
    decimal ChiPhiKhac,
    decimal LoiNhuanGop,
    decimal DonGiaDienApDung,
    decimal LoiNhuanMoiKwh);

public sealed record ChargingHourStat(
    int Gio,
    string NhanGio,
    int SoPhienBatDau,
    decimal Kwh,
    double TyTrongKwhPhanTram,
    decimal DoanhThuThucNhan,
    decimal ChiPhiDien,
    decimal LoiNhuanGop,
    decimal LoiNhuanMoiKwh,
    TrafficLevel MucLuuLuong,
    EvnTariffTier KhungEvnChinh);

public sealed record ChargingWeekdayStat(
    DayOfWeek Thu,
    string NhanThu,
    string NhanNgan,
    int SoNgayTrongKy,
    int TongPhien,
    decimal TongKwh,
    decimal TongDoanhThuThucNhan,
    decimal TongLoiNhuanGop,
    double PhienTrungBinhNgay,
    decimal KwhTrungBinhNgay,
    decimal DoanhThuTrungBinhNgay,
    decimal LoiNhuanTrungBinhNgay,
    double TyTrongKwhPhanTram,
    TrafficLevel MucLuuLuong);

public sealed record ChargingHeatmapCell(
    DayOfWeek Thu,
    int Gio,
    int SoPhien,
    decimal Kwh,
    int CuongDoPhanTram);

public sealed record ChargingChargerStat(
    int StationId,
    string TenTram,
    string Model,
    decimal? CongSuatDanhDinhKw,
    decimal DonGiaChiaSeApDung,
    int SoPhien,
    decimal TongKwh,
    double TyTrongKwhPhanTram,
    decimal KwhTrungBinhPhien,
    double TongGioSac,
    double ThoiLuongSacTrungBinhPhut,
    double ThoiGianCamChoTrungBinhPhut,
    double? CongSuatThucTeTrungBinhKw,
    double? HieuSuatCongSuatPhanTram,
    double TyLeSuDungThoiGianPhanTram,
    decimal DoanhThuThucNhan,
    decimal ChiPhiDien,
    decimal LoiNhuanGop,
    decimal LoiNhuanMoiGioSac);

public sealed record ChargingStationStat(
    int StationId,
    string TenTram,
    int? SoCongSac,
    int SoPhien,
    decimal TongKwh,
    double TyTrongKwhPhanTram,
    decimal KwhMoiNgay,
    decimal? KwhMoiCongNgay,
    decimal DoanhThuKhachTra,
    decimal DoanhThuThucNhan,
    decimal ChiPhiDien,
    decimal LoiNhuanGop,
    double BienLoiNhuanPhanTram);

public sealed record ChargingPeriodComparison(
    DateTime KyTruocTuNgay,
    DateTime KyTruocDenNgay,
    int PhienKyTruoc,
    decimal KwhKyTruoc,
    decimal DoanhThuThucNhanKyTruoc,
    decimal LoiNhuanGopKyTruoc,
    double? TangTruongPhienPhanTram,
    double? TangTruongKwhPhanTram,
    double? TangTruongDoanhThuPhanTram,
    double? TangTruongLoiNhuanPhanTram);

public sealed record ChargingPromoRecommendation(
    string Ma,
    PromoPriority MucDo,
    string TieuDe,
    string LyDo,
    string DeXuatHanhDong,
    string? UocTinhTacDong,
    bool DaCoKhungGio,
    string? GoiYTenKhungGio = null,
    TimeSpan? GoiYTuGio = null,
    TimeSpan? GoiYDenGio = null,
    decimal? GoiYDiemMoiKwh = null);

public sealed class ChargingStatsReport
{
    public DateTime TuNgay { get; init; }
    public DateTime DenNgay { get; init; }
    public int SoNgayTrongKy { get; init; }
    public ChargingProfitSetting CauHinh { get; init; } = ChargingProfitSetting.Default();

    /// <summary>Các mốc cấu hình chia sẻ &amp; giá điện đã thực sự áp dụng trong khoảng [TuNgay, DenNgay].</summary>
    public List<ChargingProfitSetting> MocApDungTrongKy { get; init; } = new();
    public int SoMocApDungTrongKy => MocApDungTrongKy.Count;

    // ---- KPI tổng quan ----
    public int TongPhien { get; init; }
    public int SoPhienThieuKwh { get; init; }
    public int SoPhienCoKwh => Math.Max(0, TongPhien - SoPhienThieuKwh);
    public decimal TongKwh { get; init; }
    public int SoPhienGiaoKhungGioMatTroi { get; init; }
    public decimal KwhSacUocTinhTrongKhungGioMatTroi { get; init; }
    public int SoPhienThieuThoiLuongTrongKhungGioMatTroi { get; init; }
    public double TyTrongPhienGiaoKhungGioMatTroi =>
        SoPhienCoKwh == 0 ? 0d : Math.Round(100d * SoPhienGiaoKhungGioMatTroi / SoPhienCoKwh, 1);
    public List<ChargingSolarWindowDailyStat> TheoNgayKhungGioMatTroi { get; init; } = new();
    public decimal TongDoanhThuKhachTra { get; init; }
    public decimal DoanhThuThucNhan { get; init; }
    public decimal TienPhatQuaGio { get; init; }

    // Tách chi tiết nguồn thu của mô hình Nhượng quyền Vin + Điện mặt trời
    public decimal DoanhThuChiaSeVin { get; init; }
    public decimal DoanhThuDienMatTroi { get; init; }
    public decimal KwhDienMatTroi { get; init; }
    public decimal KwhTruLon { get; init; }
    public decimal KwhTruNho { get; init; }

    public decimal TongChiPhiDien { get; init; }
    public decimal TongChiPhiKhac { get; init; }
    public decimal ChiPhiCoDinhPhanBo { get; init; }

    public decimal TongChiPhiTrucTiep => TongChiPhiDien + TongChiPhiKhac;
    public decimal LoiNhuanGop => DoanhThuThucNhan - TongChiPhiTrucTiep;
    public decimal LoiNhuanRong => LoiNhuanGop - ChiPhiCoDinhPhanBo;

    public double BienLoiNhuanGopPhanTram =>
        DoanhThuThucNhan <= 0 ? 0d : Math.Round((double)(100m * LoiNhuanGop / DoanhThuThucNhan), 1);

    public decimal LoiNhuanMoiKwh =>
        TongKwh <= 0 ? 0m : Math.Round(LoiNhuanGop / TongKwh, 0);

    public decimal DonGiaDienBinhQuan =>
        TongKwh <= 0 ? 0m : Math.Round(TongChiPhiDien / TongKwh, 0);

    public decimal KwhTrungBinhMoiPhien =>
        SoPhienCoKwh <= 0 ? 0m : Math.Round(TongKwh / SoPhienCoKwh, 2);

    public decimal KwhTrungBinhMoiNgay =>
        SoNgayTrongKy <= 0 ? 0m : Math.Round(TongKwh / SoNgayTrongKy, 1);

    public double TongGioSac { get; init; }
    public double ThoiLuongSacTrungBinhPhut { get; init; }
    public double ThoiGianCamChoTrungBinhPhut { get; init; }

    // ---- Xu hướng ----
    public ChargingPeriodComparison? SoSanhKyTruoc { get; init; }
    public double? XuHuongNuaSauPhanTram { get; init; }
    public string NhanXuHuong { get; init; } = "Chưa đủ dữ liệu";

    // ---- Điểm nhấn Cao điểm / Thấp điểm / Thứ trong tuần ----
    public string? KhungGioCaoDiemNhat { get; init; }
    public string? KhungGioThapDiemNhat { get; init; }
    public ChargingHourStat? GioLoiNhuanCaoNhat { get; init; }
    public ChargingWeekdayStat? ThuDongNhat { get; init; }
    public ChargingWeekdayStat? ThuThapNhat { get; init; }
    public double? ChenhLechCuoiTuanPhanTram { get; init; }

    // ---- Các bảng phân tích chi tiết ----
    public List<ChargingDayTrendStat> TheoNgay { get; init; } = new();
    public List<ChargingWeekTrendStat> TheoTuan { get; init; } = new();
    public List<ChargingEvnTierStat> TheoKhungGiaEvn { get; init; } = new();
    public List<ChargingHourStat> TheoGio { get; init; } = new();
    public List<ChargingWeekdayStat> TheoThuTrongTuan { get; init; } = new();
    public List<ChargingHeatmapCell> BanDoNhiet { get; init; } = new();
    public List<ChargingChargerStat> TheoTruSac { get; init; } = new();
    public List<ChargingStationStat> TheoTram { get; init; } = new();
    public List<ChargingPromoRecommendation> DeXuatKhuyenMai { get; init; } = new();
}

/// <summary>
/// Bộ máy phân tích xu hướng sạc, cao điểm / thấp điểm, ngày đông / ngày thấp trong tuần,
/// hiệu suất trụ sạc, lợi nhuận nhượng quyền VinFast/V-Green (theo công suất trụ + điện mặt trời theo khung giờ EVN)
/// và gợi ý khuyến mãi theo thời điểm.
/// </summary>
public static partial class ChargingStats
{
    /// <summary>Thứ tự ngày trong tuần theo chuẩn Việt Nam: Thứ 2 → Chủ nhật.</summary>
    public static readonly DayOfWeek[] WeekdaysOrder =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
    ];

    private const double MaxValidChargeHours = 24.0;
    private const double MaxValidIdleHours = 12.0;

    private sealed record SolarWindowPart(DateTime Ngay, TimeSpan TuGio, TimeSpan DenGio, decimal Kwh);

    private sealed class SolarWindowDailyAccumulator
    {
        public string TenTram { get; init; } = string.Empty;
        public TimeSpan TuGio { get; init; }
        public TimeSpan DenGio { get; init; }
        public int SoPhien { get; set; }
        public decimal KwhSacUocTinh { get; set; }
        public int SoPhienThieuThoiLuong { get; set; }
    }

    public static ChargingStatsReport Build(
        IEnumerable<ChargingStatRow> rows,
        DateTime tuNgay,
        DateTime denNgay,
        ChargingProfitSetting? setting = null,
        IEnumerable<ChargingStatRow>? previousRows = null,
        IReadOnlyList<PointRateRule>? activeRateRules = null) =>
        Build(rows, tuNgay, denNgay, setting == null ? null : [setting], previousRows, activeRateRules);

    public static ChargingStatsReport Build(
        IEnumerable<ChargingStatRow> rows,
        DateTime tuNgay,
        DateTime denNgay,
        IReadOnlyList<ChargingProfitSetting>? settings,
        IEnumerable<ChargingStatRow>? previousRows = null,
        IReadOnlyList<PointRateRule>? activeRateRules = null)
    {
        var schedules = (settings != null && settings.Count > 0)
            ? settings.OrderBy(s => s.ApDungTuNgay.Date).ThenBy(s => s.Id).ToList()
            : [ChargingProfitSetting.Default()];

        var from = tuNgay.Date;
        var to = denNgay.Date < from ? from : denNgay.Date;
        var totalDays = (int)(to - from).TotalDays + 1;

        // Mốc đại diện (hiệu lực tại ngày cuối kỳ) dùng để hiển thị mô tả & gợi ý khuyến mãi hiện hành
        var cfg = ChargingProfitSetting.ResolveForDate(schedules, to);

        // Xác định các mốc có hiệu lực trong khoảng [from, to]
        var appliedSchedules = new List<ChargingProfitSetting>();
        for (var i = 0; i < totalDays; i++)
        {
            var sc = ChargingProfitSetting.ResolveForDate(schedules, from.AddDays(i));
            if (appliedSchedules.Count == 0 || !ReferenceEquals(appliedSchedules[^1], sc))
                appliedSchedules.Add(sc);
        }

        var list = rows.Where(r => r.NgayGhiNhan >= from && r.NgayGhiNhan <= to).ToList();
        var computed = list.Select(r => EvaluateSession(r, ChargingProfitSetting.ResolveForDate(schedules, r.NgayGhiNhan))).ToList();
        var solarDaily = new Dictionary<(int StationId, DateTime Ngay), SolarWindowDailyAccumulator>();
        var solarSessionCount = 0;
        var solarUnknownDurationCount = 0;
        foreach (var session in computed)
        {
            if (session.Row.ThieuKwh) continue;

            var parts = GetSolarWindowParts(session.Row, schedules, from, to);
            if (parts.Count > 0)
            {
                solarSessionCount++;
                foreach (var part in parts)
                    AddSolarWindowPart(solarDaily, session.Row, part, part.Kwh, missingDuration: false);
                continue;
            }

            if (!HasValidChargeDuration(session.Row) &&
                FindSolarWindowAt(session.Row.BatDau, schedules) is { } solarWindow)
            {
                solarSessionCount++;
                solarUnknownDurationCount++;
                AddSolarWindowPart(solarDaily, session.Row, solarWindow, 0m, missingDuration: true);
            }
        }

        var solarDailyStats = solarDaily
            .Select(pair => new ChargingSolarWindowDailyStat(
                pair.Key.StationId,
                pair.Value.TenTram,
                pair.Key.Ngay,
                pair.Value.TuGio,
                pair.Value.DenGio,
                pair.Value.SoPhien,
                Math.Round(pair.Value.KwhSacUocTinh, 2),
                pair.Value.SoPhienThieuThoiLuong))
            .OrderBy(x => x.Ngay)
            .ThenBy(x => x.TenTram)
            .ToList();
        var solarWindowKwh = solarDailyStats.Sum(x => x.KwhSacUocTinh);

        var tongPhien = computed.Count;
        var soPhienThieuKwh = computed.Count(x => x.Row.ThieuKwh);
        var tongKwh = computed.Sum(x => x.Row.Kwh);
        var tongDoanhThuKhachTra = computed.Sum(x => x.DoanhThuKhachTra);
        var tienPhatQuaGio = computed.Sum(x => x.TienPhatQuaGio);
        var doanhThuChiaSeVin = computed.Sum(x => x.DoanhThuChiaSeVin);
        var doanhThuDienMatTroi = computed.Sum(x => x.DoanhThuDienMatTroi);
        var doanhThuThucNhan = computed.Sum(x => x.DoanhThuThucNhan);
        var kwhDienMatTroi = computed.Sum(x => x.KwhDienMatTroi);
        var kwhTruLon = computed.Where(x => x.LaTruLon).Sum(x => x.Row.Kwh);
        var kwhTruNho = computed.Where(x => !x.LaTruLon).Sum(x => x.Row.Kwh);

        var tongChiPhiDien = computed.Sum(x => x.ChiPhiDien);
        var tongChiPhiKhac = computed.Sum(x => x.ChiPhiKhac);
        var chiPhiCoDinhPhanBo = ChargingProfitSetting.ResolveFixedCostForRange(schedules, from, to);

        var validDurationSessions = computed.Where(x => x.ThoiLuongSacPhut > 0).ToList();
        var tongGioSac = Math.Round(validDurationSessions.Sum(x => x.ThoiLuongSacPhut) / 60.0, 2);
        var avgChargeMin = validDurationSessions.Count == 0
            ? 0d
            : Math.Round(validDurationSessions.Average(x => x.ThoiLuongSacPhut), 1);

        var validIdleSessions = computed.Where(x => x.CoThoiGianCamCho).ToList();
        var avgIdleMin = validIdleSessions.Count == 0
            ? 0d
            : Math.Round(validIdleSessions.Average(x => x.ThoiGianCamChoPhut), 1);

        // 1. Xu hướng theo ngày + đường trung bình trượt 7 ngày
        var byDay = computed.GroupBy(x => x.Row.NgayGhiNhan).ToDictionary(g => g.Key, g => g.ToList());
        var rawDays = new List<(DateTime Ngay, int SoPhien, decimal Kwh, decimal DtKhach, decimal DtThuc, decimal Dien, decimal Khac, decimal Lai, int ThieuKwh)>(totalDays);
        for (var i = 0; i < totalDays; i++)
        {
            var d = from.AddDays(i);
            if (byDay.TryGetValue(d, out var dayList))
            {
                var kwh = dayList.Sum(x => x.Row.Kwh);
                var dtKhach = dayList.Sum(x => x.DoanhThuKhachTra);
                var dtThuc = dayList.Sum(x => x.DoanhThuThucNhan);
                var dien = dayList.Sum(x => x.ChiPhiDien);
                var khac = dayList.Sum(x => x.ChiPhiKhac);
                rawDays.Add((d, dayList.Count, kwh, dtKhach, dtThuc, dien, khac, dtThuc - dien - khac, dayList.Count(x => x.Row.ThieuKwh)));
            }
            else
            {
                rawDays.Add((d, 0, 0m, 0m, 0m, 0m, 0m, 0m, 0));
            }
        }

        var theoNgay = new List<ChargingDayTrendStat>(totalDays);
        for (var i = 0; i < rawDays.Count; i++)
        {
            var winStart = Math.Max(0, i - 6);
            var winCount = i - winStart + 1;
            var ma7 = Math.Round(rawDays.Skip(winStart).Take(winCount).Sum(x => x.Kwh) / winCount, 1);
            var d = rawDays[i];
            theoNgay.Add(new ChargingDayTrendStat(d.Ngay, d.SoPhien, d.Kwh, d.DtKhach, d.DtThuc, d.Dien, d.Khac, d.Lai, ma7, d.ThieuKwh));
        }

        // 2. Xu hướng theo tuần (Thứ 2 → Chủ nhật)
        var theoTuan = theoNgay
            .GroupBy(d => StartOfWeekMonday(d.Ngay))
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var s = g.Min(x => x.Ngay);
                var e = g.Max(x => x.Ngay);
                return new ChargingWeekTrendStat(
                    s, e,
                    $"{s:dd/MM}–{e:dd/MM}",
                    g.Sum(x => x.SoPhien),
                    g.Sum(x => x.Kwh),
                    g.Sum(x => x.DoanhThuThucNhan),
                    g.Sum(x => x.LoiNhuanGop));
            })
            .ToList();

        // 3. Phân tích theo khung giờ điện (tách ĐMT Cao điểm / ĐMT Bình thường / Điện lưới EVN)
        var tierOrder = new[]
        {
            EvnTariffTier.DienMatTroiCaoDiem,
            EvnTariffTier.DienMatTroiBinhThuong,
            EvnTariffTier.ThapDiem,
            EvnTariffTier.BinhThuong,
            EvnTariffTier.CaoDiem,
        };
        var tierAcc = tierOrder.ToDictionary(t => t, _ => (Kwh: 0m, Dt: 0m, Dien: 0m, Khac: 0m));

        foreach (var s in computed)
        {
            foreach (var seg in s.TierSegments)
            {
                var cur = tierAcc[seg.Tier];
                tierAcc[seg.Tier] = (
                    cur.Kwh + seg.Kwh,
                    cur.Dt + seg.DoanhThuThucNhan,
                    cur.Dien + seg.ChiPhiDien,
                    cur.Khac + seg.ChiPhiKhac);
            }
        }

        var theoKhungGiaEvn = new List<ChargingEvnTierStat>();
        foreach (var tier in tierOrder)
        {
            var isSolarTier = tier is EvnTariffTier.DienMatTroiCaoDiem or EvnTariffTier.DienMatTroiBinhThuong;
            if (isSolarTier && !cfg.CoDienMatTroi && tierAcc[tier].Kwh <= 0)
                continue;

            var a = tierAcc[tier];
            var kwh = Math.Round(a.Kwh, 2);
            var dt = Math.Round(a.Dt, 0);
            var dien = Math.Round(a.Dien, 0);
            var khac = Math.Round(a.Khac, 0);
            var lai = dt - dien - khac;
            var pct = tongKwh <= 0 ? 0d : Math.Round((double)(100m * a.Kwh / tongKwh), 1);

            decimal appliedUnitPrice;
            if (cfg.CheDoTinh == ChargingProfitMode.NhuongQuyenVin)
            {
                // Với ĐMT: hiển thị đơn giá bán điện mặt trời theo khung EVN; với điện lưới: Vin hoàn điện (0đ chênh lệch)
                appliedUnitPrice = isSolarTier ? cfg.PriceForEvnTier(tier) : 0m;
            }
            else
            {
                appliedUnitPrice = isSolarTier ? cfg.GiaDienMatTroi : cfg.PriceForEvnTier(tier);
            }

            var laiMoiKwh = a.Kwh <= 0 ? 0m : Math.Round(lai / a.Kwh, 0);
            theoKhungGiaEvn.Add(new ChargingEvnTierStat(
                tier,
                ChargingProfitSetting.TierLabel(tier, cfg.CheDoTinh),
                ChargingProfitSetting.TierShortLabel(tier),
                kwh, pct, dt, dien, khac, lai, appliedUnitPrice, laiMoiKwh));
        }

        // 4. Phân tích 24 khung giờ (0h–23h)
        var hourPhien = new int[24];
        var hourKwh = new decimal[24];
        var hourDt = new decimal[24];
        var hourDien = new decimal[24];
        var hourKhac = new decimal[24];

        foreach (var s in computed)
        {
            hourPhien[s.Row.BatDau.Hour]++;
            foreach (var hSeg in s.HourSegments)
            {
                hourKwh[hSeg.Hour] += hSeg.Kwh;
                hourDt[hSeg.Hour] += hSeg.DoanhThuThucNhan;
                hourDien[hSeg.Hour] += hSeg.ChiPhiDien;
                hourKhac[hSeg.Hour] += hSeg.ChiPhiKhac;
            }
        }

        var avgHourKwh = tongKwh / 24m;
        var theoGio = new List<ChargingHourStat>(24);
        for (var h = 0; h < 24; h++)
        {
            var kwh = Math.Round(hourKwh[h], 2);
            var dt = Math.Round(hourDt[h], 0);
            var dien = Math.Round(hourDien[h], 0);
            var khac = Math.Round(hourKhac[h], 0);
            var lai = dt - dien - khac;
            var pct = tongKwh <= 0 ? 0d : Math.Round((double)(100m * hourKwh[h] / tongKwh), 1);
            var laiKwh = hourKwh[h] <= 0 ? 0m : Math.Round(lai / hourKwh[h], 0);

            var level = tongKwh <= 0
                ? TrafficLevel.BinhThuong
                : hourKwh[h] >= avgHourKwh * 1.35m ? TrafficLevel.CaoDiem
                : hourKwh[h] <= avgHourKwh * 0.65m ? TrafficLevel.ThapDiem
                : TrafficLevel.BinhThuong;

            var evnHour = ClassifyRepresentativeEvnHour(h);
            theoGio.Add(new ChargingHourStat(
                h, $"{h:00}h", hourPhien[h], kwh, pct, dt, dien, lai, laiKwh, level, evnHour));
        }

        var khungCaoDiem = FindPeakWindowLabel(theoGio, peak: true);
        var khungThapDiem = FindPeakWindowLabel(theoGio, peak: false);
        var gioLoiNhuanCaoNhat = theoGio.Where(h => h.Kwh > 0).OrderByDescending(h => h.LoiNhuanGop).FirstOrDefault();

        // 5. Thống kê theo Thứ trong tuần (Thứ 2 → Chủ nhật)
        var weekdayCountInPeriod = WeekdaysOrder.ToDictionary(d => d, _ => 0);
        for (var i = 0; i < totalDays; i++)
            weekdayCountInPeriod[from.AddDays(i).DayOfWeek]++;

        var byDow = computed.GroupBy(x => x.Row.NgayGhiNhan.DayOfWeek).ToDictionary(g => g.Key, g => g.ToList());
        var rawDow = new List<(DayOfWeek Dow, int Days, int Phien, decimal Kwh, decimal Dt, decimal Lai, decimal AvgKwh)>();
        foreach (var dow in WeekdaysOrder)
        {
            var days = weekdayCountInPeriod[dow];
            var items = byDow.GetValueOrDefault(dow) ?? [];
            var phien = items.Count;
            var kwh = items.Sum(x => x.Row.Kwh);
            var dt = items.Sum(x => x.DoanhThuThucNhan);
            var lai = items.Sum(x => x.LoiNhuanGop);
            var avgKwh = days > 0 ? kwh / days : 0m;
            rawDow.Add((dow, days, phien, kwh, dt, lai, avgKwh));
        }

        var activeDows = rawDow.Where(x => x.Days > 0).ToList();
        var overallAvgDowKwh = activeDows.Count == 0 ? 0m : activeDows.Average(x => x.AvgKwh);
        var theoThu = rawDow.Select(x =>
        {
            var level = overallAvgDowKwh <= 0 || x.Days == 0
                ? TrafficLevel.BinhThuong
                : x.AvgKwh >= overallAvgDowKwh * 1.15m ? TrafficLevel.CaoDiem
                : x.AvgKwh <= overallAvgDowKwh * 0.85m ? TrafficLevel.ThapDiem
                : TrafficLevel.BinhThuong;

            return new ChargingWeekdayStat(
                x.Dow,
                WeekdayLabel(x.Dow),
                WeekdayShortLabel(x.Dow),
                x.Days,
                x.Phien,
                Math.Round(x.Kwh, 2),
                Math.Round(x.Dt, 0),
                Math.Round(x.Lai, 0),
                x.Days > 0 ? Math.Round((double)x.Phien / x.Days, 1) : 0d,
                Math.Round(x.AvgKwh, 1),
                x.Days > 0 ? Math.Round(x.Dt / x.Days, 0) : 0m,
                x.Days > 0 ? Math.Round(x.Lai / x.Days, 0) : 0m,
                tongKwh <= 0 ? 0d : Math.Round((double)(100m * x.Kwh / tongKwh), 1),
                level);
        }).ToList();

        var thuWithData = theoThu.Where(x => x.SoNgayTrongKy > 0 && tongPhien > 0).ToList();
        var thuDongNhat = thuWithData.OrderByDescending(x => x.KwhTrungBinhNgay).ThenByDescending(x => x.PhienTrungBinhNgay).FirstOrDefault();
        var thuThapNhat = thuWithData.OrderBy(x => x.KwhTrungBinhNgay).ThenBy(x => x.PhienTrungBinhNgay).FirstOrDefault();

        var weekdayAvg = theoThu.Where(x => x.Thu is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && x.SoNgayTrongKy > 0).ToList();
        var weekendAvg = theoThu.Where(x => x.Thu is DayOfWeek.Saturday or DayOfWeek.Sunday && x.SoNgayTrongKy > 0).ToList();
        double? chenhLechCuoiTuan = null;
        if (weekdayAvg.Count > 0 && weekendAvg.Count > 0)
        {
            var avgWd = weekdayAvg.Average(x => x.KwhTrungBinhNgay);
            var avgWe = weekendAvg.Average(x => x.KwhTrungBinhNgay);
            if (avgWd > 0)
                chenhLechCuoiTuan = Math.Round((double)(100m * (avgWe - avgWd) / avgWd), 1);
        }

        // 6. Bản đồ nhiệt 7 × 24 (Thứ × Giờ)
        var heatKwh = new decimal[7, 24];
        var heatPhien = new int[7, 24];
        foreach (var s in computed)
        {
            var rIdx = WeekdayIndex(s.Row.BatDau.DayOfWeek);
            var cIdx = s.Row.BatDau.Hour;
            heatPhien[rIdx, cIdx]++;
            heatKwh[rIdx, cIdx] += s.Row.Kwh;
        }
        var maxHeat = 0m;
        for (var r = 0; r < 7; r++)
            for (var c = 0; c < 24; c++)
                if (heatKwh[r, c] > maxHeat) maxHeat = heatKwh[r, c];

        var banDoNhiet = new List<ChargingHeatmapCell>(7 * 24);
        for (var r = 0; r < 7; r++)
        {
            for (var c = 0; c < 24; c++)
            {
                var intensity = maxHeat <= 0 ? 0 : (int)Math.Round(100m * heatKwh[r, c] / maxHeat);
                banDoNhiet.Add(new ChargingHeatmapCell(
                    WeekdaysOrder[r], c, heatPhien[r, c], Math.Round(heatKwh[r, c], 1), intensity));
            }
        }

        // 7. Hiệu suất theo Model trụ sạc
        var periodHours = totalDays * 24.0;
        var theoTru = computed
            .GroupBy(x => new { x.Row.StationId, x.Row.TenTram, Model = string.IsNullOrWhiteSpace(x.Row.Model) ? "(Chưa rõ model)" : x.Row.Model!.Trim() })
            .Select(g =>
            {
                var kwh = g.Sum(x => x.Row.Kwh);
                var count = g.Count();
                var countWithKwh = g.Count(x => !x.Row.ThieuKwh);
                var dt = Math.Round(g.Sum(x => x.DoanhThuThucNhan), 0);
                var dien = Math.Round(g.Sum(x => x.ChiPhiDien), 0);
                var lai = Math.Round(g.Sum(x => x.LoiNhuanGop), 0);
                var pct = tongKwh <= 0 ? 0d : Math.Round((double)(100m * kwh / tongKwh), 1);

                var durList = g.Where(x => x.ThoiLuongSacPhut > 0).ToList();
                var totalChargeMin = durList.Sum(x => x.ThoiLuongSacPhut);
                var totalChargeHrs = totalChargeMin / 60.0;
                var avgDurMin = durList.Count == 0 ? 0d : Math.Round(totalChargeMin / durList.Count, 1);

                var idleList = g.Where(x => x.CoThoiGianCamCho).ToList();
                var avgIdle = idleList.Count == 0 ? 0d : Math.Round(idleList.Average(x => x.ThoiGianCamChoPhut), 1);

                var durKwh = durList.Sum(x => x.Row.Kwh);
                double? actualKw = totalChargeHrs > 0.01 ? Math.Round((double)durKwh / totalChargeHrs, 1) : null;
                var ratedKw = ParseRatedPowerKw(g.Key.Model);
                var sumShareVin = g.Sum(x => x.DoanhThuChiaSeVin);
                var franchiseRate = sumShareVin > 0 && kwh > 0
                    ? Math.Round(sumShareVin / kwh, 0)
                    : (cfg.CheDoTinh == ChargingProfitMode.NhuongQuyenVin ? cfg.FranchiseRateForPower(ratedKw) : 0m);
                double? powerEff = actualKw != null && ratedKw is > 0
                    ? Math.Round(100.0 * actualKw.Value / (double)ratedKw.Value, 1)
                    : null;

                var utilPct = periodHours <= 0 ? 0d : Math.Round(Math.Min(100.0, 100.0 * totalChargeHrs / periodHours), 1);
                var profitPerHr = totalChargeHrs > 0.05 ? Math.Round(lai / (decimal)totalChargeHrs, 0) : 0m;

                return new ChargingChargerStat(
                    g.Key.StationId,
                    g.Key.TenTram,
                    g.Key.Model,
                    ratedKw,
                    franchiseRate,
                    count,
                    Math.Round(kwh, 2),
                    pct,
                    countWithKwh == 0 ? 0m : Math.Round(kwh / countWithKwh, 2),
                    Math.Round(totalChargeHrs, 1),
                    avgDurMin,
                    avgIdle,
                    actualKw,
                    powerEff,
                    utilPct,
                    dt,
                    dien,
                    lai,
                    profitPerHr);
            })
            .OrderByDescending(x => x.TongKwh)
            .ThenByDescending(x => x.SoPhien)
            .ToList();

        // 8. Tổng hợp theo Trạm
        var theoTram = computed
            .GroupBy(x => new { x.Row.StationId, x.Row.TenTram, x.Row.StationSoCongSac })
            .Select(g =>
            {
                var kwh = g.Sum(x => x.Row.Kwh);
                var dtKhach = Math.Round(g.Sum(x => x.DoanhThuKhachTra), 0);
                var dtThuc = Math.Round(g.Sum(x => x.DoanhThuThucNhan), 0);
                var dien = Math.Round(g.Sum(x => x.ChiPhiDien), 0);
                var lai = Math.Round(g.Sum(x => x.LoiNhuanGop), 0);
                var kwhPerDay = Math.Round(kwh / totalDays, 1);
                decimal? kwhPerPortDay = g.Key.StationSoCongSac is > 0
                    ? Math.Round(kwhPerDay / g.Key.StationSoCongSac.Value, 1)
                    : null;
                var margin = dtThuc <= 0 ? 0d : Math.Round((double)(100m * lai / dtThuc), 1);
                var pct = tongKwh <= 0 ? 0d : Math.Round((double)(100m * kwh / tongKwh), 1);
                return new ChargingStationStat(
                    g.Key.StationId, g.Key.TenTram, g.Key.StationSoCongSac,
                    g.Count(), Math.Round(kwh, 2), pct, kwhPerDay, kwhPerPortDay,
                    dtKhach, dtThuc, dien, lai, margin);
            })
            .OrderByDescending(x => x.TongKwh)
            .ToList();

        // 9. So sánh kỳ trước & Xu hướng nội kỳ
        ChargingPeriodComparison? soSanh = null;
        if (previousRows != null)
        {
            var prevTo = from.AddDays(-1);
            var prevFrom = prevTo.AddDays(-(totalDays - 1));
            var prevComputed = previousRows
                .Where(r => r.NgayGhiNhan >= prevFrom && r.NgayGhiNhan <= prevTo)
                .Select(r => EvaluateSession(r, ChargingProfitSetting.ResolveForDate(schedules, r.NgayGhiNhan)))
                .ToList();

            var pPhien = prevComputed.Count;
            var pKwh = prevComputed.Sum(x => x.Row.Kwh);
            var pDt = prevComputed.Sum(x => x.DoanhThuThucNhan);
            var pLai = prevComputed.Sum(x => x.LoiNhuanGop);

            soSanh = new ChargingPeriodComparison(
                prevFrom, prevTo, pPhien, Math.Round(pKwh, 2), Math.Round(pDt, 0), Math.Round(pLai, 0),
                GrowthPct(tongPhien, pPhien),
                GrowthPct(tongKwh, pKwh),
                GrowthPct(doanhThuThucNhan, pDt),
                GrowthPct(doanhThuThucNhan - tongChiPhiDien - tongChiPhiKhac, pLai));
        }

        double? xuHuongNuaSau = null;
        var nhanXuHuong = "Chưa đủ dữ liệu";
        if (totalDays >= 4 && tongKwh > 0)
        {
            var mid = totalDays / 2;
            var firstHalfAvg = theoNgay.Take(mid).Average(d => d.Kwh);
            var secondHalfAvg = theoNgay.Skip(mid).Average(d => d.Kwh);
            if (firstHalfAvg > 0)
            {
                xuHuongNuaSau = Math.Round((double)(100m * (secondHalfAvg - firstHalfAvg) / firstHalfAvg), 1);
                nhanXuHuong = xuHuongNuaSau switch
                {
                    >= 10d => $"Tăng trưởng mạnh (+{xuHuongNuaSau:0.#}%)",
                    >= 3d => $"Xu hướng tăng (+{xuHuongNuaSau:0.#}%)",
                    <= -10d => $"Giảm đáng kể ({xuHuongNuaSau:0.#}%)",
                    <= -3d => $"Xu hướng giảm ({xuHuongNuaSau:0.#}%)",
                    _ => $"Ổn định ({xuHuongNuaSau:+0.#;-0.#;0}%)",
                };
            }
            else if (secondHalfAvg > 0)
            {
                nhanXuHuong = "Mới phát sinh dữ liệu gần đây";
            }
        }
        else if (tongPhien > 0)
        {
            nhanXuHuong = "Kỳ ngắn (chọn ≥ 7 ngày để xem xu hướng)";
        }

        // 10. Tự động đề xuất chương trình khuyến mãi bám đúng mô hình lợi nhuận đang chọn
        var deXuat = BuildPromoRecommendations(
            tongPhien, tongKwh, kwhTruLon, kwhTruNho, cfg, theoKhungGiaEvn, theoGio, theoThu, theoTru,
            activeRateRules ?? Array.Empty<PointRateRule>());

        return new ChargingStatsReport
        {
            TuNgay = from,
            DenNgay = to,
            SoNgayTrongKy = totalDays,
            CauHinh = cfg,
            MocApDungTrongKy = appliedSchedules,
            TongPhien = tongPhien,
            SoPhienThieuKwh = soPhienThieuKwh,
            TongKwh = Math.Round(tongKwh, 2),
            SoPhienGiaoKhungGioMatTroi = solarSessionCount,
            KwhSacUocTinhTrongKhungGioMatTroi = Math.Round(solarWindowKwh, 2),
            SoPhienThieuThoiLuongTrongKhungGioMatTroi = solarUnknownDurationCount,
            TheoNgayKhungGioMatTroi = solarDailyStats,
            TongDoanhThuKhachTra = Math.Round(tongDoanhThuKhachTra, 0),
            DoanhThuThucNhan = Math.Round(doanhThuThucNhan, 0),
            TienPhatQuaGio = Math.Round(tienPhatQuaGio, 0),
            DoanhThuChiaSeVin = Math.Round(doanhThuChiaSeVin, 0),
            DoanhThuDienMatTroi = Math.Round(doanhThuDienMatTroi, 0),
            KwhDienMatTroi = Math.Round(kwhDienMatTroi, 2),
            KwhTruLon = Math.Round(kwhTruLon, 2),
            KwhTruNho = Math.Round(kwhTruNho, 2),
            TongChiPhiDien = Math.Round(tongChiPhiDien, 0),
            TongChiPhiKhac = Math.Round(tongChiPhiKhac, 0),
            ChiPhiCoDinhPhanBo = chiPhiCoDinhPhanBo,
            TongGioSac = tongGioSac,
            ThoiLuongSacTrungBinhPhut = avgChargeMin,
            ThoiGianCamChoTrungBinhPhut = avgIdleMin,
            SoSanhKyTruoc = soSanh,
            XuHuongNuaSauPhanTram = xuHuongNuaSau,
            NhanXuHuong = nhanXuHuong,
            KhungGioCaoDiemNhat = khungCaoDiem,
            KhungGioThapDiemNhat = khungThapDiem,
            GioLoiNhuanCaoNhat = gioLoiNhuanCaoNhat,
            ThuDongNhat = thuDongNhat,
            ThuThapNhat = thuThapNhat,
            ChenhLechCuoiTuanPhanTram = chenhLechCuoiTuan,
            TheoNgay = theoNgay,
            TheoTuan = theoTuan,
            TheoKhungGiaEvn = theoKhungGiaEvn,
            TheoGio = theoGio,
            TheoThuTrongTuan = theoThu,
            BanDoNhiet = banDoNhiet,
            TheoTruSac = theoTru,
            TheoTram = theoTram,
            DeXuatKhuyenMai = deXuat,
        };
    }

    private static List<SolarWindowPart> GetSolarWindowParts(
        ChargingStatRow row,
        IReadOnlyList<ChargingProfitSetting> schedules,
        DateTime from,
        DateTime to)
    {
        if (!HasValidChargeDuration(row))
            return [];

        var chargeEnd = row.Dung ?? row.KetThuc!.Value;
        var durationMinutes = (chargeEnd - row.BatDau).TotalMinutes;
        var parts = new List<SolarWindowPart>();

        var reportStart = from.Date;
        var reportEnd = to.Date.AddDays(1);
        for (var windowDay = row.BatDau.Date.AddDays(-1);
             windowDay <= chargeEnd.Date && windowDay < reportEnd;
             windowDay = windowDay.AddDays(1))
        {
            var setting = ChargingProfitSetting.ResolveForDate(schedules, windowDay);
            if (setting.MatTroiTuGio == setting.MatTroiDenGio) continue;

            var windowStart = windowDay.Add(setting.MatTroiTuGio);
            var windowEnd = windowDay.Add(setting.MatTroiDenGio);
            if (setting.MatTroiDenGio <= setting.MatTroiTuGio)
                windowEnd = windowEnd.AddDays(1);

            var overlapStart = row.BatDau > windowStart ? row.BatDau : windowStart;
            if (overlapStart < reportStart) overlapStart = reportStart;
            var overlapEnd = chargeEnd < windowEnd ? chargeEnd : windowEnd;
            if (overlapEnd > reportEnd) overlapEnd = reportEnd;
            while (overlapEnd > overlapStart)
            {
                var dayEnd = overlapStart.Date.AddDays(1);
                var partEnd = overlapEnd < dayEnd ? overlapEnd : dayEnd;
                var overlapMinutes = (partEnd - overlapStart).TotalMinutes;
                var estimatedKwh = Math.Max(0m, row.Kwh) * (decimal)(overlapMinutes / durationMinutes);
                parts.Add(new SolarWindowPart(overlapStart.Date, setting.MatTroiTuGio, setting.MatTroiDenGio, estimatedKwh));
                overlapStart = partEnd;
            }
        }

        return parts;
    }

    private static SolarWindowPart? FindSolarWindowAt(DateTime time, IReadOnlyList<ChargingProfitSetting> schedules)
    {
        for (var windowDay = time.Date.AddDays(-1); windowDay <= time.Date; windowDay = windowDay.AddDays(1))
        {
            var setting = ChargingProfitSetting.ResolveForDate(schedules, windowDay);
            if (IsWithinSolarWindow(time, windowDay, setting.MatTroiTuGio, setting.MatTroiDenGio))
                return new SolarWindowPart(time.Date, setting.MatTroiTuGio, setting.MatTroiDenGio, 0m);
        }

        return null;
    }

    private static bool HasValidChargeDuration(ChargingStatRow row)
    {
        var chargeEnd = row.Dung ?? row.KetThuc;
        if (chargeEnd == null || chargeEnd <= row.BatDau) return false;
        var minutes = (chargeEnd.Value - row.BatDau).TotalMinutes;
        return minutes > 0 && minutes <= MaxValidChargeHours * 60.0;
    }

    private static bool IsWithinSolarWindow(DateTime time, DateTime windowDay, TimeSpan start, TimeSpan end)
    {
        if (start == end) return false;
        var windowStart = windowDay.Add(start);
        var windowEnd = windowDay.Add(end);
        if (end <= start) windowEnd = windowEnd.AddDays(1);
        return time >= windowStart && time < windowEnd;
    }

    private static void AddSolarWindowPart(
        Dictionary<(int StationId, DateTime Ngay), SolarWindowDailyAccumulator> daily,
        ChargingStatRow row,
        SolarWindowPart part,
        decimal kwh,
        bool missingDuration)
    {
        var key = (row.StationId, part.Ngay);
        if (!daily.TryGetValue(key, out var aggregate))
        {
            aggregate = new SolarWindowDailyAccumulator
            {
                TenTram = row.TenTram,
                TuGio = part.TuGio,
                DenGio = part.DenGio,
            };
            daily.Add(key, aggregate);
        }

        aggregate.SoPhien++;
        aggregate.KwhSacUocTinh += kwh;
        if (missingDuration) aggregate.SoPhienThieuThoiLuong++;
    }

    /// <summary>Đọc công suất danh định (kW) từ chuỗi Model trụ sạc (VD SC_120kW_L_SAS → 120, AC_7.4kW → 7.4).</summary>
    public static decimal? ParseRatedPowerKw(string? model)
    {
        if (string.IsNullOrWhiteSpace(model)) return null;
        var m = KwPattern().Match(model);
        if (!m.Success) return null;
        var raw = m.Groups[1].Value.Replace(',', '.');
        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var kw) && kw > 0 && kw <= 1000
            ? kw
            : null;
    }

    public static string WeekdayLabel(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "Thứ 2",
        DayOfWeek.Tuesday => "Thứ 3",
        DayOfWeek.Wednesday => "Thứ 4",
        DayOfWeek.Thursday => "Thứ 5",
        DayOfWeek.Friday => "Thứ 6",
        DayOfWeek.Saturday => "Thứ 7",
        DayOfWeek.Sunday => "Chủ nhật",
        _ => d.ToString(),
    };

    public static string WeekdayShortLabel(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => "T2",
        DayOfWeek.Tuesday => "T3",
        DayOfWeek.Wednesday => "T4",
        DayOfWeek.Thursday => "T5",
        DayOfWeek.Friday => "T6",
        DayOfWeek.Saturday => "T7",
        DayOfWeek.Sunday => "CN",
        _ => d.ToString(),
    };

    public static string FormatMoney(decimal amount) => $"{amount:N0} đ";

    public static string FormatMinutes(double minutes)
    {
        if (minutes <= 0) return "0 phút";
        var total = (int)Math.Round(minutes);
        var h = total / 60;
        var m = total % 60;
        if (h == 0) return $"{m} phút";
        return m == 0 ? $"{h} giờ" : $"{h}g {m:00}p";
    }

    // ==================== Đánh giá chi tiết từng phiên sạc ====================

    private readonly record struct TierSlice(EvnTariffTier Tier, decimal Kwh, decimal DoanhThuThucNhan, decimal ChiPhiDien, decimal ChiPhiKhac);
    private readonly record struct HourSlice(int Hour, decimal Kwh, decimal DoanhThuThucNhan, decimal ChiPhiDien, decimal ChiPhiKhac);

    private sealed class EvaluatedSession
    {
        public ChargingStatRow Row { get; init; } = null!;
        public bool LaTruLon { get; init; }
        public decimal DoanhThuKhachTra { get; init; }
        public decimal DoanhThuChiaSeVin { get; init; }
        public decimal DoanhThuDienMatTroi { get; init; }
        public decimal DoanhThuThucNhan { get; init; }
        public decimal TienPhatQuaGio { get; init; }
        public decimal KwhDienMatTroi { get; init; }
        public decimal ChiPhiDien { get; init; }
        public decimal ChiPhiKhac { get; init; }
        public decimal LoiNhuanGop => DoanhThuThucNhan - ChiPhiDien - ChiPhiKhac;
        public double ThoiLuongSacPhut { get; init; }
        public bool CoThoiGianCamCho { get; init; }
        public double ThoiGianCamChoPhut { get; init; }
        public List<TierSlice> TierSegments { get; init; } = new();
        public List<HourSlice> HourSegments { get; init; } = new();
    }

    private static EvaluatedSession EvaluateSession(ChargingStatRow row, ChargingProfitSetting cfg)
    {
        var kwh = Math.Max(0m, row.Kwh);
        var unitSell = row.StationDonGiaKwh is > 0 ? row.StationDonGiaKwh.Value : cfg.DonGiaBanMacDinh;
        var dtKhach = row.TongTien is >= 0 ? row.TongTien.Value : Math.Round(kwh * unitSell, 0);

        var ratedKw = ParseRatedPowerKw(row.Model);
        var laTruLon = ratedKw is not null && ratedKw.Value >= cfg.NguongCongSuatTruLonKw;
        var franchiseRate = cfg.FranchiseRateForPower(ratedKw);
        var selfOperatedShare = Math.Clamp(cfg.TyLeChiaSeDoanhThu, 0m, 100m) / 100m;
        var selfOperatedTotalRev = row.ThieuKwh ? 0m : dtKhach * selfOperatedShare;
        var tienPhatQuaGio = row.TienPhatQuaGio + (row.ThieuKwh ? dtKhach : 0m);
        var doanhThuKhachTra = (row.ThieuKwh ? 0m : dtKhach) + tienPhatQuaGio;
        var chiPhiKhacTotal = kwh * cfg.ChiPhiKhacMoiKwh;

        var stopCharge = row.Dung ?? row.KetThuc;
        var chargeMinutes = 0d;
        if (stopCharge != null && stopCharge.Value > row.BatDau)
        {
            var diff = (stopCharge.Value - row.BatDau).TotalMinutes;
            if (diff > 0 && diff <= MaxValidChargeHours * 60.0)
                chargeMinutes = diff;
        }

        var hasIdle = false;
        var idleMinutes = 0d;
        if (row.Dung != null && row.KetThuc != null && row.KetThuc.Value >= row.Dung.Value)
        {
            var diffIdle = (row.KetThuc.Value - row.Dung.Value).TotalMinutes;
            if (diffIdle <= MaxValidIdleHours * 60.0)
            {
                hasIdle = true;
                idleMinutes = diffIdle;
            }
        }

        var tierSlices = new List<TierSlice>(4);
        var hourSlices = new List<HourSlice>(4);
        decimal totalShareVin = 0m;
        decimal totalSolarRev = 0m;
        decimal totalSolarKwh = 0m;
        decimal totalRev = 0m;
        decimal totalElecCost = 0m;

        if (chargeMinutes <= 0 || stopCharge == null)
        {
            AddTimeSlice(
                row.BatDau, 1m, kwh, franchiseRate, selfOperatedTotalRev, chiPhiKhacTotal, cfg,
                tierSlices, hourSlices, ref totalShareVin, ref totalSolarRev, ref totalSolarKwh, ref totalRev, ref totalElecCost);
        }
        else
        {
            var cursor = row.BatDau;
            var end = row.BatDau.AddMinutes(chargeMinutes);
            var totalSeconds = (decimal)(end - cursor).TotalSeconds;
            if (totalSeconds <= 0)
            {
                AddTimeSlice(
                    row.BatDau, 1m, kwh, franchiseRate, selfOperatedTotalRev, chiPhiKhacTotal, cfg,
                    tierSlices, hourSlices, ref totalShareVin, ref totalSolarRev, ref totalSolarKwh, ref totalRev, ref totalElecCost);
            }
            else
            {
                while (cursor < end)
                {
                    var next = NextBoundary(cursor, end, cfg);
                    var frac = (decimal)(next - cursor).TotalSeconds / totalSeconds;
                    AddTimeSlice(
                        cursor, frac, kwh, franchiseRate, selfOperatedTotalRev, chiPhiKhacTotal, cfg,
                        tierSlices, hourSlices, ref totalShareVin, ref totalSolarRev, ref totalSolarKwh, ref totalRev, ref totalElecCost);
                    cursor = next;
                }
            }
        }

        return new EvaluatedSession
        {
            Row = row,
            LaTruLon = laTruLon,
            DoanhThuKhachTra = doanhThuKhachTra,
            DoanhThuChiaSeVin = totalShareVin,
            DoanhThuDienMatTroi = totalSolarRev,
            DoanhThuThucNhan = totalRev + tienPhatQuaGio,
            TienPhatQuaGio = tienPhatQuaGio,
            KwhDienMatTroi = totalSolarKwh,
            ChiPhiDien = totalElecCost,
            ChiPhiKhac = chiPhiKhacTotal,
            ThoiLuongSacPhut = chargeMinutes,
            CoThoiGianCamCho = hasIdle,
            ThoiGianCamChoPhut = idleMinutes,
            TierSegments = tierSlices,
            HourSegments = hourSlices,
        };
    }

    private static void AddTimeSlice(
        DateTime at,
        decimal fraction,
        decimal sessionKwh,
        decimal franchiseRate,
        decimal selfOperatedTotalRev,
        decimal sessionOtherCost,
        ChargingProfitSetting cfg,
        List<TierSlice> tierSlices,
        List<HourSlice> hourSlices,
        ref decimal totalShareVin,
        ref decimal totalSolarRev,
        ref decimal totalSolarKwh,
        ref decimal totalRev,
        ref decimal totalElecCost)
    {
        var segKwh = sessionKwh * fraction;
        var segOther = sessionOtherCost * fraction;
        var evnTier = ChargingProfitSetting.ClassifyEvnTier(at);
        var inSolar = cfg.IsInSolarWindow(at.TimeOfDay);
        var solarTier = evnTier == EvnTariffTier.CaoDiem
            ? EvnTariffTier.DienMatTroiCaoDiem
            : EvnTariffTier.DienMatTroiBinhThuong;

        decimal segRev;
        decimal segElecCost;

        if (cfg.CheDoTinh == ChargingProfitMode.NhuongQuyenVin)
        {
            // Nhượng quyền Vin:
            // - Mọi kWh đều hưởng phí chia sẻ theo công suất trụ (850đ trụ ≥120kW, 750đ trụ ≤60kW)
            // - Điện lưới EVN: Vin hoàn 100% hóa đơn EVN (chi phí điện ròng = 0)
            // - Điện mặt trời bán cho Vin trong khung nắng: thu theo giá EVN khung giờ đó (Cao điểm / Bình thường), trừ giá vốn ĐMT
            var shareRev = segKwh * franchiseRate;
            totalShareVin += shareRev;

            if (inSolar)
            {
                var solarRatio = Math.Clamp(cfg.TyLeDienMatTroiPhanTram, 0m, 100m) / 100m;
                var gridRatio = 1m - solarRatio;

                var sKwh = segKwh * solarRatio;
                var sSellRev = sKwh * cfg.PriceForEvnTier(evnTier);
                var sShareRev = shareRev * solarRatio;
                var sCost = sKwh * cfg.GiaDienMatTroi;
                tierSlices.Add(new TierSlice(solarTier, sKwh, sShareRev + sSellRev, sCost, segOther * solarRatio));

                totalSolarKwh += sKwh;
                totalSolarRev += sSellRev;

                if (gridRatio > 0)
                {
                    var gKwh = segKwh * gridRatio;
                    tierSlices.Add(new TierSlice(evnTier, gKwh, shareRev * gridRatio, 0m, segOther * gridRatio));
                }

                segRev = shareRev + sSellRev;
                segElecCost = sCost;
            }
            else
            {
                tierSlices.Add(new TierSlice(evnTier, segKwh, shareRev, 0m, segOther));
                segRev = shareRev;
                segElecCost = 0m;
            }
        }
        else
        {
            // Chế độ trạm tự doanh: Doanh thu bán điện (× % chia sẻ) − Chi phí điện EVN 3 khung giờ / ĐMT
            segRev = selfOperatedTotalRev * fraction;
            var evnPrice = cfg.PriceForEvnTier(evnTier);

            if (inSolar)
            {
                var solarRatio = Math.Clamp(cfg.TyLeDienMatTroiPhanTram, 0m, 100m) / 100m;
                var gridRatio = 1m - solarRatio;

                var sKwh = segKwh * solarRatio;
                var sCost = sKwh * cfg.GiaDienMatTroi;
                tierSlices.Add(new TierSlice(solarTier, sKwh, segRev * solarRatio, sCost, segOther * solarRatio));
                totalSolarKwh += sKwh;

                var gKwh = segKwh * gridRatio;
                var gCost = gKwh * evnPrice;
                if (gridRatio > 0)
                    tierSlices.Add(new TierSlice(evnTier, gKwh, segRev * gridRatio, gCost, segOther * gridRatio));

                segElecCost = sCost + gCost;
            }
            else
            {
                segElecCost = segKwh * evnPrice;
                tierSlices.Add(new TierSlice(evnTier, segKwh, segRev, segElecCost, segOther));
            }
        }

        totalRev += segRev;
        totalElecCost += segElecCost;
        hourSlices.Add(new HourSlice(at.Hour, segKwh, segRev, segElecCost, segOther));
    }

    private static DateTime NextBoundary(DateTime cursor, DateTime end, ChargingProfitSetting cfg)
    {
        var minuteInDay = cursor.Hour * 60 + cursor.Minute;
        var nextHalfHourMin = ((minuteInDay / 30) + 1) * 30;
        var candidate = cursor.Date.AddMinutes(nextHalfHourMin);
        if (candidate <= cursor) candidate = cursor.AddMinutes(30);

        if (cfg.CoDienMatTroi)
        {
            var s1 = cursor.Date.Add(cfg.MatTroiTuGio);
            var s2 = cursor.Date.Add(cfg.MatTroiDenGio);
            if (s1 > cursor && s1 < candidate) candidate = s1;
            if (s2 > cursor && s2 < candidate) candidate = s2;
        }

        return candidate < end ? candidate : end;
    }

    private static EvnTariffTier ClassifyRepresentativeEvnHour(int hour)
    {
        if (hour >= 22 || hour < 4) return EvnTariffTier.ThapDiem;
        if (hour is 10 or 17 or 18 or 19) return EvnTariffTier.CaoDiem;
        return EvnTariffTier.BinhThuong;
    }

    private static string? FindPeakWindowLabel(List<ChargingHourStat> hours, bool peak)
    {
        if (hours.All(h => h.Kwh <= 0)) return null;
        int bestStart = 0;
        decimal bestVal = peak ? -1m : decimal.MaxValue;
        for (var h = 0; h < 24; h++)
        {
            var sum = hours[h].Kwh + hours[(h + 1) % 24].Kwh + hours[(h + 2) % 24].Kwh;
            if (peak ? sum > bestVal : sum < bestVal)
            {
                bestVal = sum;
                bestStart = h;
            }
        }
        var endHour = (bestStart + 3) % 24;
        return $"{bestStart:00}:00 – {endHour:00}:00";
    }

    private static List<ChargingPromoRecommendation> BuildPromoRecommendations(
        int tongPhien,
        decimal tongKwh,
        decimal kwhTruLon,
        decimal kwhTruNho,
        ChargingProfitSetting cfg,
        List<ChargingEvnTierStat> evnTiers,
        List<ChargingHourStat> hours,
        List<ChargingWeekdayStat> weekdays,
        List<ChargingChargerStat> chargers,
        IReadOnlyList<PointRateRule> activeRules)
    {
        var recs = new List<ChargingPromoRecommendation>();
        if (tongPhien == 0 || tongKwh <= 0)
        {
            recs.Add(new ChargingPromoRecommendation(
                "no-data", PromoPriority.ThongTin,
                "Chưa có dữ liệu phiên sạc trong kỳ lọc",
                "Hãy nhập file Excel phiên sạc hoặc mở rộng khoảng ngày để hệ thống phân tích xu hướng và gợi ý khuyến mãi.",
                "Vào mục Nhập Excel để tải file phiên sạc mới nhất.",
                null, false));
            return recs;
        }

        var enabledRules = activeRules.Where(r => r.DangBat).ToList();

        if (cfg.CheDoTinh == ChargingProfitMode.NhuongQuyenVin)
        {
            // 1. Giờ vàng điện mặt trời cao điểm 09:30–11:30 (T2–T7): bán ĐMT cho Vin giá cao điểm EVN!
            if (cfg.CoDienMatTroi && cfg.TyLeDienMatTroiPhanTram > 0)
            {
                var solarPeakKwh = hours.Where(h => h.Gio is 9 or 10 or 11).Sum(h => h.Kwh);
                var solarPeakShare = Math.Round((double)(100m * solarPeakKwh / tongKwh), 1);
                var hasSolarPeakRule = enabledRules.Any(r => r.DiemMoiKwh >= 1.5m && r.TuGio.Hours <= 10 && r.DenGio.Hours >= 11);
                var solarRatio = Math.Clamp(cfg.TyLeDienMatTroiPhanTram, 0m, 100m) / 100m;
                var extraPerKwh = Math.Round((cfg.GiaDienCaoDiem - cfg.GiaDienMatTroi) * solarRatio, 0);
                var shiftKwh = Math.Round(tongKwh * 0.10m, 0);

                recs.Add(new ChargingPromoRecommendation(
                    "solar-peak-morning",
                    PromoPriority.Cao,
                    "Giờ vàng siêu lợi nhuận: Cao điểm nắng sáng (09:30 – 11:30 T2–T7)",
                    $"Khung 09h–12h hiện chiếm {solarPeakShare:0.#}% sản lượng ({solarPeakKwh:N1} kWh). Khi có điện mặt trời ({cfg.TyLeDienMatTroiPhanTram:0.#}% tải), mỗi kWh sạc giờ cao điểm sáng bán thêm được giá cao điểm EVN ({cfg.GiaDienCaoDiem:N0} đ/kWh) cộng phí chia sẻ Vin ({cfg.TienChiaSeTruNho:N0}–{cfg.TienChiaSeTruLon:N0} đ/kWh).",
                    "Tặng ×2 điểm tích lũy khung 09:30–11:30 (hoặc tặng nước/rửa xe ưu đãi) để kéo xe dịch vụ, xe cá nhân vào sạc đúng khung giờ nắng cao điểm.",
                    $"Mỗi kWh kéo vào khung này tăng thêm ~+{extraPerKwh:N0} đ tiền bán ĐMT so với sạc tối. Kéo thêm {shiftKwh:N0} kWh mang về thêm ~{FormatMoney(shiftKwh * extraPerKwh)}/kỳ.",
                    hasSolarPeakRule,
                    "Giờ vàng ĐMT cao điểm sáng",
                    new TimeSpan(9, 30, 0),
                    new TimeSpan(11, 30, 0),
                    2.0m));

                // 2. Khung giờ nắng điện mặt trời ban ngày
                var dayStart = cfg.MatTroiTuGio.Hours;
                var dayEnd = cfg.MatTroiDenGio.Hours;
                var solarWindowKwh = hours.Where(h => h.Gio >= dayStart && h.Gio < dayEnd).Sum(h => h.Kwh);
                var solarWindowShare = Math.Round((double)(100m * solarWindowKwh / tongKwh), 1);
                var hasDaySolarRule = enabledRules.Any(r => r.DiemMoiKwh > 1m && r.TuGio.Hours >= 8 && r.DenGio.Hours >= 15 && r.DenGio.Hours <= 17);
                if (solarWindowShare < 50d)
                {
                    var normalExtra = Math.Round((cfg.GiaDienBinhThuong - cfg.GiaDienMatTroi) * solarRatio, 0);
                    recs.Add(new ChargingPromoRecommendation(
                        "midday-solar",
                        PromoPriority.Cao,
                        $"Đẩy tải toàn khung điện mặt trời ({cfg.MatTroiTuGio:hh\\:mm} – {cfg.MatTroiDenGio:hh\\:mm})",
                        $"Khung giờ nắng mới chỉ chiếm {solarWindowShare:0.#}% sản lượng ({solarWindowKwh:N1} kWh). Mọi kWh sạc giờ nắng đều bán được điện mặt trời giá {cfg.GiaDienBinhThuong:N0}–{cfg.GiaDienCaoDiem:N0} đ/kWh thay vì chỉ nhận chia sẻ {cfg.TienChiaSeTruNho:N0}–{cfg.TienChiaSeTruLon:N0} đ/kWh vào buổi tối.",
                        $"Tạo khung giờ tặng ×1,5 điểm/kWh từ {cfg.MatTroiTuGio:hh\\:mm} đến {cfg.MatTroiDenGio:hh\\:mm}, kết hợp combo nghỉ trưa/cà phê để tiêu thụ tối đa điện mặt trời phát ra.",
                        $"Mỗi kWh chuyển từ tối sang khung nắng bình thường tăng thêm ~+{normalExtra:N0} đ/kWh lợi nhuận.",
                        hasDaySolarRule,
                        "Giờ điện mặt trời ban ngày",
                        cfg.MatTroiTuGio,
                        cfg.MatTroiDenGio,
                        1.5m));
                }
            }

            // 3. Tối ưu phân bổ trụ ≥120kW (850đ) so với trụ ≤60kW (750đ)
            var rateDiff = cfg.TienChiaSeTruLon - cfg.TienChiaSeTruNho;
            if (rateDiff > 0 && kwhTruLon > 0 && kwhTruNho > 0)
            {
                var smallShare = Math.Round((double)(100m * kwhTruNho / tongKwh), 1);
                if (smallShare >= 35d)
                {
                    var shiftSmall = Math.Round(kwhTruNho * 0.30m, 0);
                    recs.Add(new ChargingPromoRecommendation(
                        "charger-mix-120kw",
                        PromoPriority.TrungBinh,
                        $"Ưu tiên lấp đầy trụ ≥{cfg.NguongCongSuatTruLonKw:0.#} kW (+{rateDiff:N0} đ/kWh so với trụ nhỏ)",
                        $"Nhóm trụ dưới {cfg.NguongCongSuatTruLonKw:0.#} kW ({cfg.TienChiaSeTruNho:N0} đ/kWh) đang chiếm {smallShare:0.#}% sản lượng ({kwhTruNho:N1} kWh), trong khi trụ ≥{cfg.NguongCongSuatTruLonKw:0.#} kW được Vin trả {cfg.TienChiaSeTruLon:N0} đ/kWh.",
                        $"Hướng dẫn khách xe hỗ trợ sạc nhanh vào trụ ≥{cfg.NguongCongSuatTruLonKw:0.#} kW trước khi trụ trống (biển chỉ dẫn / nhân viên điều phối).",
                        $"Chuyển 30% sản lượng trụ nhỏ ({shiftSmall:N0} kWh) sang trụ ≥{cfg.NguongCongSuatTruLonKw:0.#} kW tăng thêm {FormatMoney(shiftSmall * rateDiff)}/kỳ tiền chia sẻ Vin.",
                        false));
                }
            }

            // 4. Tăng sản lượng giờ vắng đêm (nếu quá vắng)
            var nightKwh = hours.Where(h => h.Gio >= 22 || h.Gio < 6).Sum(h => h.Kwh);
            var nightShare = Math.Round((double)(100m * nightKwh / tongKwh), 1);
            var hasNightRule = enabledRules.Any(r => r.DiemMoiKwh > 1m && (r.TuGio.Hours >= 21 || r.DenGio.Hours <= 6));
            if (nightShare < 12d)
            {
                recs.Add(new ChargingPromoRecommendation(
                    "offpeak-night",
                    PromoPriority.ThongTin,
                    "Tận dụng công suất trụ trống ban đêm (22:00 – 06:00)",
                    $"Khung đêm 22h–06h chỉ chiếm {nightShare:0.#}% ({nightKwh:N1} kWh). Tuy không có điện mặt trời nhưng mỗi kWh vẫn mang về đều đặn {cfg.TienChiaSeTruNho:N0}–{cfg.TienChiaSeTruLon:N0} đ/kWh chia sẻ từ Vin.",
                    "Có thể tặng nhẹ ×1,2 điểm/kWh cho xe dịch vụ sạc đêm để tăng tổng sản lượng kWh ngoài giờ nắng mà không tranh chỗ giờ vàng ban ngày.",
                    null,
                    hasNightRule,
                    "Giờ sạc đêm tăng sản lượng",
                    new TimeSpan(22, 0, 0),
                    new TimeSpan(6, 0, 0),
                    1.2m));
            }
        }
        else
        {
            // Chế độ Tự doanh (Giá bán trừ điện EVN 3 khung giờ)
            var offPeak = evnTiers.FirstOrDefault(t => t.Khung == EvnTariffTier.ThapDiem);
            var normal = evnTiers.FirstOrDefault(t => t.Khung == EvnTariffTier.BinhThuong);
            var peak = evnTiers.FirstOrDefault(t => t.Khung == EvnTariffTier.CaoDiem);

            var nightKwh = hours.Where(h => h.Gio >= 22 || h.Gio < 6).Sum(h => h.Kwh);
            var nightShare = Math.Round((double)(100m * nightKwh / tongKwh), 1);
            var hasNightRule = enabledRules.Any(r => r.DiemMoiKwh > 1m && (r.TuGio.Hours >= 21 || r.DenGio.Hours <= 6));
            if (nightShare < 22d)
            {
                var marginAdv = offPeak != null && peak != null
                    ? offPeak.LoiNhuanMoiKwh - peak.LoiNhuanMoiKwh
                    : cfg.GiaDienCaoDiem - cfg.GiaDienThapDiem;
                var shiftKwh = Math.Round(tongKwh * 0.10m, 0);
                recs.Add(new ChargingPromoRecommendation(
                    "offpeak-night",
                    PromoPriority.Cao,
                    "Khuyến mãi giờ thấp điểm đêm (22:00 – 06:00)",
                    $"Khung đêm 22h–06h mới chiếm {nightShare:0.#}% sản lượng ({nightKwh:N1} kWh), trong khi điện thấp điểm EVN rẻ nhất ({cfg.GiaDienThapDiem:N0} đ/kWh).",
                    "Áp dụng tặng ×1,5 điểm/kWh cho khách sạc 22:00–06:00 để tăng tỷ trọng giờ biên lãi cao.",
                    marginAdv > 0 ? $"Dịch chuyển {shiftKwh:N0} kWh vào khung đêm giúp tăng lãi thêm ~{FormatMoney(shiftKwh * marginAdv)}/kỳ." : null,
                    hasNightRule,
                    "Giờ thấp điểm đêm (KM)",
                    new TimeSpan(22, 0, 0),
                    new TimeSpan(6, 0, 0),
                    1.5m));
            }

            if (peak != null && peak.TyTrongKwhPhanTram >= 18d && peak.LoiNhuanMoiKwh <= 300m)
            {
                var hasPeakRule = enabledRules.Any(r => r.DiemMoiKwh < 1m && r.TuGio.Hours >= 16 && r.TuGio.Hours <= 18);
                recs.Add(new ChargingPromoRecommendation(
                    "peak-shift",
                    peak.LoiNhuanMoiKwh < 0 ? PromoPriority.Cao : PromoPriority.TrungBinh,
                    "Giảm áp lực giờ cao điểm EVN (17:00 – 20:00)",
                    $"Giờ cao điểm EVN chiếm {peak.TyTrongKwhPhanTram:0.#}% ({peak.Kwh:N1} kWh), biên lãi chỉ {peak.LoiNhuanMoiKwh:N0} đ/kWh do giá điện {cfg.GiaDienCaoDiem:N0} đ/kWh.",
                    "Giảm hệ số tích điểm 17:00–20:00 xuống 0,5 điểm/kWh để khuyến khích khách sạc ngoài giờ cao điểm.",
                    normal != null && normal.LoiNhuanMoiKwh > peak.LoiNhuanMoiKwh
                        ? $"Chuyển 20% lượng điện giờ cao điểm sang giờ bình thường/thấp điểm giúp giảm đáng kể chi phí tiền điện EVN."
                        : null,
                    hasPeakRule,
                    "Giờ cao điểm tối (điều tiết)",
                    new TimeSpan(17, 0, 0),
                    new TimeSpan(20, 0, 0),
                    0.5m));
            }
        }

        // Kích cầu ngày thấp trong tuần (áp dụng chung cho cả 2 chế độ)
        var validDays = weekdays.Where(w => w.SoNgayTrongKy > 0).ToList();
        if (validDays.Count >= 5)
        {
            var avgDayKwh = validDays.Average(w => w.KwhTrungBinhNgay);
            var slowDays = validDays
                .Where(w => avgDayKwh > 0 && w.KwhTrungBinhNgay <= avgDayKwh * 0.85m)
                .OrderBy(w => w.KwhTrungBinhNgay)
                .Take(2)
                .ToList();
            var busyDay = validDays.OrderByDescending(w => w.KwhTrungBinhNgay).First();

            if (slowDays.Count > 0 && busyDay.KwhTrungBinhNgay > 0)
            {
                var slowNames = string.Join(", ", slowDays.Select(d => d.NhanThu));
                var lowest = slowDays[0];
                var gapPct = Math.Round((double)(100m * (busyDay.KwhTrungBinhNgay - lowest.KwhTrungBinhNgay) / busyDay.KwhTrungBinhNgay), 0);

                recs.Add(new ChargingPromoRecommendation(
                    "slow-weekday",
                    PromoPriority.TrungBinh,
                    $"Chương trình kích cầu ngày vắng: {slowNames}",
                    $"{lowest.NhanThu} chỉ đạt TB {lowest.KwhTrungBinhNgay:N1} kWh/ngày ({lowest.PhienTrungBinhNgay:0.#} phiên/ngày), thấp hơn {gapPct:0}% so với ngày đông nhất là {busyDay.NhanThu} ({busyDay.KwhTrungBinhNgay:N1} kWh/ngày).",
                    $"Tổ chức ưu đãi riêng cho {slowNames} (tặng thêm điểm hoặc giảm giá rửa xe/cà phê khi sạc ban ngày từ 25 kWh) và nhắn tin Zalo OA tối hôm trước.",
                    $"Kéo sản lượng {slowNames} lên bằng TB tuần ({avgDayKwh:N1} kWh/ngày) giúp tăng thêm ~{Math.Round(slowDays.Sum(d => (avgDayKwh - d.KwhTrungBinhNgay) * d.SoNgayTrongKy), 0):N0} kWh/kỳ.",
                    false));
            }
        }

        // Cảnh báo cắm chờ chiếm trụ
        var highIdleCharger = chargers
            .Where(c => c.SoPhien >= 5 && c.ThoiGianCamChoTrungBinhPhut >= 12d)
            .OrderByDescending(c => c.ThoiGianCamChoTrungBinhPhut)
            .FirstOrDefault();
        if (highIdleCharger != null)
        {
            recs.Add(new ChargingPromoRecommendation(
                "charger-idle",
                PromoPriority.ThongTin,
                $"Giảm thời gian cắm chờ tại trụ {highIdleCharger.Model}",
                $"Trụ {highIdleCharger.Model} ({highIdleCharger.TenTram}) có thời gian xe cắm chờ sau khi dừng sạc TB {highIdleCharger.ThoiGianCamChoTrungBinhPhut:0.#} phút/phiên (trên {highIdleCharger.SoPhien} phiên).",
                "Nhắc khách rút súng đúng giờ hoặc di chuyển sang khu rửa xe/cà phê khi pin đầy để tăng vòng quay trụ vào khung giờ đông và giờ nắng.",
                null, false));
        }

        return recs;
    }

    private static DateTime StartOfWeekMonday(DateTime date)
    {
        var diff = ((int)date.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        return date.Date.AddDays(-diff);
    }

    private static int WeekdayIndex(DayOfWeek d) => d == DayOfWeek.Sunday ? 6 : (int)d - 1;

    private static double? GrowthPct(decimal current, decimal previous) =>
        previous == 0m ? null : Math.Round((double)(100m * (current - previous) / Math.Abs(previous)), 1);

    // ==================== Xuất báo cáo Excel (.xlsx) 7 sheet ====================

    public static byte[] ExportExcel(
        ChargingStatsReport report,
        string? tenTram = null,
        IReadOnlyList<ChargingSolarProduction>? solarProductions = null,
        double? congSuatKw = null,
        bool congSuatUocTinh = false)
    {
        using var wb = new XLWorkbook();
        var isVin = report.CauHinh.CheDoTinh == ChargingProfitMode.NhuongQuyenVin;

        // Sheet 1: Tổng quan & EVN & Đề xuất khuyến mãi
        var ws1 = wb.Worksheets.Add("Tổng quan & EVN");
        ws1.Cell(1, 1).Value = "BÁO CÁO PHÂN TÍCH XU HƯỚNG & LỢI NHUẬN SẠC ĐIỆN";
        ws1.Cell(1, 1).Style.Font.Bold = true;
        ws1.Cell(1, 1).Style.Font.FontSize = 14;
        ws1.Cell(2, 1).Value = $"Kỳ báo cáo: {report.TuNgay:dd/MM/yyyy} – {report.DenNgay:dd/MM/yyyy} ({report.SoNgayTrongKy} ngày)" +
                               (string.IsNullOrEmpty(tenTram) ? " · Tất cả trạm" : $" · Trạm: {tenTram}") +
                               (isVin ? " · Mô hình: Nhượng quyền Vin + ĐMT" : " · Mô hình: Tự doanh EVN 3 giá");

        var kpis = new List<(string Label, object Val, bool Bold, string? Fmt)>
        {
            ("Tổng số phiên sạc", report.TongPhien, true, "#,##0"),
            ("Phiên thiếu kWh (tiền vẫn được ghi nhận)", report.SoPhienThieuKwh, false, "#,##0"),
            ("Phiên giao với khung giờ điện mặt trời", report.SoPhienGiaoKhungGioMatTroi, true, "#,##0"),
            ("Tỷ trọng phiên giao khung giờ PV (%)", report.TyTrongPhienGiaoKhungGioMatTroi, false, "0.0"),
            ("kWh sạc ước tính trong khung giờ PV", report.KwhSacUocTinhTrongKhungGioMatTroi, false, "#,##0.##"),
            ("Phiên thiếu thời lượng nên chưa ước tính được kWh", report.SoPhienThieuThoiLuongTrongKhungGioMatTroi, false, "#,##0"),
            ("Tổng điện năng tiêu thụ (kWh)", report.TongKwh, true, "#,##0.##"),
            ("  - Trụ công suất lớn ≥ " + report.CauHinh.NguongCongSuatTruLonKw.ToString("0.#") + " kW (kWh)", report.KwhTruLon, false, "#,##0.##"),
            ("  - Trụ công suất nhỏ hơn (kWh)", report.KwhTruNho, false, "#,##0.##"),
            ("  - Sản lượng điện mặt trời ước tính (kWh)", report.KwhDienMatTroi, false, "#,##0.##"),
            ("Sản lượng trung bình / ngày (kWh)", report.KwhTrungBinhMoiNgay, false, "#,##0.#"),
            ("Sản lượng trung bình / phiên (kWh)", report.KwhTrungBinhMoiPhien, false, "#,##0.##"),
            ("Tổng tiền khách trả trên app (gồm phạt quá giờ, VNĐ)", report.TongDoanhThuKhachTra, false, "#,##0"),
            ("Tiền phạt quá giờ chủ trạm được hưởng (VNĐ)", report.TienPhatQuaGio, false, "#,##0"),
        };
        if (isVin)
        {
            kpis.Add(("Thu nhập chia sẻ từ Vin theo trụ (VNĐ)", report.DoanhThuChiaSeVin, false, "#,##0"));
            kpis.Add(("Thu nhập bán điện mặt trời cho Vin theo giờ EVN (VNĐ)", report.DoanhThuDienMatTroi, false, "#,##0"));
        }
        kpis.AddRange([
            ("Tổng thu nhập thực nhận chủ trạm (VNĐ)", report.DoanhThuThucNhan, true, "#,##0"),
            (isVin ? "Giá vốn / khấu hao điện mặt trời (VNĐ)" : "Chi phí điện EVN / mặt trời ước tính (VNĐ)", report.TongChiPhiDien, false, "#,##0"),
            ("Chi phí biến đổi khác (VNĐ)", report.TongChiPhiKhac, false, "#,##0"),
            ("Lợi nhuận gộp ước tính (VNĐ)", report.LoiNhuanGop, true, "#,##0"),
            ("Biên lợi nhuận gộp (%)", report.BienLoiNhuanGopPhanTram, false, "0.0"),
            ("Lợi nhuận gộp bình quân / kWh (VNĐ)", report.LoiNhuanMoiKwh, false, "#,##0"),
            ("Chi phí cố định phân bổ kỳ (VNĐ)", report.ChiPhiCoDinhPhanBo, false, "#,##0"),
            ("Lợi nhuận ròng ước tính (VNĐ)", report.LoiNhuanRong, true, "#,##0"),
            ("Thời lượng sạc trung bình (phút)", report.ThoiLuongSacTrungBinhPhut, false, "0.0"),
            ("Thời gian cắm chờ trung bình (phút)", report.ThoiGianCamChoTrungBinhPhut, false, "0.0"),
            ("Xu hướng trong kỳ", report.NhanXuHuong, false, null),
            ("Khung giờ đông nhất (3h)", report.KhungGioCaoDiemNhat ?? "—", false, null),
            ("Khung giờ vắng nhất (3h)", report.KhungGioThapDiemNhat ?? "—", false, null),
            ("Ngày đông nhất trong tuần", report.ThuDongNhat != null ? $"{report.ThuDongNhat.NhanThu} ({report.ThuDongNhat.KwhTrungBinhNgay:N1} kWh/ngày)" : "—", false, null),
            ("Ngày thấp nhất trong tuần", report.ThuThapNhat != null ? $"{report.ThuThapNhat.NhanThu} ({report.ThuThapNhat.KwhTrungBinhNgay:N1} kWh/ngày)" : "—", false, null),
        ]);

        for (var i = 0; i < kpis.Count; i++)
        {
            ws1.Cell(4 + i, 1).Value = kpis[i].Label;
            ws1.Cell(4 + i, 1).Style.Font.Bold = kpis[i].Bold;
            ws1.Cell(4 + i, 2).Value = XLCellValue.FromObject(kpis[i].Val);
            ws1.Cell(4 + i, 2).Style.Font.Bold = kpis[i].Bold;
            if (kpis[i].Fmt != null) ws1.Cell(4 + i, 2).Style.NumberFormat.Format = kpis[i].Fmt!;
        }

        var r1 = 4 + kpis.Count + 2;
        ws1.Cell(r1, 1).Value = isVin
            ? "PHÂN TÍCH THU NHẬP THEO NGUỒN ĐIỆN (ĐMT THEO GIỜ EVN & ĐIỆN LƯỚI)"
            : "PHÂN TÍCH LỢI NHUẬN THEO KHUNG GIÁ ĐIỆN EVN";
        ws1.Cell(r1, 1).Style.Font.Bold = true;
        r1++;
        StyleHeader(ws1, r1, ["Nguồn / Khung giờ", "kWh", "Tỷ trọng (%)", "Thu nhập thực nhận (VNĐ)", isVin ? "Giá vốn ĐMT (VNĐ)" : "Chi phí điện (VNĐ)", "Lợi nhuận gộp (VNĐ)", isVin ? "Đơn giá bán ĐMT (đ/kWh)" : "Đơn giá điện (đ/kWh)", "Lãi/kWh (đ)"]);
        r1++;
        foreach (var t in report.TheoKhungGiaEvn)
        {
            ws1.Cell(r1, 1).Value = t.Nhan;
            ws1.Cell(r1, 2).Value = t.Kwh; ws1.Cell(r1, 2).Style.NumberFormat.Format = "#,##0.##";
            ws1.Cell(r1, 3).Value = t.TyTrongKwhPhanTram; ws1.Cell(r1, 3).Style.NumberFormat.Format = "0.0";
            ws1.Cell(r1, 4).Value = t.DoanhThuThucNhan; ws1.Cell(r1, 4).Style.NumberFormat.Format = "#,##0";
            ws1.Cell(r1, 5).Value = t.ChiPhiDien; ws1.Cell(r1, 5).Style.NumberFormat.Format = "#,##0";
            ws1.Cell(r1, 6).Value = t.LoiNhuanGop; ws1.Cell(r1, 6).Style.NumberFormat.Format = "#,##0";
            ws1.Cell(r1, 7).Value = t.DonGiaDienApDung; ws1.Cell(r1, 7).Style.NumberFormat.Format = "#,##0";
            ws1.Cell(r1, 8).Value = t.LoiNhuanMoiKwh; ws1.Cell(r1, 8).Style.NumberFormat.Format = "#,##0";
            r1++;
        }

        if (report.MocApDungTrongKy.Count > 1)
        {
            r1 += 1;
            ws1.Cell(r1, 1).Value = "LỊCH SỬ MỐC CHIA SẺ & GIÁ ĐIỆN ÁP DỤNG TRONG KỲ";
            ws1.Cell(r1, 1).Style.Font.Bold = true;
            r1++;
            StyleHeader(ws1, r1, ["Áp dụng từ ngày", "Ghi chú", "Mô hình", "Trụ lớn (đ/kWh)", "Trụ nhỏ (đ/kWh)", "EVN Cao điểm", "EVN Bình thường", "ĐMT (%)"]);
            r1++;
            foreach (var sc in report.MocApDungTrongKy)
            {
                ws1.Cell(r1, 1).Value = sc.ApDungTuNgay.ToString("dd/MM/yyyy");
                ws1.Cell(r1, 2).Value = sc.GhiChu ?? "";
                ws1.Cell(r1, 3).Value = sc.CheDoTinh == ChargingProfitMode.NhuongQuyenVin ? "Nhượng quyền Vin" : "Tự doanh EVN";
                ws1.Cell(r1, 4).Value = sc.TienChiaSeTruLon; ws1.Cell(r1, 4).Style.NumberFormat.Format = "#,##0";
                ws1.Cell(r1, 5).Value = sc.TienChiaSeTruNho; ws1.Cell(r1, 5).Style.NumberFormat.Format = "#,##0";
                ws1.Cell(r1, 6).Value = sc.GiaDienCaoDiem; ws1.Cell(r1, 6).Style.NumberFormat.Format = "#,##0";
                ws1.Cell(r1, 7).Value = sc.GiaDienBinhThuong; ws1.Cell(r1, 7).Style.NumberFormat.Format = "#,##0";
                ws1.Cell(r1, 8).Value = sc.CoDienMatTroi ? sc.TyLeDienMatTroiPhanTram : 0m;
                r1++;
            }
        }

        r1 += 1;
        ws1.Cell(r1, 1).Value = "ĐỀ XUẤT CHƯƠNG TRÌNH KHUYẾN MÃI THEO THỜI ĐIỂM";
        ws1.Cell(r1, 1).Style.Font.Bold = true;
        r1++;
        StyleHeader(ws1, r1, ["Mức ưu tiên", "Đề xuất", "Phân tích từ dữ liệu", "Hành động khuyến nghị", "Ước tính tác động"]);
        r1++;
        foreach (var rec in report.DeXuatKhuyenMai)
        {
            ws1.Cell(r1, 1).Value = rec.MucDo switch { PromoPriority.Cao => "Ưu tiên cao", PromoPriority.TrungBinh => "Trung bình", _ => "Thông tin" };
            ws1.Cell(r1, 2).Value = rec.TieuDe;
            ws1.Cell(r1, 3).Value = rec.LyDo;
            ws1.Cell(r1, 4).Value = rec.DeXuatHanhDong;
            ws1.Cell(r1, 5).Value = rec.UocTinhTacDong ?? "";
            r1++;
        }
        ws1.Columns().AdjustToContents();

        // Sheet 2: Xu hướng ngày
        // Cùng bảng "Chi tiết từng ngày" trên trang (ChargingDailyTables) để số gửi đi = số đang xem.
        var ws2 = wb.Worksheets.Add("Xu hướng ngày");
        var bang = ChargingDailyTables.Build(report,
            (solarProductions ?? Array.Empty<ChargingSolarProduction>()).Select(x => (x.Ngay, x.KwhPhat)),
            congSuatKw, congSuatUocTinh);
        WriteDailyTable(ws2, bang, report);

        // Sheet 3: Khung giờ 24h
        var ws3 = wb.Worksheets.Add("Khung giờ 24h");
        StyleHeader(ws3, 1, ["Khung giờ", "Phân loại lưu lượng", "Khung giá EVN", "Phiên bắt đầu", "kWh", "Tỷ trọng (%)", "Thu nhập thực nhận (VNĐ)", "Chi phí điện/ĐMT (VNĐ)", "Lợi nhuận gộp (VNĐ)", "Lãi/kWh (đ)"]);
        for (var i = 0; i < report.TheoGio.Count; i++)
        {
            var h = report.TheoGio[i];
            var r = i + 2;
            ws3.Cell(r, 1).Value = $"{h.Gio:00}:00 – {(h.Gio + 1) % 24:00}:00";
            ws3.Cell(r, 2).Value = h.MucLuuLuong switch { TrafficLevel.CaoDiem => "Cao điểm", TrafficLevel.ThapDiem => "Thấp điểm", _ => "Bình thường" };
            ws3.Cell(r, 3).Value = ChargingProfitSetting.TierShortLabel(h.KhungEvnChinh);
            ws3.Cell(r, 4).Value = h.SoPhienBatDau;
            ws3.Cell(r, 5).Value = h.Kwh; ws3.Cell(r, 5).Style.NumberFormat.Format = "#,##0.##";
            ws3.Cell(r, 6).Value = h.TyTrongKwhPhanTram; ws3.Cell(r, 6).Style.NumberFormat.Format = "0.0";
            ws3.Cell(r, 7).Value = h.DoanhThuThucNhan; ws3.Cell(r, 7).Style.NumberFormat.Format = "#,##0";
            ws3.Cell(r, 8).Value = h.ChiPhiDien; ws3.Cell(r, 8).Style.NumberFormat.Format = "#,##0";
            ws3.Cell(r, 9).Value = h.LoiNhuanGop; ws3.Cell(r, 9).Style.NumberFormat.Format = "#,##0";
            ws3.Cell(r, 10).Value = h.LoiNhuanMoiKwh; ws3.Cell(r, 10).Style.NumberFormat.Format = "#,##0";
        }
        ws3.Columns().AdjustToContents();

        // Sheet 4: Thứ trong tuần
        var ws4 = wb.Worksheets.Add("Thứ trong tuần");
        StyleHeader(ws4, 1, ["Thứ", "Số ngày trong kỳ", "Phân loại", "Tổng phiên", "TB phiên/ngày", "Tổng kWh", "TB kWh/ngày", "Tỷ trọng (%)", "TB Thu nhập/ngày (VNĐ)", "TB Lãi gộp/ngày (VNĐ)"]);
        for (var i = 0; i < report.TheoThuTrongTuan.Count; i++)
        {
            var w = report.TheoThuTrongTuan[i];
            var r = i + 2;
            ws4.Cell(r, 1).Value = w.NhanThu;
            ws4.Cell(r, 2).Value = w.SoNgayTrongKy;
            ws4.Cell(r, 3).Value = w.MucLuuLuong switch { TrafficLevel.CaoDiem => "Ngày đông", TrafficLevel.ThapDiem => "Ngày thấp", _ => "Bình thường" };
            ws4.Cell(r, 4).Value = w.TongPhien;
            ws4.Cell(r, 5).Value = w.PhienTrungBinhNgay; ws4.Cell(r, 5).Style.NumberFormat.Format = "0.0";
            ws4.Cell(r, 6).Value = w.TongKwh; ws4.Cell(r, 6).Style.NumberFormat.Format = "#,##0.##";
            ws4.Cell(r, 7).Value = w.KwhTrungBinhNgay; ws4.Cell(r, 7).Style.NumberFormat.Format = "#,##0.#";
            ws4.Cell(r, 8).Value = w.TyTrongKwhPhanTram; ws4.Cell(r, 8).Style.NumberFormat.Format = "0.0";
            ws4.Cell(r, 9).Value = w.DoanhThuTrungBinhNgay; ws4.Cell(r, 9).Style.NumberFormat.Format = "#,##0";
            ws4.Cell(r, 10).Value = w.LoiNhuanTrungBinhNgay; ws4.Cell(r, 10).Style.NumberFormat.Format = "#,##0";
        }
        ws4.Columns().AdjustToContents();

        // Sheet 5: Hiệu suất trụ & Trạm
        var ws5 = wb.Worksheets.Add("Hiệu suất trụ & Trạm");
        ws5.Cell(1, 1).Value = "HIỆU SUẤT THEO MODEL TRỤ SẠC";
        ws5.Cell(1, 1).Style.Font.Bold = true;
        StyleHeader(ws5, 2, ["Trạm", "Model trụ", "CS danh định (kW)", "Chia sẻ Vin (đ/kWh)", "Số phiên", "Tổng kWh", "Tỷ trọng (%)", "kWh/phiên", "Tổng giờ sạc", "TB sạc (phút)", "Cắm chờ TB (phút)", "CS thực tế TB (kW)", "Hiệu suất CS (%)", "Thu nhập thực nhận", "Lãi gộp (VNĐ)", "Lãi/giờ sạc (VNĐ)"]);
        var r5 = 3;
        foreach (var c in report.TheoTruSac)
        {
            ws5.Cell(r5, 1).Value = c.TenTram;
            ws5.Cell(r5, 2).Value = c.Model;
            if (c.CongSuatDanhDinhKw != null) ws5.Cell(r5, 3).Value = c.CongSuatDanhDinhKw.Value;
            if (c.DonGiaChiaSeApDung > 0) { ws5.Cell(r5, 4).Value = c.DonGiaChiaSeApDung; ws5.Cell(r5, 4).Style.NumberFormat.Format = "#,##0"; }
            ws5.Cell(r5, 5).Value = c.SoPhien;
            ws5.Cell(r5, 6).Value = c.TongKwh; ws5.Cell(r5, 6).Style.NumberFormat.Format = "#,##0.##";
            ws5.Cell(r5, 7).Value = c.TyTrongKwhPhanTram; ws5.Cell(r5, 7).Style.NumberFormat.Format = "0.0";
            ws5.Cell(r5, 8).Value = c.KwhTrungBinhPhien; ws5.Cell(r5, 8).Style.NumberFormat.Format = "#,##0.##";
            ws5.Cell(r5, 9).Value = c.TongGioSac; ws5.Cell(r5, 9).Style.NumberFormat.Format = "#,##0.#";
            ws5.Cell(r5, 10).Value = c.ThoiLuongSacTrungBinhPhut; ws5.Cell(r5, 10).Style.NumberFormat.Format = "0.0";
            ws5.Cell(r5, 11).Value = c.ThoiGianCamChoTrungBinhPhut; ws5.Cell(r5, 11).Style.NumberFormat.Format = "0.0";
            if (c.CongSuatThucTeTrungBinhKw != null) { ws5.Cell(r5, 12).Value = c.CongSuatThucTeTrungBinhKw.Value; ws5.Cell(r5, 12).Style.NumberFormat.Format = "0.0"; }
            if (c.HieuSuatCongSuatPhanTram != null) { ws5.Cell(r5, 13).Value = c.HieuSuatCongSuatPhanTram.Value; ws5.Cell(r5, 13).Style.NumberFormat.Format = "0.0"; }
            ws5.Cell(r5, 14).Value = c.DoanhThuThucNhan; ws5.Cell(r5, 14).Style.NumberFormat.Format = "#,##0";
            ws5.Cell(r5, 15).Value = c.LoiNhuanGop; ws5.Cell(r5, 15).Style.NumberFormat.Format = "#,##0";
            ws5.Cell(r5, 16).Value = c.LoiNhuanMoiGioSac; ws5.Cell(r5, 16).Style.NumberFormat.Format = "#,##0";
            r5++;
        }

        r5 += 2;
        ws5.Cell(r5, 1).Value = "TỔNG HỢP THEO TRẠM SẠC";
        ws5.Cell(r5, 1).Style.Font.Bold = true;
        r5++;
        StyleHeader(ws5, r5, ["Trạm", "Số cổng", "Số phiên", "Tổng kWh", "Tỷ trọng (%)", "kWh/ngày", "kWh/cổng/ngày", "Thu nhập thực nhận (VNĐ)", "Chi phí điện/ĐMT (VNĐ)", "Lợi nhuận gộp (VNĐ)", "Biên lãi (%)"]);
        r5++;
        foreach (var s in report.TheoTram)
        {
            ws5.Cell(r5, 1).Value = s.TenTram;
            if (s.SoCongSac != null) ws5.Cell(r5, 2).Value = s.SoCongSac.Value;
            ws5.Cell(r5, 3).Value = s.SoPhien;
            ws5.Cell(r5, 4).Value = s.TongKwh; ws5.Cell(r5, 4).Style.NumberFormat.Format = "#,##0.##";
            ws5.Cell(r5, 5).Value = s.TyTrongKwhPhanTram; ws5.Cell(r5, 5).Style.NumberFormat.Format = "0.0";
            ws5.Cell(r5, 6).Value = s.KwhMoiNgay; ws5.Cell(r5, 6).Style.NumberFormat.Format = "#,##0.#";
            if (s.KwhMoiCongNgay != null) { ws5.Cell(r5, 7).Value = s.KwhMoiCongNgay.Value; ws5.Cell(r5, 7).Style.NumberFormat.Format = "#,##0.#"; }
            ws5.Cell(r5, 8).Value = s.DoanhThuThucNhan; ws5.Cell(r5, 8).Style.NumberFormat.Format = "#,##0";
            ws5.Cell(r5, 9).Value = s.ChiPhiDien; ws5.Cell(r5, 9).Style.NumberFormat.Format = "#,##0";
            ws5.Cell(r5, 10).Value = s.LoiNhuanGop; ws5.Cell(r5, 10).Style.NumberFormat.Format = "#,##0";
            ws5.Cell(r5, 11).Value = s.BienLoiNhuanPhanTram; ws5.Cell(r5, 11).Style.NumberFormat.Format = "0.0";
            r5++;
        }
        ws5.Columns().AdjustToContents();

        // Sheet 6: Bản đồ nhiệt 7x24
        var ws6 = wb.Worksheets.Add("Bản đồ nhiệt 7x24");
        var hmHeaders = new string[25];
        hmHeaders[0] = "Thứ \\ Giờ (kWh)";
        for (var h = 0; h < 24; h++) hmHeaders[h + 1] = $"{h:00}h";
        StyleHeader(ws6, 1, hmHeaders);
        var cellLookup = report.BanDoNhiet.ToDictionary(c => (c.Thu, c.Gio));
        for (var i = 0; i < WeekdaysOrder.Length; i++)
        {
            var dow = WeekdaysOrder[i];
            var r = i + 2;
            ws6.Cell(r, 1).Value = WeekdayLabel(dow);
            ws6.Cell(r, 1).Style.Font.Bold = true;
            for (var h = 0; h < 24; h++)
            {
                var c = cellLookup[(dow, h)];
                ws6.Cell(r, h + 2).Value = c.Kwh;
                ws6.Cell(r, h + 2).Style.NumberFormat.Format = "#,##0.#";
            }
        }
        ws6.Columns().AdjustToContents();

        // Sheet 7: Đối chiếu nhu cầu sạc giờ PV với sản lượng thực nhập theo ngày
        var ws7 = wb.Worksheets.Add("Đối chiếu điện mặt trời");
        ws7.Cell(1, 1).Value = "ĐỐI CHIẾU NHU CẦU SẠC TRONG KHUNG PV & SẢN LƯỢNG ĐIỆN MẶT TRỜI";
        ws7.Cell(1, 1).Style.Font.Bold = true;
        ws7.Cell(2, 1).Value = "kWh sạc trong khung PV được ước tính đều theo thời lượng sạc; tổng kWh PV theo ngày không cho biết chính xác lượng điện tự dùng.";
        StyleHeader(ws7, 4, ["Ngày", "Trạm", "Khung PV áp dụng", "Phiên giao khung", "kWh sạc ước tính", "kWh PV phát", "Nhu cầu sạc / PV (%)"]);
        var solarLookup = (solarProductions ?? Array.Empty<ChargingSolarProduction>())
            .ToDictionary(x => (x.StationId, x.Ngay.Date));
        var demandLookup = report.TheoNgayKhungGioMatTroi
            .ToDictionary(x => (x.StationId, x.Ngay.Date));
        var solarKeys = solarLookup.Keys.Union(demandLookup.Keys)
            .OrderByDescending(x => x.Date)
            .ThenBy(x => x.StationId)
            .ToList();
        for (var i = 0; i < solarKeys.Count; i++)
        {
            var key = solarKeys[i];
            var row = i + 5;
            solarLookup.TryGetValue(key, out var production);
            demandLookup.TryGetValue(key, out var demand);
            ws7.Cell(row, 1).Value = key.Date.ToString("dd/MM/yyyy");
            ws7.Cell(row, 2).Value = production?.Station?.TenTram ?? demand?.TenTram ?? $"Trạm {key.StationId}";
            ws7.Cell(row, 3).Value = demand == null ? "—" : $"{demand.TuGio:hh\\:mm}–{demand.DenGio:hh\\:mm}";
            ws7.Cell(row, 4).Value = demand?.SoPhien ?? 0;
            ws7.Cell(row, 5).Value = demand?.KwhSacUocTinh ?? 0m;
            ws7.Cell(row, 5).Style.NumberFormat.Format = "#,##0.##";
            if (production != null)
            {
                ws7.Cell(row, 6).Value = production.KwhPhat;
                ws7.Cell(row, 6).Style.NumberFormat.Format = "#,##0.##";
                if (production.KwhPhat > 0)
                {
                    ws7.Cell(row, 7).Value = demand == null ? 0m : 100m * demand.KwhSacUocTinh / production.KwhPhat;
                    ws7.Cell(row, 7).Style.NumberFormat.Format = "0.0";
                }
            }
        }
        ws7.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void WriteDailyTable(IXLWorksheet ws, ChargingDailyTable bang, ChargingStatsReport report)
    {
        ws.Cell(1, 1).Value = bang.TheoThang ? "CHI TIẾT THEO THÁNG" : "CHI TIẾT TỪNG NGÀY";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(2, 1).Value = $"Kỳ {report.TuNgay:dd/MM/yyyy} – {report.DenNgay:dd/MM/yyyy} ({bang.SoNgayTrongKy} ngày). Ngày = ngày KẾT THÚC phiên. "
            + "Lãi gộp = doanh thu thực nhận − tiền điện − chi phí theo kWh (chưa trừ chi phí cố định). "
            + "kWh trong giờ điện mặt trời là ƯỚC TÍNH (chia đều theo thời gian sạc)."
            + (bang.CoCongSuat ? $" Lấp đầy theo điện = kWh ÷ (công suất × 24 giờ){(bang.CongSuatUocTinh ? " — công suất ước tính" : "")}." : "");

        var headers = new List<string> { bang.TheoThang ? "Tháng" : "Ngày", "Số ngày", "Lượt sạc", "kWh", "kWh/lượt", "Doanh thu thực nhận (VNĐ)",
            "Chi phí trực tiếp (VNĐ)", "Lãi gộp (VNĐ)", "Lãi/kWh (đ)", "Lượt giờ ĐMT", "kWh giờ ĐMT (ước tính)", "% kWh giờ ĐMT" };
        if (bang.CoDmtPhat) headers.Add("ĐMT phát (kWh)");
        if (bang.CoCongSuat) headers.Add("Lấp đầy điện (%)");
        headers.Add("Ghi chú");
        StyleHeader(ws, 4, headers.ToArray());

        void Num(int r, int c, decimal? v, string fmt)
        {
            if (v is not decimal x) return;
            ws.Cell(r, c).Value = x;
            ws.Cell(r, c).Style.NumberFormat.Format = fmt;
        }
        void Row(int r, string nhan, int soNgay, decimal phien, decimal kwh, decimal? kwhLuot, decimal dt, decimal cp, decimal lai, decimal? laiKwh,
            decimal phienDmt, decimal kwhDmt, double? ptDmt, decimal? phat, double? lapDay, string ghiChu)
        {
            var c = 1;
            ws.Cell(r, c++).Value = nhan;
            ws.Cell(r, c++).Value = soNgay;
            Num(r, c++, phien, "#,##0.#");
            Num(r, c++, kwh, "#,##0.##");
            Num(r, c++, kwhLuot, "#,##0.#");
            Num(r, c++, dt, "#,##0");
            Num(r, c++, cp, "#,##0");
            Num(r, c++, lai, "#,##0");
            Num(r, c++, laiKwh, "#,##0");
            Num(r, c++, phienDmt, "#,##0.#");
            Num(r, c++, kwhDmt, "#,##0.##");
            Num(r, c++, ptDmt is double p ? (decimal)p : null, "0.0");
            if (bang.CoDmtPhat) Num(r, c++, phat, "#,##0.##");
            if (bang.CoCongSuat) Num(r, c++, lapDay is double l ? (decimal)l : null, "0.0");
            ws.Cell(r, c).Value = ghiChu;
        }

        var row = 5;
        foreach (var d in bang.Dong)
        {
            Row(row, bang.TheoThang ? d.Nhan : $"{WeekdayShortLabel(d.TuNgay.DayOfWeek)} {d.TuNgay:dd/MM/yyyy}", d.SoNgay,
                d.SoPhien, d.Kwh, d.KwhMoiLuot, d.DoanhThuThucNhan, d.ChiPhiTrucTiep, d.LaiGop, d.LaiMoiKwh,
                d.PhienGioDmt, d.KwhGioDmt, d.PhanTramGioDmt, d.KwhDmtPhat, d.LapDayDienPhanTram, ChargingDailyTables.FlagLabel(d.DanhDau));
            if (d.LaCuoiTuan) ws.Range(row, 1, row, headers.Count).Style.Fill.BackgroundColor = XLColor.FromHtml("#F4F7F5");
            row++;
        }

        var t = bang.Tong;
        Row(row, "Tổng", t.SoNgay, t.SoPhien, t.Kwh, t.KwhMoiLuot, t.DoanhThuThucNhan, t.ChiPhiTrucTiep, t.LaiGop, t.LaiMoiKwh,
            t.PhienGioDmt, t.KwhGioDmt, t.PhanTramGioDmt, t.KwhDmtPhat, t.LapDayDienPhanTram, "");
        ws.Range(row, 1, row, headers.Count).Style.Font.Bold = true;
        ws.Range(row, 1, row, headers.Count).Style.Border.TopBorder = XLBorderStyleValues.Thin;
        row++;
        var a = bang.TrungBinhNgay;
        Row(row, "Trung bình / ngày", 1, a.SoPhien, a.Kwh, t.KwhMoiLuot, a.DoanhThuThucNhan, a.ChiPhiTrucTiep, a.LaiGop, t.LaiMoiKwh,
            a.PhienGioDmt, a.KwhGioDmt, t.PhanTramGioDmt, a.KwhDmtPhat, t.LapDayDienPhanTram, "Chia cho mọi ngày trong kỳ, kể cả ngày không có lượt");
        ws.Range(row, 1, row, headers.Count).Style.Font.Italic = true;

        ws.SheetView.FreezeRows(4);
        ws.Columns(1, headers.Count).AdjustToContents();
        ws.Column(1).Width = Math.Max(ws.Column(1).Width, 16);
    }

    private static void StyleHeader(IXLWorksheet ws, int row, string[] headers)
    {
        for (var c = 0; c < headers.Length; c++)
        {
            var cell = ws.Cell(row, c + 1);
            cell.Value = headers[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
        }
    }

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*kw(?=$|[^a-zA-Z])", RegexOptions.IgnoreCase)]
    private static partial Regex KwPattern();
}
