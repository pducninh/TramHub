using TramHub.Core.Shared;

namespace TramHub.Core.Loyalty;

public enum ClaimStatus
{
    ChoDoiSoat = 0,
    DaXacNhan = 1,
    CanXemLai = 2,
    TuChoi = 3,
    KhongTimThay = 4,
}

public static class ClaimStatusText
{
    public static string Label(ClaimStatus s) => s switch
    {
        ClaimStatus.ChoDoiSoat => "Chờ đối soát",
        ClaimStatus.DaXacNhan => "Đã cộng điểm",
        ClaimStatus.CanXemLai => "Cần xem lại",
        ClaimStatus.TuChoi => "Từ chối",
        ClaimStatus.KhongTimThay => "Không tìm thấy phiên",
        _ => s.ToString(),
    };

    public static string Badge(ClaimStatus s) => s switch
    {
        ClaimStatus.ChoDoiSoat => "bg-info",
        ClaimStatus.DaXacNhan => "bg-success",
        ClaimStatus.CanXemLai => "bg-warning text-dark",
        ClaimStatus.TuChoi => "bg-danger",
        _ => "bg-secondary",
    };
}

/// <summary>Phiếu tích điểm khách gửi bằng ảnh chụp màn hình phiên sạc.</summary>
public class PointClaim : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public int CustomerId { get; set; }

    /// <summary>Mã phiên — duy nhất toàn nền tảng: mỗi phiên chỉ tích điểm một lần. Là ReferenceId của bút toán cộng điểm.</summary>
    public string MaPhien { get; set; } = string.Empty;

    public string AnhPath { get; set; } = string.Empty;
    public string AnhSha256 { get; set; } = string.Empty;

    public string? AiNhaCungCap { get; set; }
    public string? AiModel { get; set; }
    public string? AiJson { get; set; }

    // Thông tin đọc từ ảnh (sau khi khách xác nhận)
    public DateTime? AnhBatDau { get; set; }
    public DateTime? AnhKetThuc { get; set; }
    public decimal? AnhKwh { get; set; }
    public decimal? AnhTongTien { get; set; }
    public string? AnhDiaChi { get; set; }
    public bool KhachSuaTay { get; set; }

    /// <summary>Giờ bắt đầu giải mã từ mã phiên.</summary>
    public DateTime BatDauTheoMa { get; set; }

    public ClaimStatus TrangThai { get; set; }

    /// <summary>Lý do từ chối hoặc các điểm cần xem lại (mỗi dòng một mục).</summary>
    public string? GhiChu { get; set; }

    public long? SessionId { get; set; }

    /// <summary>Biển số xe của lượt sạc (chuẩn hóa) — để thống kê theo xe / doanh nghiệp. Khách khai, không dùng để cộng thêm điểm.</summary>
    public string? BienSo { get; set; }

    /// <summary>Hệ số điểm doanh nghiệp đã áp dụng (1 = không thưởng) — theo SĐT tài xế doanh nghiệp đăng ký.</summary>
    public decimal HeSoDiem { get; set; } = 1m;

    public int DiemDuKien { get; set; }
    public int? DiemCong { get; set; }

    public DateTime NgayGui { get; set; } = DateTime.Now;
    public DateTime? NgayXuLy { get; set; }
    public string? NguoiXuLyId { get; set; }
    public string? NguoiXuLyTen { get; set; }

    public Customer? Customer { get; set; }
    public Station? Station { get; set; }
    public ChargingSession? Session { get; set; }
}
