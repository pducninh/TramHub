namespace TramHub.Core.Shared.Billing;

/// <summary>Cấu hình thu phí của nền tảng (một dòng duy nhất, Id = 1).</summary>
public class BillingSettings
{
    public int Id { get; set; } = 1;

    /// <summary>Tài khoản nhận tiền (VietQR).</summary>
    public string? NganHangBin { get; set; }
    public string? SoTaiKhoan { get; set; }
    public string? TenTaiKhoan { get; set; }

    /// <summary>Thuế GTGT (%) — dịch vụ phần mềm có thể thuộc diện không chịu thuế: kế toán xác nhận rồi mới đặt.</summary>
    public decimal ThueSuatPhanTram { get; set; }

    /// <summary>Các kỳ trả trước "số tháng:% giảm", cách nhau bởi dấu chấm phẩy. VD "1:0;3:0;6:5;12:15;24:25".</summary>
    public string KyThanhToan { get; set; } = BillingRules.DefaultCycles;

    /// <summary>Giá module thêm theo đơn vị mỗi tháng.</summary>
    public decimal GiaRuaXeKhoangThang { get; set; } = 149_000;
    public decimal GiaPosTramThang { get; set; } = 199_000;

    /// <summary>Chuyển thiếu không quá số này vẫn coi như đã thanh toán đủ.</summary>
    public decimal TienThieuChoPhep { get; set; } = 10_000;

    /// <summary>Ghi chú hiện dưới mã QR (VD giờ làm việc, số điện thoại hỗ trợ).</summary>
    public string? GhiChuThanhToan { get; set; }

    /// <summary>Cho chủ trạm tự đăng ký dùng thử ở trang đăng ký công khai.</summary>
    public bool ChoPhepTuDangKy { get; set; } = true;

    /// <summary>Số ngày tặng cho CẢ người giới thiệu và người được giới thiệu khi người được giới thiệu trả phí lần đầu (0 = tắt).</summary>
    public int NgayThuongGioiThieu { get; set; } = 30;

    /// <summary>Pháp nhân vận hành nền tảng — hiện ở Chính sách quyền riêng tư, Điều khoản sử dụng (trống thì chỉ hiện tên thương hiệu).</summary>
    public string? TenDonVi { get; set; }
    public string? DiaChiDonVi { get; set; }
    public string? MaSoThue { get; set; }

    public DateTime CapNhatLuc { get; set; } = DateTime.Now;

    public bool CoTaiKhoanNhanTien =>
        !string.IsNullOrWhiteSpace(NganHangBin) && !string.IsNullOrWhiteSpace(SoTaiKhoan);
}

public enum InvoiceStatus
{
    ChoThanhToan = 1,
    MotPhan = 2,
    DaThanhToan = 3,
    DaHuy = 4,
}

/// <summary>Hóa đơn phí dịch vụ của chủ đầu tư (một kỳ gia hạn / chuyển gói).</summary>
public class Invoice : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>Số hóa đơn = nội dung chuyển khoản (VD TH000123). Gán ngay sau khi có Id.</summary>
    public string? Ma { get; set; }

    public int PlanId { get; set; }
    public string TenGoi { get; set; } = string.Empty;
    public int SoTram { get; set; }
    public int SoThang { get; set; }

    /// <summary>Danh sách dòng tiền (JSON <see cref="InvoiceLine"/>).</summary>
    public string ChiTiet { get; set; } = "[]";

    public decimal TienTruocGiam { get; set; }
    public decimal PhanTramGiam { get; set; }
    public decimal TienGiam { get; set; }
    public decimal ThueSuatPhanTram { get; set; }
    public decimal TienThue { get; set; }
    public decimal TongTien { get; set; }
    public decimal DaTra { get; set; }

    public InvoiceStatus TrangThai { get; set; } = InvoiceStatus.ChoThanhToan;
    public DateTime NgayTao { get; set; } = DateTime.Now;
    public DateTime HanThanhToan { get; set; }
    public DateTime? NgayThanhToan { get; set; }

    /// <summary>Kỳ sử dụng được kích hoạt khi thanh toán đủ.</summary>
    public DateTime? KyTu { get; set; }
    public DateTime? KyDen { get; set; }

    /// <summary>Hệ thống tự tạo trước hạn (gia hạn định kỳ).</summary>
    public bool TuDongTao { get; set; }
    public string? NguoiTao { get; set; }
    public string? GhiChu { get; set; }

    // Thông tin xuất hóa đơn tại thời điểm tạo.
    public string? HoaDonTenDonVi { get; set; }
    public string? HoaDonMaSoThue { get; set; }
    public string? HoaDonDiaChi { get; set; }
    public string? HoaDonEmail { get; set; }

    // Mã giảm giá đã áp (ghi lại để đối chiếu; số lượt dùng chỉ tăng khi hóa đơn được thanh toán đủ)
    public string? MaGiamGia { get; set; }
    public decimal TienGiamMa { get; set; }

    public Tenant? Tenant { get; set; }
    public Plan? Plan { get; set; }

    public decimal ConThieu => Math.Max(0, TongTien - DaTra);
    public bool DangCho => TrangThai is InvoiceStatus.ChoThanhToan or InvoiceStatus.MotPhan;
}

public sealed record InvoiceLine(string MoTa, decimal SoLuong, string DonVi, decimal DonGiaThang, int SoThang, decimal ThanhTien);

public enum PaymentSource
{
    /// <summary>Super Admin xác nhận đã nhận tiền.</summary>
    XacNhanTay = 1,
    /// <summary>Webhook biến động số dư ngân hàng (giai đoạn 5B).</summary>
    NganHang = 2,
}

/// <summary>Một khoản tiền chủ đầu tư đã trả. Mã giao dịch ngân hàng duy nhất — không ghi nhận hai lần.</summary>
public class Payment : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public long? InvoiceId { get; set; }
    public decimal SoTien { get; set; }
    public PaymentSource Nguon { get; set; }
    public string? MaGiaoDich { get; set; }
    public string? NoiDung { get; set; }
    public DateTime ThoiGian { get; set; } = DateTime.Now;
    public string? NguoiXacNhan { get; set; }
    public string? GhiChu { get; set; }

    public Invoice? Invoice { get; set; }
}

public enum SubscriptionChange
{
    DungThu = 1,
    ThanhToan = 2,
    GiaHanDungThu = 3,
    TangNgay = 4,
    DoiGoi = 5,
    ChuyenDoi = 6,
    ThuongGioiThieu = 7,
    MoTam = 8,
    HuyMoTam = 9,
    HetMoTam = 10,
}

/// <summary>Lịch sử thay đổi gói / hạn dùng (chỉ thêm, không sửa).</summary>
public class SubscriptionHistory : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public SubscriptionChange Loai { get; set; }
    public int? PlanId { get; set; }
    public string TenGoi { get; set; } = string.Empty;
    public DateTime? HetHanCu { get; set; }
    public DateTime? HetHanMoi { get; set; }
    public long? InvoiceId { get; set; }
    public string? GhiChu { get; set; }
    public string? NguoiThucHien { get; set; }
    public DateTime ThoiGian { get; set; } = DateTime.Now;
}

public static class SubscriptionChanges
{
    public static string Label(SubscriptionChange c) => c switch
    {
        SubscriptionChange.DungThu => "Bắt đầu dùng thử",
        SubscriptionChange.ThanhToan => "Thanh toán gia hạn",
        SubscriptionChange.GiaHanDungThu => "Gia hạn dùng thử",
        SubscriptionChange.TangNgay => "Tặng ngày sử dụng",
        SubscriptionChange.DoiGoi => "Đổi gói / hạn (quản trị)",
        SubscriptionChange.ChuyenDoi => "Chuyển sang tính phí",
        SubscriptionChange.ThuongGioiThieu => "Thưởng giới thiệu",
        SubscriptionChange.MoTam => "Mở tạm theo ảnh chuyển khoản",
        SubscriptionChange.HuyMoTam => "Hủy mở tạm (ảnh bị từ chối)",
        SubscriptionChange.HetMoTam => "Hết hạn mở tạm",
        _ => c.ToString(),
    };
}

public static class InvoiceStatuses
{
    public static string Label(InvoiceStatus s) => s switch
    {
        InvoiceStatus.ChoThanhToan => "Chờ thanh toán",
        InvoiceStatus.MotPhan => "Thanh toán một phần",
        InvoiceStatus.DaThanhToan => "Đã thanh toán",
        InvoiceStatus.DaHuy => "Đã hủy",
        _ => s.ToString(),
    };

    public static string Badge(InvoiceStatus s) => s switch
    {
        InvoiceStatus.ChoThanhToan => "text-bg-warning",
        InvoiceStatus.MotPhan => "text-bg-info",
        InvoiceStatus.DaThanhToan => "text-bg-success",
        _ => "text-bg-secondary",
    };
}
