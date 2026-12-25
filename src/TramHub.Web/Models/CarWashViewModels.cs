using System.ComponentModel.DataAnnotations;
using TramHub.Core.CarWash;
using TramHub.Core.Shared;

namespace TramHub.Web.Models;

public sealed class CarWashBayListItem
{
    public CarWashBay Bay { get; set; } = null!;
    public string TenTram { get; set; } = string.Empty;
    public bool Online { get; set; }
    public CarWashSession? ActiveSession { get; set; }
    public int ConLaiGiay { get; set; }
    public string? QrUrl { get; set; }
    public string? QrDataUri { get; set; }
}

public sealed class CarWashBayIndexViewModel
{
    public List<CarWashBayListItem> Bays { get; set; } = new();
    public List<CarWashSession> PendingPayments { get; set; } = new();
    public List<CarWashPackage> PaidPackages { get; set; } = new();
    public CarWashSetting Setting { get; set; } = new();
    public string? TenantSlug { get; set; }
    public string ApiPollUrl { get; set; } = string.Empty;
    public int OnlineThresholdSeconds { get; set; }
    public int HoldTimeoutSeconds { get; set; }
    public int CommandTtlSeconds { get; set; }

    // Khóa bí mật hiển thị 1 lần sau khi tạo khoang hoặc cấp lại khóa.
    public string? NewDeviceId { get; set; }
    public string? NewDeviceSecret { get; set; }
    public string? NewDeviceName { get; set; }
}

public sealed class CarWashBayFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn trạm."), Display(Name = "Thuộc trạm")]
    public int StationId { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã thiết bị ESP32."), StringLength(32, MinimumLength = 3, ErrorMessage = "Mã thiết bị dài 3–32 ký tự (chữ hoa, số, '-' hoặc '_').")]
    [Display(Name = "Mã thiết bị (X-Device-Id)")]
    public string MaThietBi { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập tên khoang rửa."), StringLength(100), Display(Name = "Tên khoang rửa")]
    public string TenKhoang { get; set; } = string.Empty;

    [StringLength(300), Display(Name = "Mô tả ngắn")]
    public string? MoTa { get; set; }

    [Display(Name = "Máy lắp trong khoang")]
    public List<CarWashMachines> ThietBi { get; set; } = new();

    [Display(Name = "Đang hoạt động")]
    public bool DangHoatDong { get; set; } = true;

    public List<Station> Stations { get; set; } = new();
}

public sealed class CarWashPackageIndexViewModel
{
    public List<CarWashPackage> Packages { get; set; } = new();
    public CarWashSettingFormViewModel Setting { get; set; } = new();
}

public sealed class CarWashSettingFormViewModel
{
    [Display(Name = "Ngân hàng nhận chuyển khoản (VietQR)")]
    public string? BankBin { get; set; }

    [StringLength(32), Display(Name = "Số tài khoản ngân hàng")]
    public string? BankAccountNo { get; set; }

    [StringLength(120), Display(Name = "Tên chủ tài khoản")]
    public string? BankAccountName { get; set; }

    [Display(Name = "Cho phép thanh toán hỗn hợp (trừ điểm + trả thêm tiền phần thiếu)")]
    public bool ChoPhepThanhToanHonHop { get; set; } = true;

    [Range(100, 100000, ErrorMessage = "Giá trị quy đổi 1 điểm từ 100 đ đến 100.000 đ."), Display(Name = "Giá trị 1 điểm (VNĐ)")]
    public int GiaTriMotDiemVnd { get; set; } = 1000;

    [Range(0, 100000, ErrorMessage = "Đơn giá điện từ 0 đến 100.000 đ/kWh."), Display(Name = "Đơn giá điện rửa xe (đ/kWh)")]
    public decimal DonGiaDienVnd { get; set; } = 3858m;
}

public sealed class CarWashPackageFormViewModel
{
    public int? Id { get; set; }

    [Display(Name = "Áp dụng cho trạm")]
    public int? StationId { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên gói rửa."), StringLength(100), Display(Name = "Tên gói rửa")]
    public string TenGoi { get; set; } = string.Empty;

    [StringLength(300), Display(Name = "Mô tả")]
    public string? MoTa { get; set; }

    [Display(Name = "Khách được dùng máy nào")]
    public List<CarWashMachines> ThietBi { get; set; } = new();

    [Range(10, 3600, ErrorMessage = "Thời lượng từ 10 giây đến 3.600 giây (60 phút)."), Display(Name = "Thời lượng chạy máy (giây)")]
    public int ThoiLuongGiay { get; set; } = 180;

    /// <summary>false = một tổng thời gian chung; true = thời gian riêng từng máy (phút).</summary>
    public bool TheoTungMay { get; set; }

    [Range(1, 60, ErrorMessage = "Từ 1 đến 60 phút.")]
    public int? PhutXitNuoc { get; set; }

    [Range(1, 60, ErrorMessage = "Từ 1 đến 60 phút.")]
    public int? PhutBotTuyet { get; set; }

    [Range(1, 60, ErrorMessage = "Từ 1 đến 60 phút.")]
    public int? PhutHutBui { get; set; }

    [Range(1000, 5000000, ErrorMessage = "Giá tiền từ 1.000 đ đến 5.000.000 đ."), Display(Name = "Giá tiền mỗi lượt (VNĐ)")]
    public decimal? GiaTien { get; set; }

    [Range(1, 100000, ErrorMessage = "Số điểm từ 1 đến 100.000."), Display(Name = "Số điểm đổi trọn gói")]
    public int? SoDiem { get; set; }

    [Range(0, 100, ErrorMessage = "Điện dự kiến từ 0 đến 100 kWh/lượt."), Display(Name = "Điện dự kiến mỗi lượt (kWh)")]
    public decimal DienDuKienKwh { get; set; }

    [Range(0, 1000000, ErrorMessage = "Chi phí nước & hóa chất từ 0 đến 1.000.000 đ."), Display(Name = "Nước & hóa chất / lượt (VNĐ)")]
    public decimal ChiPhiVatTuVnd { get; set; }

    /// <summary>Đơn giá điện hiện hành của chủ đầu tư (chỉ dùng để xem trước giá vốn & lãi gộp trên form).</summary>
    public decimal DonGiaDienHienHanh { get; set; } = 3858m;

    [Display(Name = "Thứ tự hiển thị")]
    public int ThuTu { get; set; }

    [Display(Name = "Đang mở bán")]
    public bool DangMo { get; set; } = true;

    public List<Station> Stations { get; set; } = new();
}

public sealed class CarWashSessionFilterViewModel
{
    public int? StationId { get; set; }
    public int? BayId { get; set; }
    public CarWashSessionStatus? TrangThai { get; set; }
    public CarWashPaymentMethod? HinhThuc { get; set; }
    public DateTime? TuNgay { get; set; }
    public DateTime? DenNgay { get; set; }

    public List<Station> Stations { get; set; } = new();
    public List<CarWashBay> Bays { get; set; } = new();
    public List<CarWashSession> Items { get; set; } = new();

    public int TongHoanThanh { get; set; }
    public decimal TongDoanhThu { get; set; }
    public int TongDiemDaTru { get; set; }
    public int TongLoiHoacQuaHan { get; set; }
}

public sealed class CarWashStatsViewModel
{
    public string Preset { get; set; } = "30d";
    public DateTime TuNgay { get; set; }
    public DateTime DenNgay { get; set; }
    public int? StationId { get; set; }
    public List<Station> Stations { get; set; } = new();
    public CarWashStatsReport Report { get; set; } = new();
}

public sealed class CarWashPromotionFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên chương trình khuyến mãi."), StringLength(120), Display(Name = "Tên chương trình")]
    public string Ten { get; set; } = string.Empty;

    [StringLength(300), Display(Name = "Mô tả ngắn cho khách")]
    public string? MoTa { get; set; }

    [Display(Name = "Loại khuyến mãi")]
    public CarWashPromoType Loai { get; set; } = CarWashPromoType.TichLuotMienPhi;

    [Display(Name = "Hình thức ưu đãi")]
    public CarWashDiscountType KieuGiam { get; set; } = CarWashDiscountType.MienPhi;

    [Range(0, 5000000, ErrorMessage = "Giá trị giảm không hợp lệ."), Display(Name = "Giá trị giảm (% hoặc VNĐ)")]
    public decimal GiaTriGiam { get; set; }

    [Range(0, 5000000, ErrorMessage = "Mức giảm tối đa không hợp lệ."), Display(Name = "Giảm tối đa / Trần giá gói (VNĐ)")]
    public decimal? GiamToiDaVnd { get; set; }

    [Range(1, 100, ErrorMessage = "Số lượt yêu cầu từ 1 đến 100."), Display(Name = "Số lượt hoàn thành cần đạt")]
    public int SoLuotYeuCau { get; set; } = 5;

    [Display(Name = "Chu kỳ tính lượt")]
    public CarWashPromoCycle ChuKyTichLuot { get; set; } = CarWashPromoCycle.ThangDuongLich;

    [Display(Name = "Từ giờ (HH:mm)")]
    public string? TuGio { get; set; }

    [Display(Name = "Đến giờ (HH:mm)")]
    public string? DenGio { get; set; }

    [Range(0.1, 1000, ErrorMessage = "Số kWh tối thiểu từ 0,1 đến 1.000."), Display(Name = "Sạc tối thiểu (kWh)")]
    public decimal? SacToiThieuKwh { get; set; } = 20m;

    [Range(1, 168, ErrorMessage = "Trong vòng 1 đến 168 giờ (7 ngày)."), Display(Name = "Trong vòng (giờ gần nhất)")]
    public int SacTrongSoGio { get; set; } = 24;

    [Display(Name = "Áp dụng tại trạm")]
    public int? StationId { get; set; }

    [Display(Name = "Áp dụng cho gói rửa")]
    public int? PackageId { get; set; }

    [Display(Name = "Từ ngày")]
    public DateTime? TuNgay { get; set; }

    [Display(Name = "Đến ngày")]
    public DateTime? DenNgay { get; set; }

    [Display(Name = "Ưu tiên (số lớn hơn ưu tiên trước)")]
    public int UuTien { get; set; }

    [Display(Name = "Đang bật")]
    public bool DangBat { get; set; } = true;

    public List<Station> Stations { get; set; } = new();
    public List<CarWashPackage> Packages { get; set; } = new();
}

/// <summary>Trang "Hướng dẫn lắp tủ" (<c>/Manage/LapTuRuaXe</c>).</summary>
public sealed class CarWashInstallViewModel
{
    /// <summary>Phiên bản chương trình trong tệp .ino tải về.</summary>
    public string? PhienBan { get; init; }
    /// <summary>Máy chủ đã cấu hình khóa công khai kiểm chữ ký (<c>CarWash:FirmwarePublicKeyPem</c>).</summary>
    public bool CoKhoaKiemChuKy { get; init; }
    public string MayChu { get; init; } = "";
    public int TongKhoang { get; init; }
    /// <summary>Khoang chưa tự cập nhật qua mạng được (chưa kết nối lần nào hoặc chương trình &lt; 1.5.0).</summary>
    public IReadOnlyList<CarWashInstallBay> CanNapDay { get; init; } = [];
}

public sealed record CarWashInstallBay(string Tram, string Khoang, string MaThietBi, string? PhienBan);
