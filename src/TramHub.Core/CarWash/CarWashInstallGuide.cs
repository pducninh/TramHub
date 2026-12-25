using System.Text.RegularExpressions;

namespace TramHub.Core.CarWash;

/// <summary>
/// Hướng dẫn lắp tủ rửa xe hiện trong trang quản lý: dùng NGUYÊN các tệp ở <c>docs/iot/esp32-carwash</c>
/// (nhúng vào bản build), chỉ sửa lúc phát: link giữa các trang, địa chỉ máy chủ, phông chữ tự lưu.
/// Tệp <c>.ino</c> tải về luôn để trống Wi-Fi / mã / khóa tủ (cài bằng điện thoại) và điền sẵn khóa công khai
/// kiểm chữ ký của máy chủ — quên dán khóa thì tủ không bao giờ nhận cập nhật qua mạng.
/// </summary>
public static class CarWashInstallGuide
{
    public const string TepChuongTrinh = "esp32-carwash.ino";
    public const string BangPhanVung = "Minimal SPIFFS (1.9MB APP with OTA)";

    /// <summary>Các trang hướng dẫn được phép mở (tên tệp = khóa, không nhận đường dẫn khác).</summary>
    public static readonly IReadOnlyList<(string Tep, string Ten)> Trang =
    [
        ("huong-dan-lan-dau.html", "Nạp mạch mới lần đầu"),
        ("huong-dan-nap.html", "Nạp lại mạch đã dùng"),
        ("so-do-dau-noi.html", "Sơ đồ đấu nối"),
    ];

    public static bool LaTrang(string? tep) => tep != null && Trang.Any(t => t.Tep == tep);

    private static readonly Regex GoogleFonts = new(
        "<link[^>]*fonts\\.(googleapis|gstatic)\\.com[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex HeadTag = new("<head[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex BodyTag = new("<body[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private const string MayChuMau = "https://tramhub.vn";

    /// <summary>Sửa một trang hướng dẫn để xem trong hệ thống.</summary>
    /// <param name="html">Nội dung gốc.</param>
    /// <param name="urlTrang">Đường dẫn tới trang hướng dẫn khác (theo tên tệp).</param>
    /// <param name="urlTongQuan">Trang tổng quan "Hướng dẫn lắp tủ" (thay link README).</param>
    /// <param name="mayChu">Địa chỉ máy chủ thật (<c>Site:PublicUrl</c>).</param>
    /// <param name="urlPhongChu">Tệp CSS khai báo phông Be Vietnam Pro tự lưu.</param>
    public static string RenderPage(string html, Func<string, string> urlTrang, string urlTongQuan, string mayChu, string urlPhongChu)
    {
        // Phông tự lưu nạp ĐẦU <head> để style riêng của trang vẫn được ưu tiên; bỏ Google Fonts.
        var s = GoogleFonts.Replace(html, "");
        var head = HeadTag.Match(s);
        if (head.Success) s = s.Insert(head.Index + head.Length, $"<link rel=\"stylesheet\" href=\"{urlPhongChu}\">");
        foreach (var (tep, _) in Trang)
            s = s.Replace($"href=\"{tep}\"", $"href=\"{urlTrang(tep)}\"").Replace($"href=\"{tep}#", $"href=\"{urlTrang(tep)}#");
        s = s.Replace("href=\"README.md\"", $"href=\"{urlTongQuan}\"");
        s = s.Replace(MayChuMau, ChuanMayChu(mayChu));

        var thanhVe = $"<div style=\"position:sticky;top:0;z-index:50;background:var(--th-green);padding:10px 14px;font:600 15px/1.3 system-ui,sans-serif\">"
                    + $"<a href=\"{urlTongQuan}\" style=\"color:#fff;text-decoration:none\">← Hướng dẫn lắp tủ</a></div>";
        var m = BodyTag.Match(s);
        return m.Success ? s.Insert(m.Index + m.Length, thanhVe) : thanhVe + s;
    }

    /// <summary>Bản chương trình tải về: trống Wi-Fi / mã / khóa tủ, đúng máy chủ, có khóa kiểm chữ ký (nếu máy chủ đã cấu hình).</summary>
    public static string RenderIno(string ino, string mayChu, string? khoaCongKhaiPem)
    {
        var s = SetString(ino, "WIFI_SSID", "");
        s = SetString(s, "WIFI_PASSWORD", "");
        s = SetString(s, "SERVER_BASE_URL", ChuanMayChu(mayChu));
        s = SetString(s, "DEVICE_ID", "");
        s = SetString(s, "DEVICE_KEY", "");

        var pem = PemLines(khoaCongKhaiPem);
        if (pem != null)
        {
            var literal = "const char* FIRMWARE_PUBLIC_KEY_PEM =\n" + string.Join("\n", pem.Select(l => $"  \"{l}\\n\"")) + ";";
            s = Regex.Replace(s, @"^const char\* FIRMWARE_PUBLIC_KEY_PEM\s*=\s*nullptr;", literal.Replace("$", "$$"), RegexOptions.Multiline);
        }
        return s;
    }

    /// <summary>Số phiên bản ghi trong tệp chương trình (<c>FIRMWARE_VERSION</c>).</summary>
    public static string? VersionOf(string ino)
    {
        var m = Regex.Match(ino, "^const char\\* FIRMWARE_VERSION\\s*=\\s*\"([^\"]+)\"", RegexOptions.Multiline);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>Các dòng của khóa công khai PEM, chỉ nhận ký tự an toàn để đặt trong chuỗi C. Sai dạng → null.</summary>
    public static IReadOnlyList<string>? PemLines(string? pem)
    {
        if (string.IsNullOrWhiteSpace(pem)) return null;
        var lines = pem.Replace("\\n", "\n").Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length < 3 || lines[0] != "-----BEGIN PUBLIC KEY-----" || lines[^1] != "-----END PUBLIC KEY-----") return null;
        for (var i = 1; i < lines.Length - 1; i++)
            if (!Regex.IsMatch(lines[i], "^[A-Za-z0-9+/=]+$")) return null;
        return lines;
    }

    private static string ChuanMayChu(string mayChu) => (mayChu ?? "").Trim().TrimEnd('/');

    private static string SetString(string ino, string name, string value)
    {
        var safe = value.Replace("\\", "").Replace("\"", "");
        return Regex.Replace(ino, $"^(const char\\* {name}\\s*=\\s*)\"[^\"]*\"", m => m.Groups[1].Value + "\"" + safe + "\"", RegexOptions.Multiline);
    }
}
