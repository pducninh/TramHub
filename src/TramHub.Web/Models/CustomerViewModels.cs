using TramHub.Core.Shared.Wallet;
using System.ComponentModel.DataAnnotations;
using TramHub.Core.Shared;
using TramHub.Core.Loyalty;
using TramHub.Infrastructure.Loyalty;

namespace TramHub.Web.Models;

public class GuiPhieuViewModel
{
    /// <summary>Trạm nhận ảnh màn hình trụ của tài xế không có ứng dụng VinFast.</summary>
    public bool NhanAnhTru { get; set; }
    public string? MaTram { get; set; }
    public string? TenTram { get; set; }
    public string? SoDienThoai { get; set; }
    public string? Loi { get; set; }
    public List<PointRateRule> KhungGioUuDai { get; set; } = new();
}

/// <summary>Trang xác nhận sau khi AI đọc ảnh.</summary>
public class XacNhanPhieuViewModel
{
    public string Token { get; set; } = string.Empty;
    public string? TenantSlug { get; set; }
    public string SoDienThoai { get; set; } = string.Empty;
    public bool KhachMoi { get; set; }
    public string? TenKhachChe { get; set; }
    /// <summary>Ví đã đặt mật khẩu — chưa thì trang nhắc khách kích hoạt.</summary>
    public bool DaKichHoat { get; set; }
    public string? TenTram { get; set; }
    public bool AiDocDuoc { get; set; }
    public bool KhongCoKhoaAi { get; set; }
    public string? Loi { get; set; }

    // Thông tin trên ảnh — khách sửa được nếu AI đọc sai
    public string? MaPhien { get; set; }
    public bool AiDocDuocMaPhien => AiDocDuoc && SessionIdDecoder.Normalize(MaPhien) != null;
    public DateTime? Ngay { get; set; }
    public string? GioCam { get; set; }
    public string? GioRut { get; set; }
    public string? Kwh { get; set; }
    public string? TongTien { get; set; }
    public string? DiaChi { get; set; }

    [StringLength(150)] public string? HoTen { get; set; }
    [StringLength(20)] public string? BienSo { get; set; }

    /// <summary>Trạm khách chọn khi nhiều trạm trùng tên trên ảnh.</summary>
    public int? TramId { get; set; }
    /// <summary>Các trạm để khách chọn khi trùng tên hoặc chưa nhận ra trạm (trống = đã rõ trạm, không hỏi).</summary>
    public IReadOnlyList<StationCandidate> TramCanChon { get; set; } = [];
    public bool KhongNhanRaTram { get; set; }

    public bool CoTheUocTinhDiem { get; set; }
    public int DiemUocTinh { get; set; }
    /// <summary>Hệ số điểm doanh nghiệp (lớn hơn 1 khi SĐT là tài xế doanh nghiệp đăng ký với chủ trạm).</summary>
    public decimal HeSoDiem { get; set; } = 1m;
    /// <summary>Biển số các xe khách từng dùng (dạng hiển thị) — hiện thành nút chọn nhanh.</summary>
    public List<string> XeDaDung { get; set; } = new();

    public static XacNhanPhieuViewModel From(ReceiptData r) => new()
    {
        MaPhien = r.MaPhien,
        Ngay = r.BatDau?.Date ?? r.KetThuc?.Date,
        GioCam = r.BatDau?.ToString("HH:mm"),
        GioRut = r.KetThuc?.ToString("HH:mm"),
        Kwh = r.Kwh?.ToString("0.###", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")),
        TongTien = r.TongTien?.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")),
        DiaChi = r.DiaChi,
    };
}

/// <summary>Kết quả gửi phiếu (lưu qua TempData để tải lại trang không gửi lại).</summary>
public class KetQuaPhieuViewModel
{
    public ClaimStatus TrangThai { get; set; }
    public bool BiTuChoi { get; set; }
    public List<string> LyDo { get; set; } = new();
    public List<string> CanXemLai { get; set; } = new();
    public string? MaPhien { get; set; }
    public int DiemDuKien { get; set; }
    public int? DiemCong { get; set; }
    public bool PhienSacHomNay { get; set; }
    public int SoDuVi { get; set; }
    public string? TenTram { get; set; }
    public string? TenChuDauTu { get; set; }
    public bool KhachMoi { get; set; }
    public bool DaKichHoat { get; set; }
    public string? SoDienThoaiChe { get; set; }
    public string? TenantSlug { get; set; }
}

public class KhachDangNhapViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập số điện thoại.")]
    [Display(Name = "Số điện thoại")]
    public string SoDienThoai { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu.")]
    [DataType(DataType.Password), Display(Name = "Mật khẩu")]
    public string MatKhau { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}

public class KichHoatViewModel
{
    public string Token { get; set; } = string.Empty;
    public string? SoDienThoaiChe { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu.")]
    [DataType(DataType.Password), Display(Name = "Mật khẩu mới (ít nhất 8 ký tự, có chữ số)")]
    public string MatKhau { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập lại mật khẩu.")]
    [Compare(nameof(MatKhau), ErrorMessage = "Hai mật khẩu không khớp.")]
    [DataType(DataType.Password), Display(Name = "Nhập lại mật khẩu")]
    public string NhapLai { get; set; } = string.Empty;
}

/// <summary>Trang chủ của khách: ví đang xem, lối tắt dịch vụ của trạm đó, vài phiếu gần nhất.</summary>
public class TrangChuKhachViewModel
{
    public string SoDienThoai { get; set; } = string.Empty;
    public string? HoTen { get; set; }
    public string? BienSo { get; set; }
    /// <summary>Mọi ví của khách, kể cả nơi mới mở tài khoản chưa có điểm.</summary>
    public List<WalletInfo> Vi { get; set; } = new();
    public WalletInfo? DangXem { get; set; }
    /// <summary>Lối tắt của trạm đang xem; null = trạm chưa có dịch vụ → ẩn ô.</summary>
    public string? UrlDoiQua { get; set; }
    public string? UrlGoiMon { get; set; }
    public string? UrlRuaXe { get; set; }
    public string? UrlTheLe { get; set; }
    public string? UrlXepHang { get; set; }
    public int SoMaChuaDung { get; set; }
    public List<ViTienDong> ViTien { get; set; } = new();
    public List<PointClaim> PhieuGanDay { get; set; } = new();
    /// <summary>Có phiếu hoặc ảnh trụ để xem ở trang "Phiếu đã gửi".</summary>
    public bool CoPhieu { get; set; }
}

public sealed record ChonViModel(IReadOnlyList<WalletInfo> Vi, int? DangXem, string Action);

public class LichSuDiemViewModel
{
    public WalletInfo Vi { get; set; } = null!;
    public List<WalletInfo> CacVi { get; set; } = new();
    public PointHistoryPage Trang { get; set; } = null!;
    public bool TrangDau { get; set; }
}

public class PhieuDaGuiViewModel
{
    public List<PointClaim> Phieu { get; set; } = new();
    /// <summary>Ảnh màn hình trụ đã gửi, chưa thành phiếu tích điểm.</summary>
    public List<DriverCharge> PhieuTaiXe { get; set; } = new();
}

/// <summary>Trang "Tài khoản" của khách: xe, Zalo, giới thiệu, đăng xuất, xóa tài khoản.</summary>
public class XepHangKhachViewModel
{
    public required Tenant ChuDauTu { get; init; }
    /// <summary>Các ví có bảng xếp hạng (để chuyển qua lại).</summary>
    public List<WalletInfo> CacVi { get; init; } = new();
    public DateTime Thang { get; init; }
    public bool ThangTruoc { get; init; }
    public IReadOnlyList<LeaderEntry> Bang { get; init; } = [];
    public LeaderPosition? CuaToi { get; init; }
    public int ToiId { get; init; }
    public bool DangAn { get; init; }
}

public class TaiKhoanKhachViewModel
{
    public string? MaGioiThieu { get; set; }
    public string? LinkGioiThieu { get; set; }
    public int SoBanDaGioiThieu { get; set; }
    public string SoDienThoai { get; set; } = string.Empty;
    public string? HoTen { get; set; }
    public List<string> ZaloDaLienKet { get; set; } = new();
    /// <summary>"Xe của tôi" — phần tử đầu là xe đang dùng.</summary>
    public List<CustomerVehicle> Xe { get; set; } = new();
    public string? MaLienKetZalo { get; set; }
}

/// <summary>Ví tiền nạp trước ở một chủ trạm (còn tiền, hoặc trạm đang nhận nạp).</summary>
public sealed record ViTienDong(int TenantId, string Ten, string? Slug, decimal SoDu, bool ChoNap);

public class NapTienViewModel
{
    public ViTienDong Vi { get; set; } = null!;
    public bool CoTaiKhoanNhan { get; set; }
    public bool TuNhanTien { get; set; }
    public MoneyTopUp? YeuCau { get; set; }
    public string? Qr { get; set; }
    public string? NganHang { get; set; }
    public string? SoTaiKhoan { get; set; }
    public string? ChuTaiKhoan { get; set; }
    public List<MoneyLedger> LichSu { get; set; } = new();
}

public class QuaKhachViewModel
{
    public int TenantId { get; set; }
    public string TenChuDauTu { get; set; } = string.Empty;
    public int SoDu { get; set; }
    public List<Reward> Qua { get; set; } = new();
}

public class MaKhachItem
{
    public Redemption Ma { get; set; } = null!;
    public string TenChuDauTu { get; set; } = string.Empty;
    public string? QrDataUri { get; set; }
    /// <summary>Quà nhận tại quán: "Tên quán · Tên trạm".</summary>
    public string? NoiNhan { get; set; }
}

/// <summary>Trang khách tự xóa tài khoản.</summary>
public class XoaTaiKhoanViewModel
{
    public string SoDienThoaiChe { get; set; } = string.Empty;
    public int TongDiem { get; set; }
    public int SoMaChuaDung { get; set; }
    public decimal TienConLai { get; set; }
    public string? Loi { get; set; }
}
