using System.Globalization;
using System.Text;

namespace TramHub.Core.Shared.Text;

public static class TextNormalizer
{
    /// <summary>Bỏ dấu tiếng Việt, chữ thường, chỉ giữ chữ và số. "Tổng Điện (kWh)" → "tongdienkwh".</summary>
    public static string Key(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        var d = s.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    /// <summary>Chuẩn hóa số điện thoại VN: bỏ ký tự thừa, +84/84 → 0. Trả null nếu không hợp lệ.</summary>
    public static string? Phone(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("84") && digits.Length == 11) digits = "0" + digits[2..];
        if (digits.Length != 10 || digits[0] != '0') return null;
        return digits;
    }

    /// <summary>Tạo slug URL sạch từ tên tiếng Việt: "Trạm Sạc Hồng Thanh" → "tram-sac-hong-thanh".</summary>
    public static string Slug(string? raw, int maxLength = 80)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var d = raw.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        var lastDash = true;
        foreach (var c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
                lastDash = false;
            }
            else if (!lastDash)
            {
                sb.Append('-');
                lastDash = true;
            }
            if (sb.Length >= maxLength) break;
        }
        return sb.ToString().Trim('-');
    }
}
