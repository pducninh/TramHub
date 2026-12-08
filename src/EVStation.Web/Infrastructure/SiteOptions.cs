namespace EVStation.Web.Infrastructure;

/// <summary>
/// Thương hiệu & tên miền công khai (mục "Site" trong appsettings). Mọi chỗ hiện tên hệ thống,
/// dựng link tuyệt đối (sitemap, Open Graph, Zalo) đọc từ đây — không viết cứng "tramhub.vn".
/// </summary>
public sealed class SiteOptions
{
    public string Ten { get; set; } = "TramHub";
    public string KhauHieu { get; set; } = "Trạm dừng thông minh cho xe điện";

    /// <summary>Địa chỉ gốc công khai, VD https://tramhub.vn (không có "/" cuối).</summary>
    public string PublicUrl { get; set; } = "https://tramhub.vn";

    /// <summary>Chuyển www.{tên miền} → {tên miền} (301) để Google chỉ ghi nhận một địa chỉ.</summary>
    public bool BoWww { get; set; } = true;

    public string? EmailLienHe { get; set; }
    public string? DienThoaiLienHe { get; set; }

    /// <summary>Lớp bản đồ nền (Leaflet). Mặc định OpenStreetMap — lưu lượng lớn thì đổi sang nhà cung cấp trả phí.</summary>
    public string MapTileUrl { get; set; } = "https://tile.openstreetmap.org/{z}/{x}/{y}.png";
    public string MapAttribution { get; set; } = "&copy; <a href=\"https://www.openstreetmap.org/copyright\">OpenStreetMap</a>";

    public string Host => Uri.TryCreate(PublicUrl, UriKind.Absolute, out var u) ? u.Host : "";

    public string Url(string path) => PublicUrl.TrimEnd('/') + "/" + path.TrimStart('/');
}
