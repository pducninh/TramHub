namespace TramHub.Core.Shared;

public enum CashHandoverStatus
{
    /// <summary>Nhân viên đã bấm nộp, chờ chủ trạm đếm tiền và xác nhận.</summary>
    ChoNhan = 0,
    DaNhan = 1,
}

/// <summary>
/// Chốt ca tiền mặt: nhân viên nộp lại tiền mặt đã thu (rửa xe, bán hàng của chủ trạm) cho chủ trạm.
/// Mỗi khoản thu mang <c>ChotCaId</c> của lần chốt nên không bao giờ tính hai lần. Đây chỉ là theo dõi AI đang giữ tiền —
/// KHÔNG ghi sổ thu chi (doanh thu đã tính từ chính lượt rửa / hóa đơn).
/// </summary>
public class CashHandover : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>Quán đối tác (chủ khác) mà tiền này thuộc về; null = tiền của chủ trạm. Chỉ số nguyên: Shared không tham chiếu module Bán hàng.
    /// Mọi truy vấn PHẢI lọc cột này, chủ trạm không thấy tiền của quán đối tác.</summary>
    public int? QuanId { get; set; }

    /// <summary>Nhân viên giữ tiền.</summary>
    public string UserId { get; set; } = string.Empty;
    public string HoTen { get; set; } = string.Empty;

    /// <summary>Lúc thu khoản đầu / khoản cuối trong ca.</summary>
    public DateTime TuLuc { get; set; }
    public DateTime DenLuc { get; set; }
    public int SoKhoan { get; set; }

    /// <summary>Tiền mặt hệ thống tính nhân viên phải nộp.</summary>
    public decimal TienHeThong { get; set; }

    /// <summary>Tiền của lượt rửa bị dừng / lỗi giữa chừng: không tính vào tiền phải nộp (có thể đã trả lại khách), hiện để chủ trạm hỏi lại.</summary>
    public decimal TienDungGiuaChung { get; set; }

    /// <summary>Nhân viên khai nộp.</summary>
    public decimal TienNop { get; set; }

    /// <summary>Chủ trạm đếm được.</summary>
    public decimal? TienNhan { get; set; }

    public string? GhiChu { get; set; }
    public string? GhiChuNhan { get; set; }
    public CashHandoverStatus TrangThai { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public DateTime? NhanLuc { get; set; }
    public string? NguoiNhan { get; set; }

    /// <summary>Âm = thiếu tiền, dương = thừa.</summary>
    public decimal ChenhLech => (TienNhan ?? TienNop) - TienHeThong;
}

public static class CashHandoverRules
{
    public const decimal SoTienToiDa = 1_000_000_000m;

    /// <summary>Kiểm số tiền nộp / nhận; null = hợp lệ. Lệch với hệ thống thì bắt buộc ghi lý do.</summary>
    public static string? Validate(decimal soTien, decimal tienHeThong, string? ghiChu)
    {
        if (soTien < 0 || soTien > SoTienToiDa || soTien != Math.Truncate(soTien)) return "Số tiền chưa đúng.";
        return soTien != tienHeThong && string.IsNullOrWhiteSpace(ghiChu)
            ? "Số tiền khác với hệ thống, vui lòng ghi lý do."
            : null;
    }

    public static string DiffLabel(decimal chenhLech) => chenhLech switch
    {
        0 => "Khớp",
        < 0 => $"Thiếu {-chenhLech:N0} đ".Replace(',', '.'),
        _ => $"Thừa {chenhLech:N0} đ".Replace(',', '.'),
    };
}
