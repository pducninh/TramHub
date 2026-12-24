using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace TramHub.Core.Shared.Integrations;

/// <summary>Khóa API của chủ đầu tư (gói có tính năng API). Chỉ lưu băm SHA-256; khóa đầy đủ hiện MỘT lần khi tạo.</summary>
public class ApiKey : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Ten { get; set; } = string.Empty;

    /// <summary>Phần đầu công khai để tra cứu / nhận diện (VD "a1b2c3d4").</summary>
    public string Prefix { get; set; } = string.Empty;
    public string KeyHash { get; set; } = string.Empty;

    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public string? NguoiTao { get; set; }
    public DateTime? LanDungCuoi { get; set; }
    public DateTime? ThuHoiLuc { get; set; }

    public bool ConHieuLuc => ThuHoiLuc == null;
}

/// <summary>Địa chỉ nhận webhook của chủ đầu tư.</summary>
public class WebhookEndpoint : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Url { get; set; } = string.Empty;

    /// <summary>Khóa ký HMAC, mã hóa bằng Data Protection.</summary>
    public string SecretMaHoa { get; set; } = string.Empty;

    /// <summary>Các sự kiện nhận, cách nhau dấu phẩy (xem <see cref="WebhookEvents"/>).</summary>
    public string SuKien { get; set; } = string.Empty;

    public bool DangBat { get; set; } = true;

    /// <summary>Số lượt gửi thất bại liên tiếp (gửi được thì về 0); quá ngưỡng thì tự tắt.</summary>
    public int LoiLienTiep { get; set; }
    public string? LoiCuoi { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.Now;

    public IReadOnlyList<string> Events => SuKien.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>Sự kiện nghiệp vụ chờ phát tán (ghi cùng giao dịch với dữ liệu nghiệp vụ, tác vụ nền tách thành từng lượt gửi).</summary>
public class WebhookEvent : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>Mã sự kiện duy nhất (gửi kèm để bên nhận chống xử lý lặp).</summary>
    public string MaSuKien { get; set; } = Guid.NewGuid().ToString("N");
    public string Loai { get; set; } = string.Empty;
    public string DuLieu { get; set; } = "{}";
    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public DateTime? PhatTanLuc { get; set; }
}

public enum WebhookDeliveryStatus
{
    ChoGui = 0,
    DaGui = 1,
    Loi = 2,
}

public class WebhookDelivery : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int EndpointId { get; set; }
    public long EventId { get; set; }
    public WebhookDeliveryStatus TrangThai { get; set; }
    public int SoLanThu { get; set; }
    public DateTime LanThuTiep { get; set; } = DateTime.Now;
    public int? MaPhanHoi { get; set; }
    public string? Loi { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public DateTime? GuiLuc { get; set; }

    public WebhookEvent? Event { get; set; }
    public WebhookEndpoint? Endpoint { get; set; }
}

public static class WebhookEvents
{
    public const string CongDiem = "diem.cong";
    public const string DoiQua = "doi-qua.tao";
    public const string BanHang = "ban-hang.thanh-toan";
    public const string SuCo = "su-co.tao";
    public const string Thu = "thu-nghiem";

    public static readonly IReadOnlyList<string> All = [CongDiem, DoiQua, BanHang, SuCo];

    public static string Label(string e) => e switch
    {
        CongDiem => "Cộng điểm phiên sạc",
        DoiQua => "Khách đổi quà",
        BanHang => "Thu tiền hóa đơn bán hàng",
        SuCo => "Báo sự cố trụ",
        Thu => "Thử nghiệm",
        _ => e,
    };
}

public static class IntegrationRules
{
    public const string KeyStart = "thk_";
    public const int PrefixLength = 8;
    public const int MaxAttempts = 6;
    public const int TatSauLoiLienTiep = 50;
    public const int MaxEndpoints = 5;
    public const int MaxKeys = 10;
    public const int GiuNhatKyNgay = 30;

    /// <summary>Tạo khóa mới: (khóa đầy đủ đưa cho chủ đầu tư, prefix, băm lưu CSDL).</summary>
    public static (string Full, string Prefix, string Hash) NewKey()
    {
        var prefix = Convert.ToHexString(RandomNumberGenerator.GetBytes(PrefixLength / 2)).ToLowerInvariant();
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', 'A').Replace('/', 'B').TrimEnd('=');
        var full = $"{KeyStart}{prefix}_{secret}";
        return (full, prefix, Hash(full));
    }

    public static string Hash(string full) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full))).ToLowerInvariant();

    /// <summary>Tách prefix từ khóa "thk_{prefix}_{bí mật}"; null nếu sai dạng.</summary>
    public static string? PrefixOf(string? full)
    {
        if (string.IsNullOrEmpty(full) || !full.StartsWith(KeyStart) || full.Length > 100) return null;
        var rest = full[KeyStart.Length..];
        var i = rest.IndexOf('_');
        return i == PrefixLength ? rest[..i] : null;
    }

    public static bool HashEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

    public static string NewSecret() => "whs_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    /// <summary>Chữ ký: hex(HMAC-SHA256(secret, "{timestamp}.{body}")). Bên nhận tính lại và so sánh, bỏ tin quá 5 phút.</summary>
    public static string Sign(string secret, long timestamp, string body)
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{body}"))).ToLowerInvariant();
    }

    /// <summary>Thời gian chờ trước lần thử thứ <paramref name="attempt"/> (1 phút, 5 phút, 30 phút, 2 giờ, 12 giờ).</summary>
    public static TimeSpan Backoff(int attempt) => attempt switch
    {
        <= 1 => TimeSpan.FromMinutes(1),
        2 => TimeSpan.FromMinutes(5),
        3 => TimeSpan.FromMinutes(30),
        4 => TimeSpan.FromHours(2),
        _ => TimeSpan.FromHours(12),
    };

    /// <summary>Chỉ nhận https, có tên miền / IP công khai, cổng mặc định 443 (chống gọi vào mạng nội bộ).</summary>
    public static string? ValidateUrl(string? raw, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 500) return "Nhập địa chỉ webhook.";
        if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps)
            return "Địa chỉ phải bắt đầu bằng https://";
        if (!string.IsNullOrEmpty(u.UserInfo)) return "Địa chỉ không được chứa tài khoản / mật khẩu.";
        if (!u.IsDefaultPort) return "Chỉ hỗ trợ cổng 443 mặc định.";
        var host = u.IdnHost;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase) || !host.Contains('.'))
            return "Địa chỉ phải là tên miền công khai.";
        if (IPAddress.TryParse(host, out var ip) && !IsPublic(ip)) return "Không nhận địa chỉ IP nội bộ.";
        uri = u;
        return null;
    }

    /// <summary>IP công khai (không loopback, mạng riêng, link-local, CGNAT, multicast…). Kiểm cả lúc kết nối thật.</summary>
    public static bool IsPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.None)) return false;
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return !(b[0] == 10 || b[0] == 127 || b[0] == 0 || b[0] >= 224
                     || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                     || (b[0] == 192 && b[1] == 168)
                     || (b[0] == 169 && b[1] == 254)
                     || (b[0] == 100 && b[1] >= 64 && b[1] <= 127));
        }
        return !(ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6UniqueLocal);
    }
}
