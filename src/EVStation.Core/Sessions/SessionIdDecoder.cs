using System.Globalization;

namespace EVStation.Core.Sessions;

/// <summary>
/// Mã phiên sạc VinFast gồm 24 ký tự hex (dạng ObjectId). 8 ký tự đầu là số giây Unix
/// của thời điểm bắt đầu sạc — dùng để phát hiện ảnh bị sửa giờ mà không cần Excel.
/// </summary>
public static class SessionIdDecoder
{
    public const int Length = 24;

    /// <summary>Việt Nam không có giờ mùa hè: luôn UTC+7.</summary>
    public static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    /// <summary>Bỏ khoảng trắng, chuyển chữ thường. Trả null nếu không phải 24 hex.</summary>
    public static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = new string(raw.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant();
        if (s.Length != Length) return null;
        foreach (var c in s)
            if (!Uri.IsHexDigit(c)) return null;
        return s;
    }

    public static bool IsValid(string? raw) => Normalize(raw) != null;

    /// <summary>Thời điểm bắt đầu sạc (giờ Việt Nam) giải mã từ mã phiên.</summary>
    public static DateTime? DecodeStartLocal(string? raw)
    {
        var id = Normalize(raw);
        if (id == null) return null;
        var seconds = long.Parse(id[..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return DateTimeOffset.FromUnixTimeSeconds(seconds).ToOffset(VietnamOffset).DateTime;
    }

    /// <summary>
    /// Giờ giải mã từ mã phiên có khớp giờ bắt đầu (giờ Việt Nam) không.
    /// Trả null nếu mã không hợp lệ.
    /// </summary>
    public static bool? StartTimeMatches(string? raw, DateTime startLocal, TimeSpan? tolerance = null)
    {
        var decoded = DecodeStartLocal(raw);
        if (decoded == null) return null;
        var tol = tolerance ?? TimeSpan.FromMinutes(2);
        return (decoded.Value - startLocal).Duration() <= tol;
    }
}
