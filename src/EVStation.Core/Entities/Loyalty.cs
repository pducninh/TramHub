using EVStation.Core.Wallet;

namespace EVStation.Core.Entities;

/// <summary>Khách hàng (tài xế) — định danh toàn nền tảng bằng số điện thoại.</summary>
public class Customer
{
    public int Id { get; set; }
    public string SoDienThoai { get; set; } = string.Empty;
    public string? HoTen { get; set; }
    public string? BienSo { get; set; }

    /// <summary>Có mật khẩu sau khi kích hoạt; chưa kích hoạt thì chỉ được nhận điểm.</summary>
    public string? MatKhauHash { get; set; }
    public DateTime? KichHoatLuc { get; set; }

    /// <summary>SHA-256 của mã kích hoạt một lần (link/QR nhân viên cấp tại quầy), hạn 10 phút.</summary>
    public string? KichHoatTokenHash { get; set; }
    public DateTime? KichHoatHetHan { get; set; }

    public int SoLanSaiMatKhau { get; set; }
    public DateTime? KhoaDen { get; set; }

    /// <summary>Đổi khi đổi mật khẩu / khóa — phiên đăng nhập cũ hết hiệu lực.</summary>
    public string BaoMatStamp { get; set; } = Guid.NewGuid().ToString("N");

    public bool DangHoatDong { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public bool DaKichHoat => KichHoatLuc != null && MatKhauHash != null;
}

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

    /// <summary>Mã phiên — duy nhất toàn nền tảng: mỗi phiên chỉ tích điểm một lần.</summary>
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

public enum LedgerType
{
    Cong = 1,
    Tru = 2,
    Hoan = 3,
    HetHan = 4,
    DieuChinh = 5,
}

/// <summary>Sổ cái điểm theo ví (khách × chủ đầu tư). Số dư = tổng SoDiem; không sửa trực tiếp.</summary>
public class PointLedger : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int CustomerId { get; set; }
    public LedgerType Loai { get; set; }

    /// <summary>Có dấu: cộng dương, trừ âm.</summary>
    public int SoDiem { get; set; }

    /// <summary>Module phát sinh bút toán.</summary>
    public SourceModule SourceModule { get; set; } = SourceModule.Loyalty;

    /// <summary>Mã nghiệp vụ của module: mã phiên sạc (Loyalty), Id mã khuyến mãi (PartnerRedeem), số hóa đơn (Pos), mã lượt rửa (CarWash).</summary>
    public string? ReferenceId { get; set; }

    public long? ClaimId { get; set; }
    public long? RedemptionId { get; set; }
    public DateTime? HetHanLuc { get; set; }
    public string? GhiChu { get; set; }
    public string? NguoiTaoId { get; set; }
    public string? NguoiTaoTen { get; set; }
    public DateTime ThoiGian { get; set; } = DateTime.Now;

    public Customer? Customer { get; set; }
}

/// <summary>Quà / khuyến mãi đổi bằng điểm, do chủ đầu tư đặt.</summary>
public class Reward : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Ten { get; set; } = string.Empty;
    public string? MoTa { get; set; }
    public int SoDiem { get; set; }

    /// <summary>null = không giới hạn số lượng.</summary>
    public int? SoLuongCon { get; set; }

    /// <summary>Số ngày mã khuyến mãi còn hiệu lực sau khi đổi.</summary>
    public int SoNgayHieuLuc { get; set; } = 30;

    public bool DangMo { get; set; } = true;
    public int ThuTu { get; set; }
    public DateTime NgayTao { get; set; } = DateTime.Now;
}

public enum RedemptionStatus
{
    ChuaDung = 0,
    DaDung = 1,
    HetHan = 2,
    Huy = 3,
}

/// <summary>Mã khuyến mãi khách nhận khi đổi điểm.</summary>
public class Redemption : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int CustomerId { get; set; }
    public int RewardId { get; set; }
    public string TenQua { get; set; } = string.Empty;
    public int SoDiem { get; set; }

    /// <summary>8 ký tự, duy nhất toàn nền tảng; hiển thị dạng EV-XXXX-XXXX.</summary>
    public string MaKhuyenMai { get; set; } = string.Empty;

    public DateTime NgayDoi { get; set; } = DateTime.Now;
    public DateTime HetHan { get; set; }
    public RedemptionStatus TrangThai { get; set; }
    public DateTime? DungLuc { get; set; }
    public int? StationIdDung { get; set; }
    public string? NhanVienXacNhanId { get; set; }
    public string? NhanVienXacNhanTen { get; set; }

    /// <summary>Đã nhắc khách qua Zalo trước khi mã hết hạn.</summary>
    public bool DaNhacHetHan { get; set; }

    /// <summary>Đổi mỗi lần cập nhật — chặn hai nhân viên cùng xác nhận một mã.</summary>
    public Guid PhienBan { get; set; } = Guid.NewGuid();

    public Customer? Customer { get; set; }
    public Reward? Reward { get; set; }
}

public enum AiProvider
{
    Gemini = 1,
    OpenAi = 2,
    Anthropic = 3,
}

/// <summary>Khóa AI của nền tảng (Super Admin quản lý). Khóa lưu dạng mã hóa.</summary>
public class AiKey
{
    public int Id { get; set; }
    public AiProvider NhaCungCap { get; set; }
    public string Ten { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string KhoaMaHoa { get; set; } = string.Empty;

    /// <summary>4 ký tự cuối để nhận biết khóa, không lộ khóa.</summary>
    public string? DuoiKhoa { get; set; }

    public bool DangBat { get; set; } = true;

    /// <summary>Số nhỏ dùng trước; khóa lỗi thì chuyển khóa kế tiếp.</summary>
    public int UuTien { get; set; } = 1;

    public int SoLanGoi { get; set; }
    public int SoLanLoi { get; set; }
    public DateTime? LanGoiCuoi { get; set; }
    public DateTime? LanLoiCuoi { get; set; }
    public string? LoiCuoi { get; set; }
    public DateTime NgayTao { get; set; } = DateTime.Now;
}
