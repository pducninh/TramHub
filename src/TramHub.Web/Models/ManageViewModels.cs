using System.ComponentModel.DataAnnotations;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Discovery;
using TramHub.Core.Loyalty;
using TramHub.Infrastructure.Loyalty;

namespace TramHub.Web.Models;

public class DashboardViewModel
{
    /// <summary>Các bước khởi đầu (chỉ chủ đầu tư, khi chưa xong hết).</summary>
    public List<OnboardingStep>? KhoiDau { get; set; }

    public int SoTram { get; set; }
    public int PhienHomQua { get; set; }
    public decimal KwhHomQua { get; set; }
    public int Phien30Ngay { get; set; }
    public decimal Kwh30Ngay { get; set; }
    public decimal Tien30Ngay { get; set; }
    public decimal TienPhatQuaGio30Ngay { get; set; }
    public int SoPhienThieuKwh30Ngay { get; set; }
    public DateTime? PhienMoiNhat { get; set; }
    public ImportBatch? LanNhapGanNhat { get; set; }
    public List<DayStat> TheoNgay { get; set; } = new();
    public List<StationStat> TheoTram { get; set; } = new();
    public int PhieuCanXemLai { get; set; }
    public int PhieuTaiXeCanChon { get; set; }
    public int PhieuChoDoiSoat { get; set; }

    /// <summary>Tóm tắt Rửa xe IoT — chỉ có khi chủ đầu tư bật module CarWash.</summary>
    public CarWashDashboardSummary? RuaXe { get; set; }
}

public sealed class CarWashDashboardSummary
{
    public int TongKhoang { get; set; }
    public int KhoangOnline { get; set; }
    public int KhoangDangRua { get; set; }
    public int YeuCauChoThanhToan { get; set; }
    public int LuotHomNay { get; set; }
    public decimal DoanhThuHomNay { get; set; }
    public int DiemHomNay { get; set; }
    public int Luot30Ngay { get; set; }
    public decimal DoanhThu30Ngay { get; set; }
    public decimal ChiPhi30Ngay { get; set; }
    public decimal LoiNhuan30Ngay => DoanhThu30Ngay - ChiPhi30Ngay;
    public int Diem30Ngay { get; set; }
}

public record DayStat(DateTime Ngay, int SoPhien, decimal Kwh);
public record StationStat(string TenTram, int SoPhien, decimal Kwh);

public class StationFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mã trạm.")]
    [StringLength(50)]
    [Display(Name = "Mã trạm (đúng như trong file Excel, VD C.LDO12762)")]
    public string MaTram { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập tên trạm.")]
    [StringLength(200)]
    [Display(Name = "Tên trạm")]
    public string TenTram { get; set; } = string.Empty;

    [StringLength(300)]
    [Display(Name = "Địa chỉ")]
    public string? DiaChi { get; set; }

    [StringLength(1000)]
    [Display(Name = "Tên hiển thị trên app VinFast (mỗi dòng một cách ghi)")]
    public string? TenNhanDien { get; set; }

    [Range(0, 100000, ErrorMessage = "Đơn giá không hợp lệ.")]
    [Display(Name = "Đơn giá điện (đ/kWh)")]
    public decimal? DonGiaKwh { get; set; }

    [Display(Name = "Đang hoạt động")]
    public bool DangHoatDong { get; set; } = true;

    // ---- Hiện trên trang tìm trạm công khai ----
    [Display(Name = "Hiện trạm trên trang tìm trạm công khai")]
    public bool HienThiCongKhai { get; set; } = true;

    [Display(Name = "Tỉnh / thành phố")]
    public string? TinhThanh { get; set; }

    /// <summary>Tọa độ "vĩ độ, kinh độ" hoặc link Google Maps — đọc bằng GeoPoint.TryParse.</summary>
    [StringLength(2000)]
    [Display(Name = "Vị trí trên bản đồ")]
    public string? ViTri { get; set; }

    [StringLength(100)]
    [Display(Name = "Giờ mở cửa")]
    public string? GioMoCua { get; set; }

    [StringLength(20)]
    [Display(Name = "Số điện thoại của trạm (hiện công khai)")]
    public string? SoDienThoai { get; set; }

    [StringLength(300)]
    [Display(Name = "Link hoặc OA ID Zalo OA riêng của trạm")]
    public string? ZaloOaUrl { get; set; }

    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public string? ZaloOaUrlChuDauTu { get; set; }

    [StringLength(500)]
    [Display(Name = "Giới thiệu ngắn")]
    public string? MoTa { get; set; }

    [Range(1, 500, ErrorMessage = "Số cổng sạc từ 1 đến 500.")]
    [Display(Name = "Số cổng sạc")]
    public int? SoCongSac { get; set; }

    [Range(1, 2000, ErrorMessage = "Công suất từ 1 đến 2000 kW.")]
    [Display(Name = "Công suất tối đa (kW)")]
    public int? CongSuatToiDaKw { get; set; }

    [Range(1, 20000, ErrorMessage = "Tổng công suất từ 1 đến 20.000 kW.")]
    [Display(Name = "Tổng công suất mọi cổng (kW)")]
    public int? TongCongSuatKw { get; set; }

    public List<StationAmenity> TienIch { get; set; } = new();

    [StringLength(32, ErrorMessage = "Tên Wi-Fi tối đa 32 ký tự.")]
    [Display(Name = "Tên Wi-Fi cho khách")]
    public string? TenWifi { get; set; }

    [StringLength(63, ErrorMessage = "Mật khẩu Wi-Fi tối đa 63 ký tự.")]
    [Display(Name = "Mật khẩu Wi-Fi")]
    public string? MatKhauWifi { get; set; }

    /// <summary>Ảnh giới thiệu (chỉ hiển thị, không nhận từ form).</summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public List<StationPhoto> Anh { get; set; } = new();
}

public class StationListItem
{
    public Station Station { get; set; } = null!;
    public int SoPhien { get; set; }
    public decimal TongKwh { get; set; }
    public DateTime? PhienCuoi { get; set; }
    public List<string> Models { get; set; } = new();
    public int SoAnh { get; set; }
    /// <summary>Đường dẫn ảnh bìa thu nhỏ (null = chưa có ảnh).</summary>
    public string? AnhBia { get; set; }
}

public class StaffListItem
{
    public string Id { get; set; } = string.Empty;
    public string HoTen { get; set; } = string.Empty;
    public string? SoDienThoai { get; set; }
    public bool DangHoatDong { get; set; }
    public List<string> Trams { get; set; } = new();
}

public class StaffFormViewModel
{
    public string? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập họ tên.")]
    [StringLength(150)]
    [Display(Name = "Họ và tên")]
    public string HoTen { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập số điện thoại.")]
    [Display(Name = "Số điện thoại (dùng để đăng nhập)")]
    public string SoDienThoai { get; set; } = string.Empty;

    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Mật khẩu phải có ít nhất 8 ký tự.")]
    [Display(Name = "Mật khẩu")]
    public string? MatKhau { get; set; }

    [Display(Name = "Đang làm việc")]
    public bool DangHoatDong { get; set; } = true;

    public List<int> TramIds { get; set; } = new();
    public List<Station> TatCaTram { get; set; } = new();
}

public class ImportPageViewModel
{
    public List<ImportBatch> LichSu { get; set; } = new();
    public int SoTram { get; set; }
}

public class ImportResultViewModel
{
    public ImportOutcome Outcome { get; set; } = null!;
    public string TenFile { get; set; } = string.Empty;
}

public class SessionFilter
{
    public DateTime? TuNgay { get; set; }
    public DateTime? DenNgay { get; set; }
    public int? TramId { get; set; }
    public string? Tim { get; set; }
    public int Trang { get; set; } = 1;
}

public class SessionListViewModel
{
    public SessionFilter Loc { get; set; } = new();
    public List<ChargingSession> Items { get; set; } = new();
    public List<Station> Trams { get; set; } = new();
    public int TongSo { get; set; }
    public decimal TongKwh { get; set; }
    public decimal TongTien { get; set; }
    public decimal TongTienPhatQuaGio { get; set; }
    public int SoPhienThieuKwh { get; set; }
    public int SoTrang { get; set; }
    public const int PageSize = 50;
}
