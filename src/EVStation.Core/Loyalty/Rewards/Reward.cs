using EVStation.Core.Shared;

namespace EVStation.Core.Loyalty;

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

/// <summary>Mã khuyến mãi khách nhận khi đổi điểm. Bút toán trừ/hoàn: (PartnerRedeem, Id).</summary>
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
