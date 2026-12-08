namespace EVStation.Core.Shared;

/// <summary>Chủ đầu tư (khách thuê nền tảng) — sở hữu một chuỗi trạm dịch vụ.</summary>
public class Tenant
{
    public int Id { get; set; }
    public string Ten { get; set; } = string.Empty;
    public string? NguoiLienHe { get; set; }
    public string? SoDienThoai { get; set; }
    public string? Email { get; set; }
    public string? DiaChi { get; set; }
    public bool DangHoatDong { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    // Module theo gói cước — kiểm qua TenantModules, không đọc trực tiếp ở nơi khác.
    /// <summary>Tích điểm sạc + đổi quà (module lõi).</summary>
    public bool EnableLoyalty { get; set; } = true;
    /// <summary>Bán hàng café / đồ ăn nhanh.</summary>
    public bool EnablePos { get; set; }
    /// <summary>Điều khiển rửa xe tự động (ESP32).</summary>
    public bool EnableCarWashIoT { get; set; }

    public List<Station> Stations { get; set; } = new();
}

/// <summary>
/// Trạm (điểm dịch vụ vật lý): sạc xe, café, rửa xe dùng chung một trạm.
/// MaTram là mã trạm VinFast (VD C.LDO12762) — duy nhất toàn nền tảng.
/// </summary>
public class Station : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string MaTram { get; set; } = string.Empty;
    public string TenTram { get; set; } = string.Empty;
    public string? DiaChi { get; set; }

    /// <summary>Các chuỗi nhận diện trạm trên ảnh chụp (mỗi dòng một chuỗi).</summary>
    public string? TenNhanDien { get; set; }

    /// <summary>Đơn giá điện (đ/kWh) để kiểm tra chéo số tiền trên ảnh.</summary>
    public decimal? DonGiaKwh { get; set; }

    public bool DangHoatDong { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public Tenant? Tenant { get; set; }
}

/// <summary>Nhân viên được gán trạm nào.</summary>
public class StaffStation : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int StationId { get; set; }

    public Station? Station { get; set; }
}
