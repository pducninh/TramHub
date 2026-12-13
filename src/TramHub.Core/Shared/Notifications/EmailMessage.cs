using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Text;
using System.Text.RegularExpressions;

namespace TramHub.Core.Shared.Notifications;

/// <summary>Hàng đợi email (cấp nền tảng). Tác vụ nền gửi qua SMTP, thử lại tối đa <see cref="EmailRules.MaxTries"/> lần.</summary>
public class EmailMessage
{
    public long Id { get; set; }
    public int? TenantId { get; set; }
    public string Den { get; set; } = string.Empty;
    public string TieuDe { get; set; } = string.Empty;
    public string NoiDungHtml { get; set; } = string.Empty;

    /// <summary>Loại thư (VD "chao-mung", "thanh-toan", "nhac-gia-han") — để thống kê / tra soát.</summary>
    public string Loai { get; set; } = string.Empty;
    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public DateTime? GuiLuc { get; set; }
    public DateTime? ThuLaiSau { get; set; }
    public int SoLanThu { get; set; }
    public string? LoiCuoi { get; set; }
}

public static partial class EmailRules
{
    public const int MaxTries = 5;

    public static bool IsValidAddress(string? email) =>
        !string.IsNullOrWhiteSpace(email) && email.Length <= 200 && AddressRegex().IsMatch(email.Trim());

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex AddressRegex();

    /// <summary>Thử lại sau 5, 15, 45 phút… (tăng gấp ba).</summary>
    public static DateTime NextTry(DateTime now, int soLanThu) => now.AddMinutes(5 * Math.Pow(3, Math.Max(0, soLanThu - 1)));

    /// <summary>
    /// Khung thư đơn giản, đọc tốt trên điện thoại: tiêu đề, các đoạn văn (chữ thường — tự mã hóa HTML),
    /// một nút hành động và chân thư.
    /// </summary>
    public static string Layout(string thuongHieu, string tieuDe, IEnumerable<string> doan, string? nutChu = null, string? nutLink = null, string? chanThu = null)
    {
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"vi\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"></head>");
        sb.Append("<body style=\"margin:0;background:#f4f6f8;font-family:Arial,Helvetica,sans-serif;color:#1f2937\">");
        sb.Append("<div style=\"max-width:560px;margin:0 auto;padding:16px\">");
        sb.Append($"<div style=\"font-weight:bold;color:#0f766e;font-size:18px;padding:8px 0\">{Enc(thuongHieu)}</div>");
        sb.Append("<div style=\"background:#fff;border-radius:12px;padding:20px;font-size:16px;line-height:1.5\">");
        sb.Append($"<h1 style=\"font-size:20px;margin:0 0 12px\">{Enc(tieuDe)}</h1>");
        foreach (var d in doan) sb.Append($"<p style=\"margin:0 0 12px\">{string.Join("<br>", d.Split('\n').Select(Enc))}</p>");
        if (!string.IsNullOrEmpty(nutChu) && !string.IsNullOrEmpty(nutLink))
            sb.Append($"<p style=\"margin:20px 0 8px\"><a href=\"{Enc(nutLink)}\" style=\"display:inline-block;background:#0f766e;color:#fff;text-decoration:none;padding:12px 22px;border-radius:8px;font-weight:bold\">{Enc(nutChu)}</a></p>");
        sb.Append("</div>");
        sb.Append($"<p style=\"font-size:12px;color:#6b7280;padding:8px 4px\">{Enc(chanThu ?? $"Thư tự động từ {thuongHieu}. Vui lòng không trả lời thư này.")}</p>");
        sb.Append("</div></body></html>");
        return sb.ToString();
    }

    // Giữ nguyên chữ tiếng Việt (mặc định bộ mã hóa đổi thành &#...; làm thư nặng gấp đôi).
    private static readonly HtmlEncoder Html = HtmlEncoder.Create(UnicodeRanges.All);
    private static string Enc(string s) => Html.Encode(s);
}
