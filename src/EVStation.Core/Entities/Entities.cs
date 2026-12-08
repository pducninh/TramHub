namespace EVStation.Core.Entities;

/// <summary>Dữ liệu thuộc về một chủ đầu tư — tự lọc theo chủ đầu tư đang đăng nhập.</summary>
public interface ITenantOwned
{
    int TenantId { get; set; }
}

/// <summary>Chủ đầu tư (khách thuê nền tảng).</summary>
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

    // Module theo gói cước — kiểm qua Modules/TenantModules, không đọc trực tiếp ở nơi khác.
    /// <summary>Tích điểm sạc + đổi quà (module lõi).</summary>
    public bool EnableLoyalty { get; set; } = true;
    /// <summary>Bán hàng café / đồ ăn nhanh.</summary>
    public bool EnablePos { get; set; }
    /// <summary>Điều khiển rửa xe tự động (ESP32).</summary>
    public bool EnableCarWashIoT { get; set; }

    public List<Station> Stations { get; set; } = new();
}

/// <summary>Trạm sạc. MaTram là mã trạm VinFast (VD C.LDO12762) — duy nhất toàn nền tảng.</summary>
public class Station : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string MaTram { get; set; } = string.Empty;
    public string TenTram { get; set; } = string.Empty;
    public string? DiaChi { get; set; }

    /// <summary>Các chuỗi nhận diện trạm trên ảnh chụp (mỗi dòng một chuỗi) — dùng ở GĐ2.</summary>
    public string? TenNhanDien { get; set; }

    /// <summary>Đơn giá điện (đ/kWh) để kiểm tra chéo số tiền trên ảnh.</summary>
    public decimal? DonGiaKwh { get; set; }

    public bool DangHoatDong { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public Tenant? Tenant { get; set; }
    public List<Charger> Chargers { get; set; } = new();
}

/// <summary>Loại trụ tại trạm (theo cột "Model Trụ" trong Excel), tự thêm khi nhập file.</summary>
public class Charger : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public string Model { get; set; } = string.Empty;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public Station? Station { get; set; }
}

/// <summary>Phiên sạc chính thức lấy từ file Excel chủ trạm — nguồn sự thật để đối soát.</summary>
public class ChargingSession : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public string MaPhien { get; set; } = string.Empty;
    public string? Loai { get; set; }
    public string? Model { get; set; }
    public DateTime BatDau { get; set; }
    public DateTime? Dung { get; set; }
    public DateTime? KetThuc { get; set; }
    public decimal Kwh { get; set; }
    public decimal? TongTien { get; set; }

    /// <summary>Giờ trong mã phiên khớp giờ bắt đầu (lệch ≤ 2 phút).</summary>
    public bool MaPhienKhopGio { get; set; }

    public int ImportBatchId { get; set; }
    public DateTime NgayNhap { get; set; } = DateTime.Now;

    public Station? Station { get; set; }
    public ImportBatch? ImportBatch { get; set; }
}

/// <summary>Một lần nhập file Excel.</summary>
public class ImportBatch : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string TenFile { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public int SoDong { get; set; }
    public int SoMoi { get; set; }
    public int SoTrung { get; set; }
    public int SoLoi { get; set; }
    public decimal TongKwhMoi { get; set; }
    public DateTime? TuNgay { get; set; }
    public DateTime? DenNgay { get; set; }

    /// <summary>Danh sách lỗi/cảnh báo (mỗi dòng một mục), giữ để tra soát.</summary>
    public string? ChiTiet { get; set; }

    public string? NguoiNhapId { get; set; }
    public string? NguoiNhapTen { get; set; }
    public DateTime ThoiGian { get; set; } = DateTime.Now;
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

/// <summary>Nhật ký thao tác quản trị.</summary>
public class AuditLog
{
    public long Id { get; set; }
    public int? TenantId { get; set; }
    public string? UserId { get; set; }
    public string? UserName { get; set; }
    public string HanhDong { get; set; } = string.Empty;
    public string? ChiTiet { get; set; }
    public DateTime ThoiGian { get; set; } = DateTime.Now;
}
