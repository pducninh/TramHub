using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TramHub.Core.Shared.Billing;

public sealed record BillingCycle(int SoThang, decimal PhanTramGiam);

/// <summary>Dịch vụ thêm tính tiền theo đơn vị (khoang rửa xe, trạm có POS…).</summary>
public sealed record BillingAddon(string MoTa, string DonVi, int SoLuong, decimal DonGiaThang);

public sealed record InvoiceQuote(
    IReadOnlyList<InvoiceLine> Lines,
    decimal TienTruocGiam,
    decimal PhanTramGiam,
    decimal TienGiam,
    decimal ThueSuatPhanTram,
    decimal TienThue,
    decimal TongTien);

/// <summary>Tính tiền gói, kỳ trả trước, số hóa đơn và khớp nội dung chuyển khoản — thuần, test được.</summary>
public static partial class BillingRules
{
    public const string DefaultCycles = "1:0;3:0;6:5;12:15;24:25";
    public const string MaPrefix = "TH";

    public static IReadOnlyList<BillingCycle> ParseCycles(string? s)
    {
        var list = new List<BillingCycle>();
        foreach (var part in (s ?? "").Split([';', ',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var kv = part.Split(':', StringSplitOptions.TrimEntries);
            if (!int.TryParse(kv[0], out var thang) || thang is < 1 or > 36) continue;
            decimal giam = 0;
            if (kv.Length > 1 && !decimal.TryParse(kv[1].Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out giam)) continue;
            if (giam is < 0 or > 90) continue;
            if (list.Any(x => x.SoThang == thang)) continue;
            list.Add(new BillingCycle(thang, giam));
        }
        if (list.Count == 0) list.Add(new BillingCycle(1, 0));
        return list.OrderBy(x => x.SoThang).ToList();
    }

    public static string FormatCycles(IEnumerable<BillingCycle> cycles) =>
        string.Join(";", cycles.Select(c => $"{c.SoThang}:{c.PhanTramGiam.ToString("0.##", CultureInfo.InvariantCulture)}"));

    /// <summary>
    /// Báo giá: gói × số trạm × số tháng + dịch vụ thêm; giảm theo kỳ rồi làm tròn đến 1.000 đ; cộng thuế GTGT (nếu có).
    /// </summary>
    public static InvoiceQuote Quote(Plan plan, int soTram, IEnumerable<BillingAddon> addons, int soThang,
        decimal phanTramGiam, decimal thueSuatPhanTram, decimal giamThem = 0)
    {
        soTram = Math.Max(1, soTram);
        soThang = Math.Max(1, soThang);
        var lines = new List<InvoiceLine>
        {
            new($"Gói {plan.Ten}", soTram, "trạm", plan.GiaTramThang, soThang, plan.GiaTramThang * soTram * soThang),
        };
        foreach (var a in addons.Where(a => a.SoLuong > 0 && a.DonGiaThang > 0))
            lines.Add(new InvoiceLine(a.MoTa, a.SoLuong, a.DonVi, a.DonGiaThang, soThang, a.DonGiaThang * a.SoLuong * soThang));

        var truoc = lines.Sum(l => l.ThanhTien);
        var sauGiam = RoundThousand(truoc * (100 - phanTramGiam) / 100m) - Math.Max(0, giamThem);
        if (sauGiam < 0) sauGiam = 0;
        var thue = Math.Round(sauGiam * thueSuatPhanTram / 100m, 0, MidpointRounding.AwayFromZero);
        return new InvoiceQuote(lines, truoc, phanTramGiam, truoc - sauGiam, thueSuatPhanTram, thue, sauGiam + thue);
    }

    public static decimal RoundThousand(decimal v) => Math.Round(v / 1000m, 0, MidpointRounding.AwayFromZero) * 1000m;

    public static string InvoiceCode(long id) => $"{MaPrefix}{id:D6}";

    /// <summary>
    /// Tìm số hóa đơn trong nội dung chuyển khoản. Ngân hàng hay chèn tiền tố, đổi chữ hoa/thường, thêm dấu cách hoặc gạch:
    /// "MBVCB.123.TH 000123.CT tu..." → "TH000123".
    /// </summary>
    public static string? ExtractInvoiceCode(string? noiDung)
    {
        if (string.IsNullOrWhiteSpace(noiDung)) return null;
        var m = CodeRegex().Match(noiDung.ToUpperInvariant());
        return m.Success && long.TryParse(m.Groups[1].Value, out var n) ? InvoiceCode(n) : null;
    }

    // Trước "TH" không phải chữ cái (tránh "BOTH000123"); sau đó 6–9 chữ số, có thể chen dấu cách / gạch / chấm.
    [GeneratedRegex(@"(?<![A-Z])TH[\s\-_.]*(\d{6,9})(?!\d)")]
    private static partial Regex CodeRegex();

    /// <summary>Trạng thái hóa đơn sau khi đã trả <paramref name="daTra"/> (chấp nhận thiếu tối đa <paramref name="choPhepThieu"/>).</summary>
    public static InvoiceStatus StatusAfterPayment(decimal tongTien, decimal daTra, decimal choPhepThieu) =>
        daTra >= tongTien - Math.Max(0, choPhepThieu) ? InvoiceStatus.DaThanhToan
        : daTra > 0 ? InvoiceStatus.MotPhan
        : InvoiceStatus.ChoThanhToan;

    public static string Money(decimal v) => v.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + " đ";

    public static string KyLabel(int soThang) => soThang % 12 == 0 ? $"{soThang / 12} năm" : $"{soThang} tháng";

    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string SerializeLines(IEnumerable<InvoiceLine> lines) => JsonSerializer.Serialize(lines, Json);

    public static IReadOnlyList<InvoiceLine> ParseLines(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<InvoiceLine>>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }
}
