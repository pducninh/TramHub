using System.ComponentModel.DataAnnotations;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;

namespace TramHub.Web.Models;

public sealed class CycleQuote
{
    public int SoThang { get; init; }
    public decimal PhanTramGiam { get; init; }
    public InvoiceQuote Quote { get; init; } = default!;
    public decimal GiaMoiThang => SoThang == 0 ? 0 : Math.Round(Quote.TongTien / SoThang, 0);
}

public sealed class PlanOffer
{
    public Plan Plan { get; init; } = default!;
    public List<CycleQuote> Ky { get; init; } = new();
    public bool LaGoiHienTai { get; init; }
}

/// <summary>Trang Gói dịch vụ của chủ đầu tư.</summary>
public sealed class GoiDichVuViewModel
{
    public Tenant Tenant { get; init; } = default!;
    public Plan? Plan { get; init; }
    public TenantAccess Access { get; init; } = default!;
    public bool LaChu { get; init; }
    public int SoTramTinhPhi { get; init; }
    public List<BillingAddon> Addons { get; init; } = new();
    public List<PlanOffer> Goi { get; init; } = new();
    public Invoice? HoaDonCho { get; init; }
    public List<Invoice> HoaDon { get; init; } = new();
    public bool CoTaiKhoanNhanTien { get; init; }
    public string? DienThoaiHoTro { get; init; }
    /// <summary>Gói được chọn sẵn (từ ?goi=).</summary>
    public int? GoiChon { get; init; }

    /// <summary>Mức dùng so với giới hạn gói (trạm, nhân viên, lượt AI).</summary>
    public List<TramHub.Infrastructure.Shared.Billing.PlanUsageLine> SuDung { get; init; } = new();
    /// <summary>Link giới thiệu chủ trạm khác (null = tắt thưởng giới thiệu).</summary>
    public string? LinkGioiThieu { get; init; }
    public int NgayThuongGioiThieu { get; init; }
}

/// <summary>Hóa đơn + mã VietQR (dùng chung cho chủ đầu tư và Super Admin).</summary>
public sealed class HoaDonViewModel
{
    public Invoice Invoice { get; init; } = default!;
    public string TenChuDauTu { get; init; } = string.Empty;
    public IReadOnlyList<InvoiceLine> Lines { get; init; } = [];
    public BillingSettings Settings { get; init; } = default!;
    public string? QrDataUri { get; init; }
    public string? TenNganHang { get; init; }
    public List<Payment> Payments { get; init; } = new();
    public bool LaQuanTri { get; init; }
    /// <summary>Ảnh chuyển khoản đã gửi cho hóa đơn (mới nhất trước).</summary>
    public List<PaymentProof> Proofs { get; init; } = new();
    /// <summary>Chủ đầu tư còn gửi được ảnh chuyển khoản (hóa đơn đang chờ, chưa mở tạm, chưa đủ số ảnh).</summary>
    public bool ChoGuiAnh => !LaQuanTri && Invoice.DangCho && Settings.CoTaiKhoanNhanTien
        && Proofs.All(p => p.TrangThai != PaymentProofStatus.TamKichHoat) && Proofs.Count < PaymentProofRules.SoAnhToiDaMoiHoaDon;
}

public sealed class ThongTinHoaDonViewModel
{
    [StringLength(200)]
    [Display(Name = "Tên đơn vị / hộ kinh doanh")]
    public string? HoaDonTenDonVi { get; set; }

    [RegularExpression(@"^\d{10}(-\d{3})?$|^\d{12}$", ErrorMessage = "Mã số thuế gồm 10 số, 10 số kèm -xxx, hoặc 12 số (số định danh cá nhân).")]
    [Display(Name = "Mã số thuế")]
    public string? HoaDonMaSoThue { get; set; }

    [StringLength(300)]
    [Display(Name = "Địa chỉ xuất hóa đơn")]
    public string? HoaDonDiaChi { get; set; }

    [EmailAddress(ErrorMessage = "Email không hợp lệ.")]
    [StringLength(150)]
    [Display(Name = "Email nhận hóa đơn")]
    public string? HoaDonEmail { get; set; }
}

// ------------------------------------------------------------------ Super Admin

public sealed class PlanFormViewModel
{
    public int Id { get; set; }
    public string Ma { get; set; } = string.Empty;
    public bool LaDungThu { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên gói."), StringLength(100)]
    [Display(Name = "Tên gói")]
    public string Ten { get; set; } = string.Empty;

    [StringLength(500)]
    [Display(Name = "Mô tả ngắn")]
    public string? MoTa { get; set; }

    [Range(0, 100_000_000, ErrorMessage = "Giá không hợp lệ.")]
    [Display(Name = "Giá mỗi trạm mỗi tháng (đ)")]
    public decimal GiaTramThang { get; set; }

    [Range(1, 365)]
    [Display(Name = "Số ngày dùng thử")]
    public int SoNgayDungThu { get; set; } = 30;

    [Range(1, 10_000)]
    [Display(Name = "Tối đa số trạm (trống = không giới hạn)")]
    public int? GioiHanTram { get; set; }

    [Range(1, 1_000_000)]
    [Display(Name = "Phiếu AI / trạm / tháng (trống = không giới hạn)")]
    public int? GioiHanPhieuAiTramThang { get; set; }

    [Range(1, 1_000)]
    [Display(Name = "Nhân viên / trạm (trống = không giới hạn)")]
    public int? GioiHanNhanVienTram { get; set; }

    public List<PlanFeature> TinhNang { get; set; } = new();

    [Display(Name = "Chủ đầu tư tự mua được")]
    public bool DangBan { get; set; }

    [Display(Name = "Báo giá riêng (nút Liên hệ)")]
    public bool LienHe { get; set; }

    [Range(0, 100)]
    [Display(Name = "Thứ tự hiển thị")]
    public int ThuTu { get; set; }
}

public sealed class BillingSettingsFormViewModel
{
    [Display(Name = "Cho chủ trạm tự đăng ký dùng thử (/dang-ky)")]
    public bool ChoPhepTuDangKy { get; set; } = true;

    [Range(0, 365)]
    [Display(Name = "Ngày thưởng giới thiệu (0 = tắt)")]
    public int NgayThuongGioiThieu { get; set; } = 30;

    [Display(Name = "Ngân hàng nhận tiền")]
    public string? NganHangBin { get; set; }

    [StringLength(32), RegularExpression(@"^[0-9A-Za-z]*$", ErrorMessage = "Số tài khoản chỉ gồm chữ và số.")]
    [Display(Name = "Số tài khoản")]
    public string? SoTaiKhoan { get; set; }

    [StringLength(100)]
    [Display(Name = "Tên chủ tài khoản")]
    public string? TenTaiKhoan { get; set; }

    [Range(0, 20)]
    [Display(Name = "Thuế GTGT (%)")]
    public decimal ThueSuatPhanTram { get; set; }

    [Required, StringLength(200)]
    [Display(Name = "Kỳ trả trước (tháng:% giảm)")]
    public string KyThanhToan { get; set; } = BillingRules.DefaultCycles;

    [Range(0, 100_000_000)]
    [Display(Name = "Rửa xe IoT (đ / khoang / tháng)")]
    public decimal GiaRuaXeKhoangThang { get; set; }

    [Range(0, 100_000_000)]
    [Display(Name = "POS (đ / trạm / tháng)")]
    public decimal GiaPosTramThang { get; set; }

    [Range(0, 1_000_000)]
    [Display(Name = "Chuyển thiếu tối đa vẫn kích hoạt (đ)")]
    public decimal TienThieuChoPhep { get; set; }

    [StringLength(500)]
    [Display(Name = "Ghi chú dưới mã QR")]
    public string? GhiChuThanhToan { get; set; }

    [StringLength(200), Display(Name = "Tên công ty / đơn vị vận hành")]
    public string? TenDonVi { get; set; }

    [StringLength(300), Display(Name = "Địa chỉ trụ sở")]
    public string? DiaChiDonVi { get; set; }

    [StringLength(20), RegularExpression(@"^[0-9]{10}(-[0-9]{3})?$", ErrorMessage = "Mã số thuế gồm 10 chữ số (chi nhánh: 10 số-3 số).")]
    [Display(Name = "Mã số thuế")]
    public string? MaSoThue { get; set; }
}

public sealed class GoiCuocIndexViewModel
{
    public List<Plan> Plans { get; init; } = new();
    public Dictionary<int, int> SoChuDauTuTheoGoi { get; init; } = new();
    public BillingSettingsFormViewModel Settings { get; init; } = new();
    public List<Coupon> Coupons { get; init; } = new();
    public bool WebhookBat { get; init; }
    public string WebhookUrl { get; init; } = "";
}

public sealed class CouponFormViewModel
{
    [Required(ErrorMessage = "Vui lòng nhập mã."), StringLength(30)]
    [Display(Name = "Mã")]
    public string Ma { get; set; } = string.Empty;

    [StringLength(200)]
    [Display(Name = "Mô tả")]
    public string? MoTa { get; set; }

    [Range(0, 100)]
    [Display(Name = "Giảm %")]
    public decimal PhanTramGiam { get; set; }

    [Range(0, 100_000_000)]
    [Display(Name = "Hoặc giảm số tiền (đ)")]
    public decimal SoTienGiam { get; set; }

    [Display(Name = "Hết hạn")]
    public DateTime? HetHan { get; set; }

    [Range(1, 100_000)]
    [Display(Name = "Số lượt tối đa")]
    public int? SoLanToiDa { get; set; }

    [Display(Name = "Chỉ lần thanh toán đầu")]
    public bool ChiLanDau { get; set; }
}

public sealed class HoaDonListViewModel
{
    public List<Invoice> Items { get; init; } = new();
    public string? TrangThai { get; init; }
    public string? TuKhoa { get; init; }
    public int SoCho { get; init; }
    public decimal TienCho { get; init; }
    public decimal DaThuThangNay { get; init; }
    /// <summary>Số ảnh chuyển khoản đang chờ Super Admin (mở tạm + chưa khớp).</summary>
    public int SoAnhCho { get; init; }
}

public sealed class TaoHoaDonViewModel
{
    public int TenantId { get; set; }
    public string TenChuDauTu { get; set; } = string.Empty;
    public List<Plan> Plans { get; set; } = new();

    [Display(Name = "Gói")]
    public int PlanId { get; set; }

    [Range(1, 36, ErrorMessage = "Số tháng từ 1 đến 36.")]
    [Display(Name = "Số tháng")]
    public int SoThang { get; set; } = 12;

    [Range(1, 10_000)]
    [Display(Name = "Số trạm tính phí (trống = số trạm đang hoạt động)")]
    public int? SoTram { get; set; }

    [Range(0, 1_000_000_000)]
    [Display(Name = "Giảm thêm (đ)")]
    public decimal GiamThem { get; set; }

    [StringLength(300)]
    [Display(Name = "Ghi chú")]
    public string? GhiChu { get; set; }
}

/// <summary>Trang gói của một chủ đầu tư (Super Admin).</summary>
public sealed class TenantBillingViewModel
{
    public Tenant Tenant { get; init; } = default!;
    public TenantAccess Access { get; init; } = default!;
    public List<Plan> Plans { get; init; } = new();
    public List<Invoice> Invoices { get; init; } = new();
    public List<SubscriptionHistory> History { get; init; } = new();
    public int SoTramHoatDong { get; init; }
}

public sealed class PlatformDashboardViewModel
{
    public decimal Mrr { get; init; }
    public decimal DoanhThuThangNay { get; init; }
    public decimal DoanhThuThangTruoc { get; init; }
    public int TramTraPhi { get; init; }
    public Dictionary<TenantLifecycle, int> TheoTrangThai { get; init; } = new();
    public int TongChuDauTu { get; init; }
    public int DaDungThu { get; init; }
    public int DungThuDaChuyenDoi { get; init; }
    public int HoaDonCho { get; init; }
    public decimal TienCho { get; init; }
    public List<ExpiringTenant> SapHetHan { get; init; } = new();
    public List<(string Thang, decimal DoanhThu)> DoanhThu6Thang { get; init; } = new();
}

public sealed record ExpiringTenant(int Id, string Ten, string? SoDienThoai, string TenGoi, TenantAccess Access, bool CoHoaDonCho);

/// <summary>Pháp nhân vận hành nền tảng (từ BillingSettings) cho trang Điều khoản / Quyền riêng tư.</summary>
public sealed record OperatorInfo(string? TenDonVi, string? DiaChi, string? MaSoThue);
