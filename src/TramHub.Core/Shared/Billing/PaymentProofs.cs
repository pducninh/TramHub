using System.Globalization;
using System.Text.Json;

namespace TramHub.Core.Shared.Billing;

public enum PaymentProofStatus
{
    /// <summary>Ảnh khớp hóa đơn → gói đã mở tạm, chờ Super Admin đối soát.</summary>
    TamKichHoat = 1,
    /// <summary>Ảnh không khớp / AI không đọc được → chờ Super Admin xem, KHÔNG mở tạm.</summary>
    ChoXuLy = 2,
    DaXacNhan = 3,
    TuChoi = 4,
    /// <summary>Hết hạn mở tạm mà chưa đối soát xong — gói trở về trạng thái thật.</summary>
    HetHan = 5,
}

/// <summary>Ảnh chụp màn hình chuyển khoản chủ đầu tư gửi cho một hóa đơn gói dịch vụ.</summary>
public class PaymentProof : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public long InvoiceId { get; set; }

    /// <summary>Đường dẫn tương đối trong thư mục lưu trữ (ngoài wwwroot), chỉ xem qua action có kiểm quyền.</summary>
    public string AnhPath { get; set; } = string.Empty;
    /// <summary>SHA-256 (hex) nội dung ảnh gốc — chặn gửi lại cùng một ảnh.</summary>
    public string AnhSha256 { get; set; } = string.Empty;

    public decimal? SoTienDoc { get; set; }
    public string? NoiDungDoc { get; set; }
    public string? SoTaiKhoanDoc { get; set; }
    public string? MaGiaoDichDoc { get; set; }
    public string? AiNhaCungCap { get; set; }
    /// <summary>Kết quả kiểm (các lý do không khớp, cách nhau "; "). Trống = khớp.</summary>
    public string? KetQuaKiem { get; set; }

    public PaymentProofStatus TrangThai { get; set; }
    /// <summary>Ngày cuối được mở tạm (chỉ khi <see cref="PaymentProofStatus.TamKichHoat"/>).</summary>
    public DateTime? TamKichHoatDen { get; set; }
    /// <summary>Super Admin đánh dấu gian lận khi từ chối → chủ đầu tư không được mở tạm nữa.</summary>
    public bool LaGianLan { get; set; }

    public DateTime GuiLuc { get; set; } = DateTime.Now;
    public string? NguoiGui { get; set; }
    public DateTime? XuLyLuc { get; set; }
    public string? NguoiXuLy { get; set; }
    public string? LyDo { get; set; }

    public Invoice? Invoice { get; set; }

    public bool DangMo => TrangThai is PaymentProofStatus.TamKichHoat or PaymentProofStatus.ChoXuLy;
}

/// <summary>Những gì AI đọc được trên ảnh chuyển khoản.</summary>
public sealed record PaymentProofData(bool LaChuyenKhoan, bool ThanhCong, decimal? SoTien, string? NoiDung, string? SoTaiKhoanNhan, string? MaGiaoDich);

public static class PaymentProofPrompt
{
    public const string Instruction =
        "Đây là ảnh chụp màn hình ứng dụng ngân hàng / ví điện tử sau khi chuyển khoản.\n" +
        "Hãy đọc ĐÚNG những gì hiển thị trên ảnh và trả về JSON theo lược đồ đã cho. Quy tắc:\n" +
        "- la_chuyen_khoan: true nếu ảnh là màn hình kết quả / chi tiết MỘT giao dịch chuyển tiền, false nếu không phải.\n" +
        "- thanh_cong: true chỉ khi ảnh ghi rõ giao dịch thành công (\"Thành công\", \"Chuyển tiền thành công\", \"Giao dịch thành công\"…).\n" +
        "- so_tien: số tiền đã chuyển, đơn vị đồng (dấu chấm / phẩy trên ảnh là phân cách hàng nghìn).\n" +
        "- noi_dung: toàn bộ dòng nội dung / lời nhắn chuyển khoản, chép chính xác.\n" +
        "- so_tai_khoan_nhan: số tài khoản NGƯỜI NHẬN (chỉ chữ số; ảnh che bớt số thì chép đúng phần hiện, ký tự bị che thay bằng *).\n" +
        "- ma_giao_dich: mã giao dịch / số tham chiếu nếu có.\n" +
        "Trường nào không nhìn thấy rõ thì để null — tuyệt đối không đoán hay tự điền.";

    public const string Schema = """
    {
      "type": "object",
      "properties": {
        "la_chuyen_khoan": { "type": "boolean" },
        "thanh_cong": { "type": "boolean" },
        "so_tien": { "type": ["number", "null"] },
        "noi_dung": { "type": ["string", "null"] },
        "so_tai_khoan_nhan": { "type": ["string", "null"] },
        "ma_giao_dich": { "type": ["string", "null"] }
      },
      "required": ["la_chuyen_khoan", "thanh_cong", "so_tien", "noi_dung", "so_tai_khoan_nhan", "ma_giao_dich"],
      "additionalProperties": false
    }
    """;

    public static readonly AiVisionTask AiTask = new("chuyen_khoan", Instruction, Schema,
        ["la_chuyen_khoan", "thanh_cong", "so_tien", "noi_dung", "so_tai_khoan_nhan", "ma_giao_dich"]);

    public static PaymentProofData? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        json = json.Trim();
        if (json.StartsWith("```"))
        {
            var a = json.IndexOf('{');
            var b = json.LastIndexOf('}');
            if (a < 0 || b <= a) return null;
            json = json[a..(b + 1)];
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;
            return new PaymentProofData(Bool(r, "la_chuyen_khoan"), Bool(r, "thanh_cong"), Num(r, "so_tien"),
                Str(r, "noi_dung"), Str(r, "so_tai_khoan_nhan"), Str(r, "ma_giao_dich"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool Bool(JsonElement r, string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;

    private static string? Str(JsonElement r, string k) =>
        r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString()!.Trim() : null;

    private static decimal? Num(JsonElement r, string k)
    {
        if (!r.TryGetProperty(k, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d)) return d;
        if (v.ValueKind == JsonValueKind.String)
        {
            var digits = new string((v.GetString() ?? "").Where(char.IsAsciiDigit).ToArray());
            if (decimal.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var x)) return x;
        }
        return null;
    }
}

/// <summary>Quy tắc thuần cho "mở tạm gói khi gửi ảnh chuyển khoản".</summary>
public static class PaymentProofRules
{
    /// <summary>Số ngày làm việc (thứ Hai – thứ Sáu) mở tạm chờ đối soát.</summary>
    public const int SoNgayLamViec = 3;
    public const int SoAnhToiDaMoiHoaDon = 3;
    /// <summary>Lần mở tạm trước không thành trong chừng ấy ngày thì không tự mở tạm nữa.</summary>
    public const int SoNgayChanMoTamLai = 90;

    /// <summary>Ngày cuối được mở tạm: cộng <see cref="SoNgayLamViec"/> ngày làm việc kể từ hôm nay (bỏ thứ Bảy, Chủ nhật).</summary>
    public static DateTime HanMoTam(DateTime now)
    {
        var d = now.Date;
        var added = 0;
        while (added < SoNgayLamViec)
        {
            d = d.AddDays(1);
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) added++;
        }
        return d;
    }

    /// <summary>Các điểm KHÔNG khớp giữa ảnh và hóa đơn. Rỗng = khớp đủ (số tiền, nội dung có mã hóa đơn, tài khoản nhận, thành công).</summary>
    public static List<string> Check(PaymentProofData? d, Invoice inv, BillingSettings s)
    {
        var errors = new List<string>();
        if (d == null) { errors.Add("Không đọc được ảnh"); return errors; }
        if (!d.LaChuyenKhoan) { errors.Add("Ảnh không phải màn hình chuyển khoản"); return errors; }
        if (!d.ThanhCong) errors.Add("Ảnh không ghi giao dịch thành công");
        if (d.SoTien is not decimal tien) errors.Add("Không đọc được số tiền");
        else if (tien + s.TienThieuChoPhep < inv.ConThieu) errors.Add($"Số tiền {BillingRules.Money(tien)} ít hơn số cần trả {BillingRules.Money(inv.ConThieu)}");
        if (inv.Ma == null || BillingRules.ExtractInvoiceCode(d.NoiDung) != inv.Ma) errors.Add($"Nội dung chuyển khoản không có mã {inv.Ma}");
        if (!AccountMatches(d.SoTaiKhoanNhan, s.SoTaiKhoan)) errors.Add("Tài khoản nhận không khớp tài khoản của nền tảng");
        return errors;
    }

    /// <summary>
    /// Số tài khoản trên ảnh khớp tài khoản nhận: các chữ số hiện ra phải trùng đúng vị trí (ngân hàng hay che giữa bằng *),
    /// hiện ít nhất 4 chữ số và cùng độ dài.
    /// </summary>
    public static bool AccountMatches(string? docDuoc, string? taiKhoan)
    {
        if (string.IsNullOrWhiteSpace(docDuoc) || string.IsNullOrWhiteSpace(taiKhoan)) return false;
        var read = new string(docDuoc.Where(c => char.IsAsciiDigit(c) || c is '*' or 'x' or 'X' or '•').ToArray());
        var acct = new string(taiKhoan.Where(char.IsAsciiDigit).ToArray());
        if (read.Length != acct.Length) return false;
        var shown = 0;
        for (var i = 0; i < acct.Length; i++)
        {
            if (!char.IsAsciiDigit(read[i])) continue;
            if (read[i] != acct[i]) return false;
            shown++;
        }
        return shown >= Math.Min(4, acct.Length);
    }

    public static string Label(PaymentProofStatus s) => s switch
    {
        PaymentProofStatus.TamKichHoat => "Đã mở tạm – chờ đối soát",
        PaymentProofStatus.ChoXuLy => "Chờ kiểm tra",
        PaymentProofStatus.DaXacNhan => "Đã xác nhận",
        PaymentProofStatus.TuChoi => "Bị từ chối",
        PaymentProofStatus.HetHan => "Hết hạn mở tạm",
        _ => s.ToString(),
    };

    public static string Badge(PaymentProofStatus s) => s switch
    {
        PaymentProofStatus.TamKichHoat => "text-bg-info",
        PaymentProofStatus.ChoXuLy => "text-bg-warning",
        PaymentProofStatus.DaXacNhan => "text-bg-success",
        PaymentProofStatus.TuChoi => "text-bg-danger",
        _ => "text-bg-secondary",
    };
}
