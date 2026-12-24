namespace TramHub.Core.Shared;

/// <summary>
/// Wi-Fi cho khách tại trạm (in trên bảng để bàn). Mã QR theo chuẩn "WIFI:" mà camera iPhone / Android đọc được:
/// quét là vào mạng, không cần gõ mật khẩu. Mật khẩu KHÔNG hiện trên trang công khai.
/// </summary>
public static class StationWifi
{
    public const int MaxTen = 32;   // SSID tối đa 32 byte
    public const int MaxMatKhau = 63; // WPA2 tối đa 63 ký tự

    /// <summary>Nội dung QR kết nối Wi-Fi; null khi chưa có tên mạng. Mật khẩu trống = mạng mở.</summary>
    public static string? QrPayload(string? ten, string? matKhau)
    {
        if (string.IsNullOrWhiteSpace(ten)) return null;
        var hasPass = !string.IsNullOrEmpty(matKhau);
        return hasPass
            ? $"WIFI:T:WPA;S:{Escape(ten)};P:{Escape(matKhau!)};;"
            : $"WIFI:T:nopass;S:{Escape(ten)};;";
    }

    /// <summary>Kiểm tra trước khi lưu; null = hợp lệ.</summary>
    public static string? Validate(string? ten, string? matKhau)
    {
        if (string.IsNullOrWhiteSpace(ten))
            return string.IsNullOrEmpty(matKhau) ? null : "Nhập tên Wi-Fi trước khi nhập mật khẩu.";
        if (ten.Trim().Length > MaxTen) return $"Tên Wi-Fi tối đa {MaxTen} ký tự.";
        if (!string.IsNullOrEmpty(matKhau) && (matKhau.Length < 8 || matKhau.Length > MaxMatKhau))
            return "Mật khẩu Wi-Fi phải từ 8 đến 63 ký tự (để trống nếu mạng không có mật khẩu).";
        return null;
    }

    /// <summary>Ký tự đặc biệt của chuẩn WIFI: phải thêm "\" phía trước.</summary>
    private static string Escape(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length + 4);
        foreach (var c in s)
        {
            if (c is '\\' or ';' or ',' or ':' or '"') sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }
}
