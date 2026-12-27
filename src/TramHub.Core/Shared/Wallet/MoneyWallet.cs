using System.Security.Cryptography;
using System.Text.RegularExpressions;
using TramHub.Core.Shared.Billing;

namespace TramHub.Core.Shared.Wallet;

public enum MoneyEntryType
{
    Nap = 1,
    /// <summary>Trả tiền dịch vụ — doanh thu (và hóa đơn) phát sinh lúc này, không phải lúc nạp.</summary>
    ThanhToan = 2,
    /// <summary>Máy dừng / hỏng giữa chừng: trả lại ví đúng số đã trừ.</summary>
    HoanLuot = 3,
    /// <summary>Chủ trạm trả lại tiền cho khách.</summary>
    RutTien = 4,
    /// <summary>Hủy lần nạp ghi nhầm (tiền mặt chưa chốt ca).</summary>
    HuyNap = 5,
}

public enum MoneyMethod
{
    TienMat = 1,
    ChuyenKhoan = 2,
}

/// <summary>
/// Sổ cái TIỀN khách nạp trước (đồng), theo ví khách × chủ đầu tư. TÁCH HẲN điểm thưởng: tiền không quy thành điểm, không hết hạn,
/// chỉ dùng tại chủ đầu tư đã nhận tiền và hoàn lại được. Số dư = tổng SoTien; không sửa / xóa bút toán (chỉ <see cref="ChotCaId"/> được gán khi chốt ca).
/// Chỉ <c>MoneyWallet</c> (Infrastructure/Shared/Wallet) được thêm bút toán.
/// </summary>
public class MoneyLedger : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int CustomerId { get; set; }
    public MoneyEntryType Loai { get; set; }

    /// <summary>Có dấu: vào ví dương, ra khỏi ví âm.</summary>
    public decimal SoTien { get; set; }

    /// <summary>Mã lần nạp, mã giao dịch ngân hàng hoặc mã lượt rửa. Duy nhất theo (TenantId, ReferenceId, Loai).</summary>
    public string ReferenceId { get; set; } = string.Empty;

    /// <summary>Hình thức nhận / trả tiền (null với thanh toán dịch vụ).</summary>
    public MoneyMethod? HinhThuc { get; set; }

    /// <summary>Tài khoản nhận tiền nạp — tiền mặt tính vào ca của người này (null = tự khớp chuyển khoản).</summary>
    public string? NguoiThuId { get; set; }
    public string? NguoiThucHien { get; set; }

    /// <summary>Lần chốt ca đã nộp khoản tiền mặt này; null = nhân viên còn giữ.</summary>
    public long? ChotCaId { get; set; }
    public string? GhiChu { get; set; }
    public DateTime ThoiGian { get; set; } = DateTime.Now;

    public Customer? Customer { get; set; }
}

/// <summary>Tiền tạm giữ khi chờ máy rửa xác nhận chạy (giống <see cref="PointHold"/>): quá hạn thì tự trả lại.</summary>
public class MoneyHold : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int CustomerId { get; set; }
    public decimal SoTien { get; set; }
    public string ReferenceId { get; set; } = string.Empty;
    public HoldStatus TrangThai { get; set; }
    public DateTime TaoLuc { get; set; }
    public DateTime HetHanLuc { get; set; }
    public DateTime? XuLyLuc { get; set; }
    public string? GhiChu { get; set; }

    public Customer? Customer { get; set; }
}

public enum MoneyTopUpStatus
{
    ChoTien = 0,
    DaNap = 1,
    /// <summary>Khách tạo mã khác hoặc chủ trạm bỏ. Tiền chuyển muộn theo mã này VẪN được cộng.</summary>
    DaHuy = 2,
}

/// <summary>Khách tự tạo mã nạp tiền bằng chuyển khoản (nội dung chuyển khoản = <see cref="Ma"/>).</summary>
public class MoneyTopUp : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int CustomerId { get; set; }
    public string Ma { get; set; } = string.Empty;
    public decimal SoTien { get; set; }
    public MoneyTopUpStatus TrangThai { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public DateTime? XuLyLuc { get; set; }

    /// <summary>Lúc ngân hàng báo tiền về (null = chưa báo; chủ trạm có thể đã xác nhận tay trước).</summary>
    public DateTime? NganHangBaoLuc { get; set; }

    public Customer? Customer { get; set; }
}

public static partial class MoneyWalletRules
{
    public const decimal NapToiThieu = 10_000m;
    public const decimal NapToiDaMoiLan = 5_000_000m;
    public const decimal SoDuToiDa = 10_000_000m;
    public static readonly decimal[] MucNap = [50_000m, 100_000m, 200_000m, 500_000m];

    /// <summary>Chủ trạm bật và còn dùng dịch vụ. Tắt thì KHÔNG nhận nạp mới, nhưng khách vẫn tiêu và nhận lại số dư cũ.</summary>
    public static bool ChoNap(Tenant t, DateTime now) =>
        t is { ChoNapTien: true, DangHoatDong: true } && TenantModules.IsAvailable(t, SourceModule.CarWash) && SubscriptionRules.Evaluate(t, now).ChoDichVu;

    /// <summary>null = hợp lệ.</summary>
    public static string? KiemTraNap(decimal soTien, decimal soDu)
    {
        if (soTien != Math.Truncate(soTien) || soTien % 1000 != 0) return "Số tiền nạp phải tròn nghìn đồng.";
        if (soTien < NapToiThieu) return $"Mỗi lần nạp ít nhất {Money(NapToiThieu)}.";
        if (soTien > NapToiDaMoiLan) return $"Mỗi lần nạp nhiều nhất {Money(NapToiDaMoiLan)}.";
        return soDu + soTien > SoDuToiDa ? $"Ví giữ nhiều nhất {Money(SoDuToiDa)}, hiện có {Money(soDu)}." : null;
    }

    public static string NewCode() => "NAP" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4));

    /// <summary>Tìm mã nạp trong nội dung chuyển khoản (ngân hàng hay chèn dấu cách, đổi chữ hoa / thường).</summary>
    public static string? ExtractCode(string? noiDung)
    {
        if (string.IsNullOrWhiteSpace(noiDung)) return null;
        var m = CodeRegex().Match(noiDung.ToUpperInvariant());
        return m.Success ? "NAP" + m.Groups[1].Value : null;
    }

    [GeneratedRegex(@"NAP[\s\-_.]*([0-9A-F]{8})(?![0-9A-Z])")]
    private static partial Regex CodeRegex();

    public static string Label(MoneyEntryType t) => t switch
    {
        MoneyEntryType.Nap => "Nạp tiền",
        MoneyEntryType.ThanhToan => "Trả tiền dịch vụ",
        MoneyEntryType.HoanLuot => "Trả lại vào ví",
        MoneyEntryType.RutTien => "Trạm trả lại tiền",
        MoneyEntryType.HuyNap => "Hủy lần nạp",
        _ => t.ToString(),
    };

    public static string Label(MoneyMethod? m) => m switch
    {
        MoneyMethod.TienMat => "Tiền mặt", MoneyMethod.ChuyenKhoan => "Chuyển khoản", _ => "",
    };

    public static string Money(decimal v) => $"{v:N0} đ".Replace(',', '.');
}
