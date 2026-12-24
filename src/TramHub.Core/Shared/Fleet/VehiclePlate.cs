using System.Text;
using System.Text.RegularExpressions;

namespace TramHub.Core.Shared.Fleet;

/// <summary>
/// Biển số xe Việt Nam: lưu dạng chuẩn hóa (chữ hoa, chỉ chữ + số: "51K12345") để so khớp,
/// hiển thị dạng quen thuộc ("51K-123.45"). Biển số là khóa nhận diện xe (không dùng SĐT).
/// </summary>
public static partial class VehiclePlate
{
    public const int MaxLength = 12;

    /// <summary>"51k-123.45" / "51K 12345" / "29LD-123.45" / "59-X3 123.45" → "51K12345"…; không hợp lệ → null.</summary>
    public static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw.Trim())
        {
            var c = ch == 'Đ' || ch == 'đ' ? 'D' : char.ToUpperInvariant(ch);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9') sb.Append(c);
        }
        var s = sb.ToString();
        return Pattern().IsMatch(s) ? s : null;
    }

    /// <summary>Dạng hiển thị: "51K12345" → "51K-123.45", "30A1234" → "30A-1234", "59X312345" → "59X3-123.45".</summary>
    public static string Format(string? normalized)
    {
        if (string.IsNullOrEmpty(normalized)) return string.Empty;
        var m = Pattern().Match(normalized);
        if (!m.Success) return normalized;
        var series = m.Groups["tinh"].Value + m.Groups["seri"].Value;
        var so = m.Groups["so"].Value;
        if (so.Length == 6) // xe máy: chữ số seri đứng trước 5 số
        {
            series += so[0];
            so = so[1..];
        }
        if (so.Length == 5) so = so[..3] + "." + so[3..];
        return $"{series}-{so}";
    }

    /// <summary>Che bớt biển số khi hiện cho người khác: "51K-123.45" → "51K-***.45".</summary>
    public static string Mask(string? normalized)
    {
        var f = Format(normalized);
        var dash = f.IndexOf('-');
        if (dash < 0 || f.Length - dash <= 3) return f;
        var tailLen = f.Contains('.') ? 3 : 2;
        return f[..(dash + 1)] + "***" + f[^tailLen..];
    }

    // 2 số tỉnh + 1–2 chữ seri + 4–6 số (6 số = xe máy có chữ số seri). Tổng 7–10 ký tự.
    [GeneratedRegex(@"^(?<tinh>\d{2})(?<seri>[A-Z]{1,2})(?<so>\d{4,6})$")]
    private static partial Regex Pattern();
}
