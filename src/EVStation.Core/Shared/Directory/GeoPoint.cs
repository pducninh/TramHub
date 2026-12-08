using System.Globalization;
using System.Text.RegularExpressions;

namespace EVStation.Core.Shared.Directory;

/// <summary>Tọa độ WGS84 (như Google Maps / GPS điện thoại).</summary>
public readonly record struct GeoPoint(double Lat, double Lng)
{
    public bool IsValid => Lat is >= -90 and <= 90 && Lng is >= -180 and <= 180 && !(Lat == 0 && Lng == 0);

    /// <summary>Khoảng cách đường chim bay (km), công thức haversine.</summary>
    public double DistanceKm(GeoPoint other)
    {
        const double R = 6371.0;
        double dLat = Rad(other.Lat - Lat), dLng = Rad(other.Lng - Lng);
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                   Math.Cos(Rad(Lat)) * Math.Cos(Rad(other.Lat)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    private static double Rad(double d) => d * Math.PI / 180;

    /// <summary>Link chỉ đường Google Maps (mở thẳng app trên điện thoại).</summary>
    public string DirectionsUrl() =>
        string.Create(CultureInfo.InvariantCulture, $"https://www.google.com/maps/dir/?api=1&destination={Lat:0.######},{Lng:0.######}");

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Lat:0.######}, {Lng:0.######}");

    // Thứ tự ưu tiên: !3d..!4d.. (vị trí ghim) > @lat,lng (tâm bản đồ) > q=/query=/ll=/destination= > "lat, lng" trần.
    private static readonly Regex Pin = new(@"!3d(-?\d{1,2}\.\d+)!4d(-?\d{1,3}\.\d+)", RegexOptions.Compiled);
    private static readonly Regex At = new(@"@(-?\d{1,2}\.\d+),\s*(-?\d{1,3}\.\d+)", RegexOptions.Compiled);
    private static readonly Regex Query = new(@"[?&](?:q|query|ll|destination|center)=(-?\d{1,2}\.\d+)(?:,|%2C)\s*(?:\+|%20)?(-?\d{1,3}\.\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Bare = new(@"^\s*\(?\s*(-?\d{1,2}(?:[.,]\d+)?)\s*[,;\s]\s*(-?\d{1,3}(?:[.,]\d+)?)\s*\)?\s*$", RegexOptions.Compiled);

    /// <summary>
    /// Đọc tọa độ từ link Google Maps đầy đủ hoặc chuỗi "10.77, 106.70".
    /// Link rút gọn (maps.app.goo.gl) không chứa tọa độ → trả false, người dùng mở link rồi chép link đầy đủ.
    /// </summary>
    public static bool TryParse(string? input, out GeoPoint point)
    {
        point = default;
        if (string.IsNullOrWhiteSpace(input)) return false;
        var s = Uri.UnescapeDataString(input.Trim());

        Match m = Pin.Match(s);
        if (!m.Success) m = At.Match(s);
        if (!m.Success) m = Query.Match(s);
        if (!m.Success)
        {
            var b = Bare.Match(s);
            // "10,5 106,7" (dấu phẩy thập phân) chỉ chấp nhận khi ngăn cách bằng khoảng trắng / chấm phẩy.
            if (!b.Success) return false;
            m = b;
        }
        if (!double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
            !double.TryParse(m.Groups[2].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var lng))
            return false;
        var p = new GeoPoint(Math.Round(lat, 6), Math.Round(lng, 6));
        if (!p.IsValid) return false;
        point = p;
        return true;
    }

    public static GeoPoint? From(double? lat, double? lng)
    {
        if (lat is not double a || lng is not double b) return null;
        var p = new GeoPoint(a, b);
        return p.IsValid ? p : null;
    }
}
