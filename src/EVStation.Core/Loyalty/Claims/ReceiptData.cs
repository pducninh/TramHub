using System.Globalization;
using System.Text.Json;

using EVStation.Core.Shared;

namespace EVStation.Core.Loyalty;

/// <summary>Thông tin đọc được từ ảnh chụp màn hình "Lịch sử sạc".</summary>
public sealed record ReceiptData
{
    /// <summary>AI xác định ảnh có phải màn hình chi tiết phiên sạc không (null = không rõ).</summary>
    public bool? LaPhieuSac { get; init; }
    public string? TrangThai { get; init; }
    public string? MaPhien { get; init; }
    public DateTime? BatDau { get; init; }
    public DateTime? KetThuc { get; init; }
    public decimal? Kwh { get; init; }
    public decimal? TongTien { get; init; }
    public decimal? ThanhToan { get; init; }
    public string? DiaChi { get; init; }
}

/// <summary>Đổi JSON AI trả về (theo <see cref="ReceiptPrompt.Schema"/>) thành <see cref="ReceiptData"/>.</summary>
public static class ReceiptJson
{
    private static readonly string[] DateFormats = { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd" };
    private static readonly string[] TimeFormats = { "HH:mm", "H:mm", "HH:mm:ss", "H:mm:ss" };

    public static ReceiptData? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        json = StripFence(json);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;

            var ngay = ParseDate(Str(r, "ngay"));
            return new ReceiptData
            {
                LaPhieuSac = Bool(r, "la_phieu_sac"),
                TrangThai = Str(r, "trang_thai"),
                MaPhien = Str(r, "ma_dich_vu"),
                BatDau = Combine(ngay, Str(r, "gio_cam")),
                KetThuc = Combine(ngay, Str(r, "gio_rut")),
                Kwh = Num(r, "so_kwh"),
                TongTien = Num(r, "tong_tien"),
                ThanhToan = Num(r, "tong_thanh_toan"),
                DiaChi = Str(r, "dia_chi"),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string StripFence(string s)
    {
        s = s.Trim();
        if (!s.StartsWith("```")) return s;
        var first = s.IndexOf('\n');
        var last = s.LastIndexOf("```", StringComparison.Ordinal);
        return first > 0 && last > first ? s[(first + 1)..last].Trim() : s;
    }

    private static string? Str(JsonElement r, string name) =>
        r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim() : null;

    private static bool? Bool(JsonElement r, string name) =>
        r.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        } : null;

    internal static decimal? Num(JsonElement r, string name)
    {
        if (!r.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d)) return d;
        if (v.ValueKind != JsonValueKind.String) return null;
        return ParseVnNumber(v.GetString());
    }

    /// <summary>"47,71" → 47.71; "184.065" → 184065; "184.065 đ" → 184065.</summary>
    public static decimal? ParseVnNumber(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = new string(s.Where(c => char.IsDigit(c) || c is '.' or ',').ToArray());
        if (t.Length == 0) return null;
        if (System.Text.RegularExpressions.Regex.IsMatch(t, @"^\d{1,3}(\.\d{3})+$")) t = t.Replace(".", "");
        else if (t.Contains(',') && !t.Contains('.')) t = t.Replace(',', '.');
        else if (t.Contains(',') && t.Contains('.')) t = t.Replace(".", "").Replace(',', '.');
        return decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private static DateTime? ParseDate(string? s) =>
        s != null && DateTime.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : null;

    private static DateTime? Combine(DateTime? date, string? time)
    {
        if (date == null || time == null) return null;
        return DateTime.TryParseExact(time, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
            ? date.Value.Add(t.TimeOfDay) : null;
    }
}

/// <summary>Câu lệnh và lược đồ JSON dùng chung cho mọi nhà cung cấp AI.</summary>
public static class ReceiptPrompt
{
    public const string Instruction =
        "Đây là ảnh chụp màn hình ứng dụng sạc xe điện (VinFast), mục \"Lịch sử sạc\" – chi tiết một phiên sạc.\n" +
        "Hãy đọc ĐÚNG những gì hiển thị trên ảnh và trả về JSON theo lược đồ đã cho. Quy tắc:\n" +
        "- la_phieu_sac: true nếu ảnh là màn hình chi tiết một phiên sạc, false nếu không phải.\n" +
        "- trang_thai: dòng tiêu đề trạng thái (ví dụ dòng in đậm phía trên cùng).\n" +
        "- ngay: ngày của phiên sạc, định dạng dd/MM/yyyy (ảnh có thể ghi kiểu \"1 Th12, 2026\" nghĩa là ngày 1 tháng 12 năm 2026).\n" +
        "- gio_cam, gio_rut: giờ bắt đầu và kết thúc ở dòng \"Cắm sạc từ\", định dạng HH:mm.\n" +
        "- dia_chi: toàn bộ nội dung dòng \"Địa chỉ\".\n" +
        "- ma_dich_vu: chuỗi ở dòng \"Mã dịch vụ\", chép chính xác từng ký tự.\n" +
        "- so_kwh: số ở dòng \"Số điện đã sạc\" (số thập phân, dấu phẩy trên ảnh là dấu thập phân).\n" +
        "- tong_tien: số tiền ở dòng \"Tổng\" (trước khuyến mãi), đơn vị đồng, dấu chấm trên ảnh là phân cách hàng nghìn.\n" +
        "- tong_thanh_toan: số tiền ở dòng \"Tổng thanh toán\".\n" +
        "Trường nào không nhìn thấy rõ thì để null — tuyệt đối không đoán hay tự điền.";

    /// <summary>Lược đồ JSON (dạng JSON Schema) — dùng cho structured output.</summary>
    public const string Schema = """
    {
      "type": "object",
      "properties": {
        "la_phieu_sac": { "type": "boolean" },
        "trang_thai": { "type": ["string", "null"] },
        "ngay": { "type": ["string", "null"] },
        "gio_cam": { "type": ["string", "null"] },
        "gio_rut": { "type": ["string", "null"] },
        "dia_chi": { "type": ["string", "null"] },
        "ma_dich_vu": { "type": ["string", "null"] },
        "so_kwh": { "type": ["number", "null"] },
        "tong_tien": { "type": ["number", "null"] },
        "tong_thanh_toan": { "type": ["number", "null"] }
      },
      "required": ["la_phieu_sac", "trang_thai", "ngay", "gio_cam", "gio_rut", "dia_chi", "ma_dich_vu", "so_kwh", "tong_tien", "tong_thanh_toan"],
      "additionalProperties": false
    }
    """;

    /// <summary>Việc AI cần làm — gửi cho bộ gọi AI dùng chung của nền tảng.</summary>
    public static readonly AiVisionTask AiTask = new("phieu_sac", Instruction, Schema,
        ["la_phieu_sac", "trang_thai", "ngay", "gio_cam", "gio_rut", "dia_chi", "ma_dich_vu", "so_kwh", "tong_tien", "tong_thanh_toan"]);
}
