using System.Text.RegularExpressions;
using TramHub.Core.Shared;

namespace TramHub.Core.CarWash;

public enum CarWashPaymentResult
{
    /// <summary>Khớp đúng lượt và đủ tiền.</summary>
    DaKhop = 1,
    /// <summary>Không có mã lượt rửa — có thể là tiền khác của chủ trạm, hoặc khách sửa nội dung.</summary>
    KhongCoMa = 2,
    KhongThayLuot = 3,
    ThieuTien = 4,
    /// <summary>Lượt đã hủy / hết hạn, hoặc đã trả tiền rồi (chuyển trùng).</summary>
    LuotKhongCho = 5,
    /// <summary>Khác tài khoản nhận tiền đã khai (gồm cả tin "Gửi thử" của SePay).</summary>
    KhacTaiKhoan = 6,
    /// <summary>Khách chuyển khoản nạp tiền vào ví (mã NAPxxxxxxxx).</summary>
    NapVi = 7,
}

/// <summary>Khoản tiền vào mà SePay báo về cho chủ trạm (mỗi giao dịch một dòng, chặn nhận lặp theo mã giao dịch).</summary>
public class CarWashPayment : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public string MaGiaoDich { get; set; } = string.Empty;
    public decimal SoTien { get; set; }

    /// <summary>Nội dung chuyển khoản (có thể chứa tên người chuyển). Khoản không có mã lượt tự xóa sau 30 ngày.</summary>
    public string? NoiDung { get; set; }
    public DateTime ThoiGianGiaoDich { get; set; }
    public DateTime NhanLuc { get; set; }
    public long? SessionId { get; set; }
    public CarWashPaymentResult KetQua { get; set; }
    public string? GhiChu { get; set; }

    /// <summary>Chủ trạm đánh dấu đã giải quyết (hoàn tiền, cho rửa lại…).</summary>
    public DateTime? XuLyLuc { get; set; }
    public string? NguoiXuLy { get; set; }

    public CarWashSession? Session { get; set; }
}

public static partial class CarWashPaymentRules
{
    /// <summary>Khách đã trả tiền được tự bật máy trong khoảng này kể từ lúc tiền về.</summary>
    public static readonly TimeSpan HanBatMay = TimeSpan.FromHours(2);

    /// <summary>Giữ khoản không có mã lượt rửa bao lâu rồi xóa (tiền riêng của chủ trạm, không liên quan rửa xe).</summary>
    public const int NgayGiuKhoanLa = 30;

    /// <summary>Khóa SePay gửi kèm: 64 ký tự hex, chỉ lưu bản băm.</summary>
    public static string NewKey() =>
        Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    /// <summary>Tìm mã lượt trong nội dung chuyển khoản. Ngân hàng hay bỏ dấu gạch, chèn dấu cách, đổi chữ hoa / thường.</summary>
    public static string? ExtractSessionCode(string? noiDung)
    {
        if (string.IsNullOrWhiteSpace(noiDung)) return null;
        var m = CodeRegex().Match(noiDung.ToUpperInvariant());
        return m.Success ? $"CW-{m.Groups[1].Value}-{m.Groups[2].Value}" : null;
    }

    [GeneratedRegex(@"CW[\s\-_.]*(\d{6})[\s\-_.]*([0-9A-F]{8})")]
    private static partial Regex CodeRegex();

    /// <summary>Tiền đã về nhưng máy chưa chạy lần nào → khách (hoặc nhân viên) còn bấm bật máy được.</summary>
    public static bool CoTheBatMay(CarWashSession s, DateTime now) =>
        s.NhanTienLuc is DateTime t && now - t <= HanBatMay && s.BatDauLuc == null
        && (s.TrangThai is CarWashSessionStatus.ChoThanhToan or CarWashSessionStatus.QuaHan or CarWashSessionStatus.ThatBai);

    public static bool CanXuLy(CarWashPayment p) => p.XuLyLuc == null && p.KetQua switch
    {
        CarWashPaymentResult.ThieuTien or CarWashPaymentResult.KhongThayLuot or CarWashPaymentResult.LuotKhongCho => true,
        CarWashPaymentResult.DaKhop => p.Session is { } s && s.TrangThai is CarWashSessionStatus.ChoThanhToan
            or CarWashSessionStatus.QuaHan or CarWashSessionStatus.ThatBai or CarWashSessionStatus.DaHuy,
        _ => false,
    };

    public static string Label(CarWashPaymentResult r) => r switch
    {
        CarWashPaymentResult.DaKhop => "Đã khớp",
        CarWashPaymentResult.KhongCoMa => "Không có mã lượt",
        CarWashPaymentResult.KhongThayLuot => "Không tìm thấy lượt",
        CarWashPaymentResult.ThieuTien => "Chuyển thiếu tiền",
        CarWashPaymentResult.LuotKhongCho => "Lượt đã đóng hoặc đã trả",
        CarWashPaymentResult.KhacTaiKhoan => "Khác tài khoản / gửi thử",
        CarWashPaymentResult.NapVi => "Nạp ví khách",
        _ => r.ToString(),
    };

    public static string Badge(CarWashPaymentResult r) => r switch
    {
        CarWashPaymentResult.DaKhop or CarWashPaymentResult.NapVi => "text-bg-success",
        CarWashPaymentResult.KhongCoMa or CarWashPaymentResult.KhacTaiKhoan => "text-bg-secondary",
        _ => "text-bg-warning",
    };
}
