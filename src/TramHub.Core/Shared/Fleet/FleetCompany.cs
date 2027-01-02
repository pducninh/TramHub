namespace TramHub.Core.Shared.Fleet;

/// <summary>
/// Khách doanh nghiệp (đội xe dịch vụ: taxi, xe công nghệ, giao hàng...) của một chủ đầu tư.
/// Nhận diện lượt sạc của doanh nghiệp qua BIỂN SỐ xe trên phiếu tích điểm hoặc SĐT tài xế đã đăng ký.
/// Dùng chung cho mọi module (sau này POS / rửa xe cũng thống kê theo doanh nghiệp).
/// </summary>
public class FleetCompany : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Ten { get; set; } = string.Empty;
    public string? MaSoThue { get; set; }
    public string? NguoiLienHe { get; set; }
    public string? SoDienThoai { get; set; }
    public string? Email { get; set; }
    public DateTime? NgayKy { get; set; }
    public string? GhiChu { get; set; }

    /// <summary>
    /// Hệ số nhân điểm cho TÀI XẾ có SĐT trong danh sách của doanh nghiệp (1 = không thưởng thêm).
    /// Chỉ áp dụng theo SĐT tài xế do chủ trạm nhập — không theo biển số khách tự khai (chống khai khống).
    /// </summary>
    public decimal HeSoDiem { get; set; } = 1m;

    /// <summary>Tài xế xe dịch vụ (VD Xanh SM): SĐT trong danh sách được tích điểm bằng ảnh không có mã dịch vụ (lịch sử sạc hoặc màn hình trụ).</summary>
    public bool ChoGuiAnhTru { get; set; }

    public bool DangHoatDong { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public List<FleetVehicle> Vehicles { get; set; } = new();
    public List<FleetDriver> Drivers { get; set; } = new();
}

/// <summary>Xe thuộc doanh nghiệp — một biển số chỉ thuộc một doanh nghiệp trong cùng chủ đầu tư.</summary>
public class FleetVehicle : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int FleetCompanyId { get; set; }

    /// <summary>Biển số chuẩn hóa (<see cref="VehiclePlate.Normalize"/>).</summary>
    public string BienSo { get; set; } = string.Empty;
    public string? GhiChu { get; set; }
    public DateTime NgayThem { get; set; } = DateTime.Now;

    public FleetCompany? FleetCompany { get; set; }
}

/// <summary>Tài xế thuộc doanh nghiệp (theo SĐT) — được hưởng hệ số điểm của doanh nghiệp.</summary>
public class FleetDriver : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int FleetCompanyId { get; set; }

    /// <summary>SĐT chuẩn hóa 10 số.</summary>
    public string SoDienThoai { get; set; } = string.Empty;
    public string? HoTen { get; set; }
    public DateTime NgayThem { get; set; } = DateTime.Now;

    public FleetCompany? FleetCompany { get; set; }
}
