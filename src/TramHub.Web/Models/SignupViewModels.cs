using System.ComponentModel.DataAnnotations;
using TramHub.Core.Shared.Billing;

namespace TramHub.Web.Models;

public class DangKyViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập tên trạm hoặc đơn vị.")]
    [StringLength(150, ErrorMessage = "Tên tối đa 150 ký tự.")]
    [Display(Name = "Tên trạm / đơn vị")]
    public string TenDonVi { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập họ tên.")]
    [StringLength(100, ErrorMessage = "Họ tên tối đa 100 ký tự.")]
    [Display(Name = "Họ tên của bạn")]
    public string HoTen { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập số điện thoại.")]
    [Display(Name = "Số điện thoại (dùng để đăng nhập)")]
    public string SoDienThoai { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng đặt mật khẩu.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Mật khẩu từ 8 ký tự, có ít nhất 1 chữ số.")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu")]
    public string MatKhau { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
    [StringLength(150)]
    [Display(Name = "Email (nhận hóa đơn, không bắt buộc)")]
    public string? Email { get; set; }

    [Display(Name = "Tỉnh / thành phố")]
    public string? TinhThanh { get; set; }

    [StringLength(80)]
    [Display(Name = "Mã giới thiệu (nếu có)")]
    public string? MaGioiThieu { get; set; }

    [Display(Name = "Tôi đồng ý với Điều khoản sử dụng và Chính sách quyền riêng tư")]
    public bool DongY { get; set; }

    /// <summary>Ô bẫy chống máy tự điền (ẩn với người thật).</summary>
    public string? Website { get; set; }

    public string? TenNguoiGioiThieu { get; set; }
    public bool LaDaiLy { get; set; }
    public int SoNgayDungThu { get; set; } = 30;
}

public class BangGiaViewModel
{
    public Plan? DungThu { get; set; }
    public List<Plan> Plans { get; set; } = new();
    public List<BillingCycle> Cycles { get; set; } = new();
    public decimal GiaRuaXeKhoangThang { get; set; }
    public decimal ThueSuatPhanTram { get; set; }
    public bool ChoPhepTuDangKy { get; set; }
}

public enum OnboardingStepKey { Tram, AnhTram, QuaTang, Excel, QrTichDiem, Zalo }

public sealed record OnboardingStep(OnboardingStepKey Key, string Ten, string MoTa, bool Xong, string Link, string NutChu);

public class BatDauViewModel
{
    public string TenChuDauTu { get; set; } = string.Empty;
    public List<OnboardingStep> Steps { get; set; } = new();
    public int SoXong => Steps.Count(s => s.Xong);
    public bool XongHet => Steps.All(s => s.Xong);
    public OnboardingStep? Tiep => Steps.FirstOrDefault(s => !s.Xong);
}
