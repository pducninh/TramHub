using System.ComponentModel.DataAnnotations;
using TramHub.Core.Channels.Zalo;

namespace TramHub.Web.Models;

public class ZaloOaFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên OA."), StringLength(150), Display(Name = "Tên OA (hiện trong tin nhắn)")]
    public string Ten { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập OA ID."), RegularExpression(@"^\d{5,30}$", ErrorMessage = "OA ID chỉ gồm chữ số."), Display(Name = "OA ID")]
    public string OaId { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập App ID."), RegularExpression(@"^\d{5,30}$", ErrorMessage = "App ID chỉ gồm chữ số."), Display(Name = "App ID")]
    public string AppId { get; set; } = string.Empty;

    [StringLength(500), Display(Name = "Khóa bí mật của ứng dụng (App Secret Key)")]
    public string? AppSecret { get; set; }

    [StringLength(500), Display(Name = "OA Secret Key (mục Webhook)")]
    public string? OaSecret { get; set; }

    [StringLength(3000), Display(Name = "Access token")]
    public string? AccessToken { get; set; }

    [StringLength(3000), Display(Name = "Refresh token")]
    public string? RefreshToken { get; set; }

    [Display(Name = "Đang bật")]
    public bool DangBat { get; set; } = true;

    [Display(Name = "Gửi báo cáo cuối ngày (21h) cho chủ đầu tư")]
    public bool BaoCaoCuoiNgay { get; set; } = true;

    [Display(Name = "Nhắc nhập Excel lúc 8h khi chưa có dữ liệu hôm qua")]
    public bool NhacNhapExcel { get; set; } = true;

    public bool CoAppSecret { get; set; }
    public bool CoOaSecret { get; set; }
    public bool CoAccessToken { get; set; }
    public bool CoRefreshToken { get; set; }

    /// <summary>OA chung của nền tảng (Super Admin).</summary>
    public bool LaOaChung { get; set; }

    public string WebhookUrl { get; set; } = string.Empty;
    public string? TenChuDauTu { get; set; }
}

public sealed record ZaloLogRow(DateTime ThoiGian, bool Den, string Loai, string NoiDung, string? Loi, string? Nguoi, bool Ok);

public class ZaloOaStatusViewModel
{
    public ZaloOa? Oa { get; set; }

    /// <summary>OA chung nền tảng đang thay thế (khi chủ đầu tư chưa có OA riêng).</summary>
    public string? TenOaChung { get; set; }

    public string WebhookUrl { get; set; } = string.Empty;
    public int SoKhachLienKet { get; set; }
    public int SoQuanTriLienKet { get; set; }
    public int SoNguoiQuanTam { get; set; }
    public int SoThongBaoCho { get; set; }
    public List<ZaloLogRow> NhatKy { get; set; } = new();

    // Kết nối Menu Zalo OA (không cần Zalo App API)
    public string TenChuDauTu { get; set; } = string.Empty;
    public string TenantSlug { get; set; } = string.Empty;
    public string? ZaloOaUrl { get; set; }
    public string? ZaloOaQrDataUri { get; set; }
    /// <summary>Màu thương hiệu đã lưu (null = màu nền tảng).</summary>
    public string? MauThuongHieu { get; set; }
    public string UrlTichDiem { get; set; } = string.Empty;
    public string UrlRewards { get; set; } = string.Empty;
    public string UrlCarWash { get; set; } = string.Empty;
    public string TinNhanChaoMung { get; set; } = string.Empty;
    public bool EnableLoyalty { get; set; }
    public bool EnablePos { get; set; }
    public bool EnableCarWashIoT { get; set; }

    // Kết nối OAuth v4 tự động (1 chạm) qua ứng dụng Zalo nền tảng
    public bool DaCauHinhAppNenTang { get; set; }
    public string OAuthCallbackUrl { get; set; } = string.Empty;
}

public class ZaloOaListItem
{
    public ZaloOa Oa { get; set; } = null!;
    public string? TenChuDauTu { get; set; }
    public int SoNguoiQuanTam { get; set; }
    public int SoKhachLienKet { get; set; }
}

public class ZaloCuaToiViewModel
{
    public string? TenOa { get; set; }
    public List<string> DaLienKet { get; set; } = new();
    public string? MaLienKet { get; set; }
    public int PhutHieuLuc { get; set; }
}

public class KhachOtpViewModel
{
    public string? SoDienThoai { get; set; }
    public string? MaOtp { get; set; }
    public bool DatLai { get; set; }

    /// <summary>Đã bấm gửi mã — hiện ô nhập mã.</summary>
    public bool DaGui { get; set; }

    public string? ThongBao { get; set; }
    public string? Loi { get; set; }
}
