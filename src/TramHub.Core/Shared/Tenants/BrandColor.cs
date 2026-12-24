using System.Globalization;
using System.Text.RegularExpressions;

namespace TramHub.Core.Shared;

/// <summary>
/// Màu thương hiệu riêng của chủ đầu tư trên các trang khách mang tên chủ đầu tư (/s/{slug}, /goi-mon).
/// Quy tắc: chỉ nhận mã "#rrggbb"; màu quá nhạt tự làm đậm đến khi chữ trắng trên nền màu đạt tương phản ≥ 4.5 (WCAG AA),
/// để chủ trạm không thể chọn màu khiến khách đọc không được. Vàng sạc (nút chính phía khách) KHÔNG đổi theo màu này.
/// </summary>
public static class BrandColor
{
    /// <summary>Tương phản tối thiểu giữa chữ trắng và màu thương hiệu.</summary>
    public const double MinContrast = 4.5;

    private static readonly Regex Hex = new("^#?([0-9a-fA-F]{6}|[0-9a-fA-F]{3})$", RegexOptions.Compiled);

    /// <summary>Chuẩn hóa về "#rrggbb" chữ thường; null khi trống hoặc sai định dạng.</summary>
    public static string? Normalize(string? input)
    {
        var s = input?.Trim();
        if (string.IsNullOrEmpty(s)) return null;
        var m = Hex.Match(s);
        if (!m.Success) return null;
        var h = m.Groups[1].Value.ToLowerInvariant();
        if (h.Length == 3) h = string.Concat(h.Select(c => $"{c}{c}"));
        return "#" + h;
    }

    /// <summary>Chuẩn hóa rồi làm đậm dần (giữ sắc độ) cho đến khi đạt <see cref="MinContrast"/> với chữ trắng.</summary>
    public static string? Readable(string? input)
    {
        var hex = Normalize(input);
        if (hex == null) return null;
        var (r, g, b) = Rgb(hex);
        for (var i = 0; i < 40 && ContrastWithWhite(r, g, b) < MinContrast; i++)
            (r, g, b) = (Scale(r, .93), Scale(g, .93), Scale(b, .93));
        return ToHex(r, g, b);
    }

    /// <summary>Bộ màu suy ra từ màu thương hiệu (đã qua <see cref="Readable"/>): chính, khi rê chuột, đậm, nền nhạt, "r, g, b".</summary>
    public static BrandPalette? Palette(string? input)
    {
        var main = Readable(input);
        if (main == null) return null;
        var (r, g, b) = Rgb(main);
        return new BrandPalette(
            main,
            ToHex(Scale(r, .85), Scale(g, .85), Scale(b, .85)),
            ToHex(Scale(r, .72), Scale(g, .72), Scale(b, .72)),
            ToHex(Mix(r, .1), Mix(g, .1), Mix(b, .1)),
            $"{r}, {g}, {b}");
    }

    /// <summary>Tỷ lệ tương phản giữa chữ trắng và màu (1–21).</summary>
    public static double ContrastWithWhite(string hex)
    {
        var (r, g, b) = Rgb(Normalize(hex) ?? throw new ArgumentException("Mã màu không hợp lệ.", nameof(hex)));
        return ContrastWithWhite(r, g, b);
    }

    private static double ContrastWithWhite(int r, int g, int b) => 1.05 / (Luminance(r, g, b) + .05);

    private static double Luminance(int r, int g, int b) => .2126 * Lin(r) + .7152 * Lin(g) + .0722 * Lin(b);

    private static double Lin(int c)
    {
        var s = c / 255.0;
        return s <= .03928 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4);
    }

    private static (int R, int G, int B) Rgb(string hex) => (
        int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber),
        int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber),
        int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber));

    private static int Scale(int c, double k) => (int)Math.Round(c * k);

    /// <summary>Pha với trắng: giữ <paramref name="k"/> phần màu.</summary>
    private static int Mix(int c, double k) => (int)Math.Round(255 - (255 - c) * k);

    private static string ToHex(int r, int g, int b) => $"#{r:x2}{g:x2}{b:x2}";
}

public sealed record BrandPalette(string Main, string Hover, string Deep, string Soft, string Rgb);
