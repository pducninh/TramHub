using System.Security.Cryptography;

namespace TramHub.Core.Loyalty;

/// <summary>Quy đổi điểm của module tích điểm sạc.</summary>
public static class PointRules
{
    public const decimal DefaultRate = 1m;

    /// <summary>Mặc định: 1 kWh = 1 điểm, làm tròn xuống. Khách được miễn phí sạc vẫn tích điểm.</summary>
    public static int FromKwh(decimal kwh) => kwh <= 0 ? 0 : (int)Math.Floor(kwh);

    /// <summary>
    /// Tính điểm theo các khung giờ cấu hình của chủ đầu tư / trạm:
    /// - Không có khung giờ bật (hoặc thiếu giờ bắt đầu) → mặc định 1 kWh = 1 điểm.
    /// - Có cả giờ bắt đầu &amp; kết thúc → chia tỷ lệ theo từng phút nằm trong từng khung giờ (chống lách giờ).
    /// - Khung giờ riêng của trạm ưu tiên hơn khung giờ chung của chủ đầu tư, sau đó theo UuTien nhỏ hơn.
    /// </summary>
    /// - <paramref name="heSo"/>: hệ số doanh nghiệp (tài xế đội xe đã đăng ký) nhân thêm sau khung giờ; ≤ 1 = không thưởng.
    /// - <paramref name="model"/>: cột "Model Trụ" của phiên trong Excel — mức điểm riêng theo loại trụ chỉ áp khi đọc được công suất.
    /// - Mức điểm xét theo ngày giờ SẠC (<see cref="PointRateRule.TuNgay"/> / DenNgay): đổi mức không ảnh hưởng phiên cũ.
    public static int Calculate(decimal kwh, DateTime? batDau, DateTime? ketThuc, IReadOnlyList<PointRateRule>? rules, int? stationId = null, decimal heSo = 1m, string? model = null)
    {
        if (kwh <= 0) return 0;
        var bonus = heSo > 1m ? heSo : 1m;
        if (batDau == null || rules == null || rules.Count == 0) return FromKwh(kwh * bonus);

        var applicable = OrderApplicable(rules, stationId, ChargingStats.ParseRatedPowerKw(model));
        if (applicable.Count == 0) return FromKwh(kwh * bonus);

        var start = batDau.Value;
        if (ketThuc is DateTime end && end > start)
        {
            var totalMinutes = (int)Math.Round((end - start).TotalMinutes);
            if (totalMinutes is >= 1 and <= 1440)
            {
                decimal sumRate = 0m;
                for (var i = 0; i < totalMinutes; i++)
                {
                    sumRate += RateAt(start.AddMinutes(i), applicable);
                }
                var avgRate = sumRate / totalMinutes;
                return (int)Math.Floor(kwh * avgRate * bonus);
            }
        }

        var rate = RateAt(start, applicable);
        return (int)Math.Floor(kwh * rate * bonus);
    }

    /// <summary>
    /// Điểm dự kiến khi CHƯA có phiên trong Excel (phiếu không ghi loại trụ): lấy mức thấp nhất trong các loại trụ
    /// để không hứa quá số điểm khách nhận được.
    /// </summary>
    public static int Estimate(decimal kwh, DateTime? batDau, DateTime? ketThuc, IReadOnlyList<PointRateRule>? rules, int? stationId = null, decimal heSo = 1m)
    {
        var diem = Calculate(kwh, batDau, ketThuc, rules, stationId, heSo);
        foreach (var kw in (rules ?? []).Where(r => r.CongSuatKw != null).Select(r => r.CongSuatKw!.Value).Distinct())
            diem = Math.Min(diem, Calculate(kwh, batDau, ketThuc, rules, stationId, heSo, kw.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "kW"));
        return diem;
    }

    public static List<PointRateRule> OrderApplicable(IReadOnlyList<PointRateRule> rules, int? stationId, decimal? congSuatKw = null) =>
        ThuTuXet(rules.Where(r => r.DangBat && r.DiemMoiKwh > 0 && (r.StationId == null || (stationId != null && r.StationId == stationId))
                         && (r.CongSuatKw == null || r.CongSuatKw == congSuatKw)))
            .ToList();

    /// <summary>Thứ tự xét mức điểm — bảng mức điểm trong thể lệ hiện đúng thứ tự này.</summary>
    public static IEnumerable<PointRateRule> ThuTuXet(IEnumerable<PointRateRule> rules) =>
        rules.OrderByDescending(r => r.StationId != null) // riêng trạm ưu tiên hơn chung chủ đầu tư
            .ThenByDescending(r => r.CongSuatKw != null) // rồi tới mức riêng cho loại trụ
            .ThenBy(r => r.UuTien)
            .ThenBy(r => r.Id);

    public static decimal RateAt(DateTime luc, IReadOnlyList<PointRateRule> orderedRules)
    {
        foreach (var r in orderedRules)
            if (PointRates.HieuLuc(r, luc) && Contains(luc.TimeOfDay, r.TuGio, r.DenGio))
                return r.DiemMoiKwh;
        return DefaultRate;
    }

    public static bool Contains(TimeSpan time, TimeSpan from, TimeSpan to) =>
        from == to ? true
        : from < to ? time >= from && time < to
        : time >= from || time < to; // khung xuyên nửa đêm (VD 22:00 → 06:00)
}

/// <summary>Mã khuyến mãi 8 ký tự, bỏ các ký tự dễ nhầm (0/O, 1/I/L).</summary>
public static class RedemptionCode
{
    public const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    public const int Length = 8;

    public static string New()
    {
        Span<char> c = stackalloc char[Length];
        for (var i = 0; i < Length; i++) c[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return new string(c);
    }

    /// <summary>"ABCD2345" → "EV-ABCD-2345".</summary>
    public static string Display(string code) => code.Length == Length ? $"EV-{code[..4]}-{code[4..]}" : code;

    /// <summary>Chấp nhận "ev-abcd-2345", "ABCD 2345", "EVABCD2345"… Trả null nếu không hợp lệ.</summary>
    public static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = new string(raw.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (s.StartsWith("EV") && s.Length == Length + 2) s = s[2..];
        if (s.Length != Length || s.Any(ch => !Alphabet.Contains(ch))) return null;
        return s;
    }
}
