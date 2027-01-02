using TramHub.Core.Loyalty;
using TramHub.Core.Shared.Text;

namespace TramHub.Tests;

public static class TestIds
{
    /// <summary>Mã phiên hợp lệ có giờ bắt đầu = <paramref name="startLocal"/> (giờ Việt Nam).</summary>
    public static string For(DateTime startLocal, string suffix = "0123456789abcdef")
    {
        var secs = (long)(startLocal.AddHours(-7) - DateTime.UnixEpoch).TotalSeconds;
        return secs.ToString("x8") + suffix;
    }

    public static DateTime Sec(DateTime d) => new(d.Year, d.Month, d.Day, d.Hour, d.Minute, d.Second);
}

public class ClaimRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 10, 0, 0);
    internal static readonly DateTime Start = new(2026, 12, 7, 15, 5, 1);

    private static readonly StationCandidate Tram =
        new(10, 1, "Trạm sạc Lê Duẩn", "123 Lê Duẩn", "VinFast Le Duan 12762", 3858m);

    internal static ReceiptData Receipt(DateTime? start = null, decimal? kwh = 47.71m, decimal? tien = 184065m, string? id = null) => new()
    {
        LaPhieuSac = true,
        MaPhien = id ?? TestIds.For(Start),
        BatDau = TestIds.Sec(start ?? Start).AddSeconds(-(start ?? Start).Second), // ảnh chỉ có giờ:phút
        KetThuc = (start ?? Start).AddMinutes(40),
        Kwh = kwh,
        TongTien = tien,
        DiaChi = "Trạm sạc Lê Duẩn, 123 Lê Duẩn, Đà Nẵng",
    };

    internal static ClaimDecision Eval(ReceiptData r, Action<ClaimInputBuilder>? cfg = null)
    {
        var b = new ClaimInputBuilder();
        cfg?.Invoke(b);
        return ClaimRules.Evaluate(new ClaimInput
        {
            Receipt = r, Now = Now, Station = b.NoStation ? null : Tram, StationProblem = b.Problem,
            MaPhienDaTichDiem = b.Claimed, AnhDaGui = b.DupImage, Session = b.Session, KhachSuaTay = b.Edited,
            SoPhieuCuaKhachHomNay = b.Today, TrungGioPhieuKhac = b.Overlap, RateRules = b.Rates,
        });
    }

    public sealed class ClaimInputBuilder
    {
        public bool NoStation, Claimed, DupImage, Edited, Overlap;
        public string? Problem;
        public SessionFacts? Session;
        public int Today;
        public IReadOnlyList<PointRateRule>? Rates;
    }

    [Fact]
    public void Clean_receipt_without_excel_waits_for_reconciliation()
    {
        var d = Eval(Receipt());
        Assert.Equal(ClaimStatus.ChoDoiSoat, d.Status);
        Assert.Equal(47, d.DiemDuKien);
        Assert.Null(d.DiemCong);
        Assert.Equal(Start, d.BatDauTheoMa);
    }

    [Fact]
    public void Matching_excel_session_credits_points_from_excel_kwh()
    {
        var d = Eval(Receipt(), b => b.Session = new SessionFacts(5, Start, 47.73m));
        Assert.Equal(ClaimStatus.DaXacNhan, d.Status);
        Assert.Equal(47, d.DiemCong);
    }

    [Fact]
    public void Free_charging_session_still_earns_points()
    {
        var d = Eval(Receipt(kwh: 12.9m, tien: 0m), b => b.Session = new SessionFacts(5, Start, 12.9m));
        Assert.Equal(ClaimStatus.DaXacNhan, d.Status);
        Assert.Equal(12, d.DiemCong);
    }

    [Fact]
    public void Session_missing_excel_kwh_requires_review_and_never_credits_points()
    {
        var d = Eval(Receipt(), b => b.Session = new SessionFacts(5, Start, 0m, ThieuKwh: true));

        Assert.Equal(ClaimStatus.CanXemLai, d.Status);
        Assert.Null(d.DiemCong);
        Assert.Contains(d.CanXemLai, reason => reason.Contains("Excel chưa có số kWh"));
    }

    [Theory]
    [InlineData("claimed", "đã được gửi tích điểm")]
    [InlineData("dup", "Ảnh này đã được gửi")]
    [InlineData("nostation", "không thuộc trạm")]
    public void Hard_failures_reject(string kind, string expected)
    {
        var d = Eval(Receipt(), b =>
        {
            b.Claimed = kind == "claimed";
            b.DupImage = kind == "dup";
            b.NoStation = kind == "nostation";
        });
        Assert.True(d.BiTuChoi);
        Assert.Contains(d.LyDoTuChoi, l => l.Contains(expected));
    }

    [Fact]
    public void Not_a_receipt_or_bad_id_is_rejected()
    {
        Assert.True(Eval(Receipt() with { LaPhieuSac = false }).BiTuChoi);
        Assert.True(Eval(Receipt(id: "1234")).BiTuChoi);
    }

    [Fact]
    public void Too_old_or_future_session_is_rejected()
    {
        var old = Now.AddDays(-8);
        Assert.Contains(Eval(Receipt(start: old, id: TestIds.For(old))).LyDoTuChoi, l => l.Contains("quá 7 ngày"));
        var future = Now.AddHours(2);
        Assert.Contains(Eval(Receipt(start: future, id: TestIds.For(future))).LyDoTuChoi, l => l.Contains("không hợp lệ"));
    }

    [Fact]
    public void Time_on_image_not_matching_id_needs_review()
    {
        var d = Eval(Receipt(start: Start.AddMinutes(30)));
        Assert.Equal(ClaimStatus.CanXemLai, d.Status);
        Assert.Contains(d.CanXemLai, l => l.Contains("không khớp mã phiên"));
    }

    [Fact]
    public void Amount_not_matching_price_needs_review()
    {
        var d = Eval(Receipt(tien: 300000m));
        Assert.Equal(ClaimStatus.CanXemLai, d.Status);
        Assert.Contains(d.CanXemLai, l => l.Contains("đơn giá"));
    }

    [Fact]
    public void Excel_kwh_mismatch_needs_review_and_does_not_credit()
    {
        var d = Eval(Receipt(kwh: 60m, tien: null), b => b.Session = new SessionFacts(5, Start, 47.71m));
        Assert.Equal(ClaimStatus.CanXemLai, d.Status);
        Assert.Null(d.DiemCong);
    }

    [Fact]
    public void Edited_too_many_or_overlapping_needs_review()
    {
        Assert.Equal(ClaimStatus.CanXemLai, Eval(Receipt(), b => b.Edited = true).Status);
        Assert.Equal(ClaimStatus.CanXemLai, Eval(Receipt(), b => b.Today = 5).Status);
        Assert.Equal(ClaimStatus.CanXemLai, Eval(Receipt(), b => b.Overlap = true).Status);
    }

    [Fact]
    public void Station_matcher_uses_name_and_aliases()
    {
        var other = new StationCandidate(20, 2, "Trạm sạc Nguyễn Văn Linh", null, null, null);
        var list = new[] { Tram, other };
        Assert.Equal(10, Assert.Single(StationMatcher.Match("Trạm sạc Lê Duẩn - 123 Lê Duẩn, Đà Nẵng", list)).Id);
        Assert.Equal(10, Assert.Single(StationMatcher.Match("VINFAST LE DUAN 12762, Q. Hải Châu", list)).Id);
        Assert.Empty(StationMatcher.Match("Trạm sạc Hùng Vương", list));
        Assert.Empty(StationMatcher.Match("Lê", list)); // quá ngắn
    }

    [Fact]
    public void Compare_with_session_tolerates_small_differences()
    {
        var s = new SessionFacts(1, Start, 47.71m);
        Assert.Empty(ClaimRules.CompareWithSession(47.75m, Start.AddMinutes(1), s));
        Assert.Equal(2, ClaimRules.CompareWithSession(48m, Start.AddMinutes(5), s).Count);
    }
}

public class LoyaltyHelperTests
{
    [Fact]
    public void Receipt_json_is_parsed_from_ai_output()
    {
        var json = """
        ```json
        {"la_phieu_sac": true, "trang_thai": "Hoàn thành", "ngay": "01/12/2026", "gio_cam": "15:05", "gio_rut": "15:52",
         "dia_chi": "Trạm sạc Lê Duẩn", "ma_dich_vu": "6B0E7FADBA6C7A76B17649E7", "so_kwh": "47,71", "tong_tien": "184.065 đ", "tong_thanh_toan": 0}
        ```
        """;
        var r = ReceiptJson.Parse(json)!;
        Assert.True(r.LaPhieuSac);
        Assert.Equal("6B0E7FADBA6C7A76B17649E7", r.MaPhien);
        Assert.Equal(new DateTime(2026, 12, 1, 15, 5, 0), r.BatDau);
        Assert.Equal(new DateTime(2026, 12, 1, 15, 52, 0), r.KetThuc);
        Assert.Equal(47.71m, r.Kwh);
        Assert.Equal(184065m, r.TongTien);
        Assert.Equal(0m, r.ThanhToan);
        Assert.Null(ReceiptJson.Parse("không phải json"));
    }

    [Theory]
    [InlineData("47,71", "47.71")]
    [InlineData("184.065", "184065")]
    [InlineData("1.234,5", "1234.5")]
    [InlineData("12.5", "12.5")]
    public void Vietnamese_numbers(string raw, string expected) =>
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), ReceiptJson.ParseVnNumber(raw));

    [Fact]
    public void Masking_hides_personal_details()
    {
        Assert.Equal("Nguyễn V*** A***", Masking.Name("Nguyễn Văn An"));
        Assert.Equal("0912 *** 678", Masking.Phone("0912345678"));
    }

    [Fact]
    public void Redemption_codes_round_trip()
    {
        var code = RedemptionCode.New();
        Assert.Equal(8, code.Length);
        Assert.All(code, c => Assert.Contains(c, RedemptionCode.Alphabet));
        var shown = RedemptionCode.Display(code);
        Assert.Matches("^EV-[A-Z0-9]{4}-[A-Z0-9]{4}$", shown);
        Assert.Equal(code, RedemptionCode.Normalize(shown.ToLowerInvariant()));
        Assert.Equal(code, RedemptionCode.Normalize(code[..4] + " " + code[4..]));
        Assert.Null(RedemptionCode.Normalize("EV-0000-1111")); // 0, 1 không có trong bảng chữ
        Assert.Null(RedemptionCode.Normalize("ABC"));
    }

    [Fact]
    public void Points_are_floored()
    {
        Assert.Equal(47, PointRules.FromKwh(47.99m));
        Assert.Equal(0, PointRules.FromKwh(0.5m));
        Assert.Equal(0, PointRules.FromKwh(-3m));
    }

    [Fact]
    public void Point_rate_rules_split_minutes_across_windows_and_prioritize_station()
    {
        var rules = new List<PointRateRule>
        {
            new() { Id = 1, Ten = "Điện mặt trời", TuGio = new(9, 0, 0), DenGio = new(16, 0, 0), DiemMoiKwh = 1.5m, UuTien = 1, DangBat = true },
            new() { Id = 2, Ten = "Thấp điểm đêm", TuGio = new(22, 0, 0), DenGio = new(6, 0, 0), DiemMoiKwh = 2.0m, UuTien = 2, DangBat = true },
            new() { Id = 3, StationId = 10, Ten = "Ưu đãi riêng trạm 10", TuGio = new(9, 0, 0), DenGio = new(16, 0, 0), DiemMoiKwh = 2.0m, UuTien = 5, DangBat = true },
            new() { Id = 4, Ten = "Đã tắt", TuGio = new(0, 0, 0), DenGio = new(23, 59, 0), DiemMoiKwh = 5.0m, UuTien = 1, DangBat = false },
        };

        var day = new DateTime(2026, 12, 9, 0, 0, 0);
        // Sạc trọn trong khung điện mặt trời 10:00–11:00 (40 kWh × 1.5 = 60 điểm)
        Assert.Equal(60, PointRules.Calculate(40m, day.AddHours(10), day.AddHours(11), rules, stationId: 1));
        // Sạc giao khung 08:30–09:30: 30 phút thường (1.0) + 30 phút mặt trời (1.5) → hệ số TB 1.25 × 40 = 50 điểm
        Assert.Equal(50, PointRules.Calculate(40m, day.AddHours(8).AddMinutes(30), day.AddHours(9).AddMinutes(30), rules, stationId: 1));
        // Khung xuyên nửa đêm 23:00 → 01:00 hôm sau (20 kWh × 2.0 = 40 điểm)
        Assert.Equal(40, PointRules.Calculate(20m, day.AddHours(23), day.AddDays(1).AddHours(1), rules, stationId: 1));
        // Trạm 10 có khung riêng (2.0) ưu tiên hơn khung chung (1.5): 40 × 2.0 = 80 điểm
        Assert.Equal(80, PointRules.Calculate(40m, day.AddHours(10), day.AddHours(11), rules, stationId: 10));
        // Ngoài mọi khung giờ (17:00–18:00): mặc định 1 kWh = 1 điểm
        Assert.Equal(40, PointRules.Calculate(40m, day.AddHours(17), day.AddHours(18), rules, stationId: 1));
    }

    private static PointRateRule Muc(decimal diem, decimal? kw = null, DateTime? tu = null, DateTime? den = null) =>
        new() { Ten = "Mức", DiemMoiKwh = diem, CongSuatKw = kw, TuNgay = tu, DenNgay = den };   // 00:00–00:00 = cả ngày

    [Fact]
    public void Point_rate_follows_charger_power_from_excel_model()
    {
        PointRateRule[] rules = [Muc(0.5m, kw: 120), Muc(2m, kw: 20), Muc(1.5m)];
        var t = new DateTime(2027, 1, 5, 10, 0, 0);
        Assert.Equal(20, PointRules.Calculate(40m, t, t.AddHours(1), rules, 1, 1m, "SC_120kW_L_SAS"));
        Assert.Equal(80, PointRules.Calculate(40m, t, t.AddHours(1), rules, 1, 1m, "AC_20kW"));
        Assert.Equal(60, PointRules.Calculate(40m, t, t.AddHours(1), rules, 1, 1m, "SC_60kW_V3"));
        Assert.Equal(60, PointRules.Calculate(40m, t, t.AddHours(1), rules, 1));   // Excel không ghi loại trụ
        Assert.Equal(20, PointRules.Estimate(40m, t, t.AddHours(1), rules, 1));    // chưa đối soát: không hứa quá
    }

    [Fact]
    public void Point_rate_uses_charging_date_not_reconcile_date()
    {
        var doi = new DateTime(2027, 1, 5);
        var cu = Muc(2m);
        var moi = PointRates.DoiTuNgay(cu, Muc(0.5m), doi);
        PointRateRule[] rules = [moi, cu];
        Assert.Equal(doi.AddDays(-1), cu.DenNgay);
        Assert.Equal(80, PointRules.Calculate(40m, doi.AddHours(-3), doi.AddHours(-2), rules));
        Assert.Equal(20, PointRules.Calculate(40m, doi.AddHours(1), doi.AddHours(2), rules));
        // Sạc vắt qua nửa đêm ngày đổi mức: nửa mức cũ, nửa mức mới.
        Assert.Equal(50, PointRules.Calculate(40m, doi.AddHours(-1), doi.AddHours(1), rules));
        // Chương trình hết hạn thì về mặc định; đổi mức không kéo dài chương trình đã có ngày cuối.
        Assert.Equal(40, PointRules.Calculate(40m, doi.AddDays(3), null, [Muc(2m, den: doi)]));
        var ngan = Muc(2m, den: doi.AddDays(-10));
        PointRates.DoiTuNgay(ngan, Muc(1m), doi);
        Assert.Equal(doi.AddDays(-10), ngan.DenNgay);
    }

    [Fact]
    public void Claim_uses_model_of_excel_session_and_conservative_estimate_before()
    {
        PointRateRule[] rules = [Muc(0.5m, kw: 120), Muc(2m, kw: 60)];
        Assert.Equal(23, ClaimRulesTests.Eval(ClaimRulesTests.Receipt(), b => b.Rates = rules).DiemDuKien);
        Assert.Equal(95, ClaimRulesTests.Eval(ClaimRulesTests.Receipt(), b => { b.Rates = rules; b.Session = new SessionFacts(5, ClaimRulesTests.Start, 47.73m, Model: "SC_60kW_V3"); }).DiemCong);
    }

    [Fact]
    public void Rate_label_shows_charger_and_dates_and_hides_ended()
    {
        var nay = new DateTime(2027, 1, 2);
        Assert.Equal("cả ngày, trụ 120 kW, từ 05/01, đến 31/01", PointRates.PhamVi(Muc(1m, 120m, new(2027, 1, 5), new(2027, 1, 31)), nay));
        Assert.Equal("cả ngày", PointRates.PhamVi(Muc(1m, tu: nay), nay));
        Assert.DoesNotContain("9 điểm", TramHub.Core.Channels.Zalo.ZaloText.PointRateDescription([Muc(9m, den: nay.AddDays(-1))], nay));
    }
}
