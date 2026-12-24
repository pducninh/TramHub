using System.ComponentModel.DataAnnotations;

namespace TramHub.Web.Models;

public class TenantListItem
{
    public int Id { get; set; }
    public string Ten { get; set; } = string.Empty;
    public string? Slug { get; set; }
    public string? NguoiLienHe { get; set; }
    public string? SoDienThoai { get; set; }
    public bool DangHoatDong { get; set; }
    public DateTime NgayTao { get; set; }
    public int SoTram { get; set; }
    public int SoPhien { get; set; }
    public int SoTaiKhoan { get; set; }
    public bool EnableLoyalty { get; set; }
    public bool EnablePos { get; set; }
    public bool EnableCarWashIoT { get; set; }
    public DateTime? HetHan { get; set; }
    public bool LaDungThu { get; set; }
    public string? TenGoi { get; set; }
    public List<string> TinhThanh { get; set; } = new();
}

public sealed class ProvinceTenantStat
{
    public string Ten { get; set; } = string.Empty;
    public string FilterValue { get; set; } = string.Empty;
    public int SoChuDauTu { get; set; }
    public int SoTram { get; set; }
    public int SoPhien { get; set; }
}

public sealed class TenantIndexViewModel
{
    public const string ChuaKhaiBao = "__none__";

    public string? Tinh { get; set; }
    public string? TrangThai { get; set; }
    public string? TuKhoa { get; set; }

    public int TongChuDauTu { get; set; }
    public int DangHoatDong { get; set; }
    public int TongTram { get; set; }
    public int TongPhien { get; set; }
    public int SoTinhCoTram { get; set; }

    public List<ProvinceTenantStat> ThongKeTinh { get; set; } = new();
    public List<TenantListItem> DanhSach { get; set; } = new();
}

public class TenantFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên chủ đầu tư.")]
    [StringLength(200)]
    [Display(Name = "Tên chủ đầu tư / đơn vị")]
    public string Ten { get; set; } = string.Empty;

    [StringLength(80)]
    [Display(Name = "Đường dẫn ngắn (slug Zalo OA)")]
    public string? Slug { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập người liên hệ.")]
    [StringLength(150)]
    [Display(Name = "Người đại diện")]
    public string NguoiLienHe { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập số điện thoại.")]
    [Display(Name = "Số điện thoại (dùng để đăng nhập)")]
    public string SoDienThoai { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [StringLength(300)]
    [Display(Name = "Địa chỉ")]
    public string? DiaChi { get; set; }

    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Mật khẩu phải có ít nhất 8 ký tự.")]
    [Display(Name = "Mật khẩu đăng nhập")]
    public string? MatKhau { get; set; }

    // Gói dịch vụ — module bật cho chủ đầu tư
    [Display(Name = "Tích điểm sạc & đổi quà")]
    public bool EnableLoyalty { get; set; } = true;

    [Display(Name = "Bán hàng café / đồ ăn (POS)")]
    public bool EnablePos { get; set; }

    [Display(Name = "Rửa xe tự động (IoT)")]
    public bool EnableCarWashIoT { get; set; }
}
