using System.Text.RegularExpressions;

namespace EVStation.Core.Shared.Media;

/// <summary>Quy tắc ảnh giới thiệu trạm (giới hạn, kích thước, đường dẫn công khai).</summary>
public static partial class StationPhotoRules
{
    public const int MaxPerStation = 8;
    /// <summary>Tệp gửi lên tối đa (trình duyệt đã thu nhỏ trước khi gửi, đây là chặn dự phòng).</summary>
    public const long MaxUploadBytes = 15 * 1024 * 1024;
    /// <summary>Ảnh quá lớn (pixel) từ chối để tránh tràn bộ nhớ khi giải mã.</summary>
    public const long MaxSourcePixels = 60_000_000;
    public const int LongEdge = 1600;
    public const int ThumbLongEdge = 640;
    public const int JpegQuality = 80;
    public const int MaxCaption = 150;

    [GeneratedRegex("^[a-f0-9]{32}$")]
    private static partial Regex NameRegex();

    public static bool IsValidName(string? name) => name != null && NameRegex().IsMatch(name);

    public static string NewName() => Guid.NewGuid().ToString("N");

    /// <summary>Đường dẫn tương đối trong thư mục lưu trữ.</summary>
    public static string RelativePath(int stationId, string name, bool thumb) =>
        Path.Combine("station-photos", stationId.ToString(), name + (thumb ? "_t" : "") + ".jpg");

    /// <summary>Đường dẫn công khai (tên tệp ngẫu nhiên, không đổi nội dung → trình duyệt lưu lâu dài).</summary>
    public static string Url(int stationId, string name, bool thumb = false) =>
        $"/anh/tram/{stationId}/{name}{(thumb ? "_t" : "")}.jpg";

    /// <summary>Ảnh bìa = ảnh được chọn; chưa chọn thì ảnh đầu tiên theo thứ tự.</summary>
    public static T? Cover<T>(IEnumerable<T> photos, Func<T, bool> isCover, Func<T, int> order) where T : class =>
        photos.FirstOrDefault(isCover) ?? photos.OrderBy(order).FirstOrDefault();
}
