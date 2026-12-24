using TramHub.Core.Shared.Media;
using TramHub.Core.Shared.Text;

namespace TramHub.Core.Pos;

/// <summary>Kiểu ô thay ảnh khi món chưa có ảnh: biểu tượng + tông màu theo nhóm món.</summary>
public sealed record PosProductTile(string Icon, string Tone);

/// <summary>Loại ảnh bán hàng: ảnh món hoặc logo quầy / quán.</summary>
public enum PosPhotoKind
{
    Mon,
    Logo,
}

/// <summary>
/// Quy tắc ảnh bán hàng (kiểu KiotViet): một ảnh / món, một logo / quầy hoặc quán; hiển thị vuông cắt giữa (object-fit: cover).
/// Ảnh công khai (thực đơn gọi món, hóa đơn) → đi qua ImageProcessor (xoay EXIF, bỏ EXIF/GPS, JPEG nền trắng).
/// Tệp: App_Data/pos-photos/{chủ đầu tư}/{32 hex}.jpg (+ "_t"), phát qua /anh/pos.
/// </summary>
public static class PosPhotoRules
{
    /// <summary>Tệp gửi lên tối đa (trình duyệt đã thu nhỏ trước khi gửi, đây là chặn dự phòng).</summary>
    public const long MaxUploadBytes = 10 * 1024 * 1024;
    public const long MaxSourcePixels = 60_000_000;
    /// <summary>Bản lớn (xem chi tiết món).</summary>
    public const int LongEdge = 1080;
    /// <summary>Bản thu nhỏ (ô thực đơn, màn hình bán hàng) — đủ nét cho ô ~180 px trên màn hình mật độ 2–3x.</summary>
    public const int ThumbLongEdge = 480;
    /// <summary>Logo: bản lớn (in hóa đơn, trang quán) và bản nhỏ (đầu trang, danh sách quán).</summary>
    public const int LogoEdge = 512;
    public const int LogoThumbEdge = 160;
    public const int JpegQuality = 80;
    public const int MaxMoTa = 200;
    public const int MaxGioMoCua = 100;

    public static (int Large, int Thumb) Sizes(PosPhotoKind kind) =>
        kind == PosPhotoKind.Logo ? (LogoEdge, LogoThumbEdge) : (LongEdge, ThumbLongEdge);

    public static bool IsValidName(string? name) => StationPhotoRules.IsValidName(name);

    public static string NewName() => StationPhotoRules.NewName();

    /// <summary>Đường dẫn tương đối trong thư mục lưu trữ (theo chủ đầu tư).</summary>
    public static string RelativePath(int tenantId, string name, bool thumb) =>
        Path.Combine("pos-photos", tenantId.ToString(), name + (thumb ? "_t" : "") + ".jpg");

    /// <summary>Đường dẫn công khai (tên ngẫu nhiên, không bao giờ ghi đè → trình duyệt lưu đệm lâu dài).</summary>
    public static string Url(int tenantId, string name, bool thumb = true) =>
        $"/anh/pos/{tenantId}/{name}{(thumb ? "_t" : "")}.jpg";

    /// <summary>Ảnh của món (null nếu chưa có).</summary>
    public static string? UrlOf(PosProduct p, bool thumb = true) =>
        IsValidName(p.AnhTep) ? Url(p.TenantId, p.AnhTep!, thumb) : null;

    /// <summary>Logo của quầy / quán (null nếu chưa có).</summary>
    public static string? LogoUrl(int tenantId, string? logo, bool thumb = true) =>
        IsValidName(logo) ? Url(tenantId, logo!, thumb) : null;

    /// <summary>Mô tả gọn: bỏ khoảng trắng thừa, cắt theo giới hạn; trống → null.</summary>
    public static string? CleanMoTa(string? s) => CleanText(s, MaxMoTa);

    /// <summary>Chữ một dòng gọn: bỏ xuống dòng / khoảng trắng thừa, cắt <paramref name="max"/> ký tự; trống → null.</summary>
    public static string? CleanText(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return t.Length > max ? t[..max] : t;
    }

    /// <summary>Ô thay ảnh theo nhóm món (đoán theo tên nhóm, không phân biệt dấu).</summary>
    public static PosProductTile Tile(string? nhom)
    {
        var k = TextNormalizer.Key(nhom);
        if (k.Contains("caphe") || k.Contains("coffee") || k.Contains("cafe")) return new("bi-cup-hot-fill", "coffee");
        if (k.Contains("tra") || k.Contains("tea") || k.Contains("sinhto") || k.Contains("nuocep")) return new("bi-cup-straw", "tea");
        if (k.Contains("nuoc") || k.Contains("drink") || k.Contains("bia") || k.Contains("soda")) return new("bi-cup", "drink");
        if (k.Contains("an") || k.Contains("banh") || k.Contains("mi") || k.Contains("com") || k.Contains("food") || k.Contains("snack"))
            return new("bi-egg-fried", "food");
        return new("bi-basket2-fill", "other");
    }

    /// <summary>
    /// Thứ tự nhóm trên thực đơn: theo gợi ý chuẩn (Cà phê, Trà, Nước, Đồ ăn), nhóm tự đặt xếp sau (theo tên),
    /// "Khác" / không nhóm luôn cuối.
    /// </summary>
    public static int GroupRank(string? nhom)
    {
        var khac = PosRules.NhomGoiY.Length - 1;
        var i = Array.FindIndex(PosRules.NhomGoiY, n => string.Equals(n, nhom ?? "Khác", StringComparison.OrdinalIgnoreCase));
        return i < 0 ? khac : i == khac ? khac + 1 : i;
    }

    /// <summary>Gom thực đơn theo nhóm, nhóm xếp theo <see cref="GroupRank"/>, món giữ thứ tự đầu vào.</summary>
    public static List<IGrouping<string, PosProduct>> Groups(IEnumerable<PosProduct> menu) =>
        menu.GroupBy(p => string.IsNullOrWhiteSpace(p.Nhom) ? "Khác" : p.Nhom!)
            .OrderBy(g => GroupRank(g.Key)).ThenBy(g => g.Key, StringComparer.CurrentCulture).ToList();
}
