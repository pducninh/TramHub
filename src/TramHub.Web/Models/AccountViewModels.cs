using System.ComponentModel.DataAnnotations;

namespace TramHub.Web.Models;

public class LoginViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập số điện thoại.")]
    [Display(Name = "Số điện thoại")]
    public string SoDienThoai { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu.")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu")]
    public string MatKhau { get; set; } = string.Empty;

    [Display(Name = "Ghi nhớ đăng nhập")]
    public bool GhiNho { get; set; } = true;

    public string? ReturnUrl { get; set; }
}

public class ChangePasswordViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập mật khẩu hiện tại.")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu hiện tại")]
    public string MatKhauCu { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu mới.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Mật khẩu phải có ít nhất 8 ký tự.")]
    [DataType(DataType.Password)]
    [Display(Name = "Mật khẩu mới")]
    public string MatKhauMoi { get; set; } = string.Empty;

    [Compare(nameof(MatKhauMoi), ErrorMessage = "Hai lần nhập mật khẩu mới không giống nhau.")]
    [DataType(DataType.Password)]
    [Display(Name = "Nhập lại mật khẩu mới")]
    public string NhapLai { get; set; } = string.Empty;
}

/// <summary>Bước 2 khi đăng nhập: mã 6 số từ ứng dụng xác thực, hoặc mã dự phòng.</summary>
public class TwoFactorLoginViewModel
{
    public string? Ma { get; set; }
    public bool DungMaDuPhong { get; set; }
    /// <summary>Giữ đăng nhập (theo ô "Ghi nhớ đăng nhập" ở bước 1).</summary>
    public bool GhiNho { get; set; }
    /// <summary>Không hỏi mã lại trên trình duyệt này (cookie nhớ thiết bị của Identity).</summary>
    public bool NhoThietBi { get; set; }
    public string? ReturnUrl { get; set; }
}

/// <summary>Trang bật / tắt xác thực 2 lớp của tài khoản quản trị.</summary>
public class TwoFactorSetupViewModel
{
    public bool DaBat { get; set; }
    public bool BatBuoc { get; set; }
    public int SoMaDuPhongConLai { get; set; }
    /// <summary>Khi chưa bật: khóa bí mật (nhóm 4 ký tự) và QR để thêm vào ứng dụng xác thực.</summary>
    public string? KhoaHienThi { get; set; }
    public string? QrCode { get; set; }
    public string? Loi { get; set; }
}
