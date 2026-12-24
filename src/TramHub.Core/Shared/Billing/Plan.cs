namespace TramHub.Core.Shared.Billing;

/// <summary>Tính năng phân theo gói (không phải module — module bật bằng cờ trên <see cref="Tenant"/>).</summary>
[Flags]
public enum PlanFeature
{
    None = 0,
    /// <summary>Kết nối Zalo OA riêng mang thương hiệu chủ trạm.</summary>
    ZaloOaRieng = 1,
    /// <summary>Tab Lợi nhuận (khung giá EVN, điện mặt trời, chia sẻ nhượng quyền).</summary>
    ThongKeLoiNhuan = 2,
    /// <summary>Khách doanh nghiệp / đội xe dịch vụ.</summary>
    DoanhNghiep = 4,
    /// <summary>API mở + webhook (gói Chuỗi).</summary>
    Api = 8,
    /// <summary>Hỗ trợ ưu tiên.</summary>
    HoTroUuTien = 16,
}

public static class PlanFeatures
{
    public static readonly IReadOnlyList<(PlanFeature Feature, string Ten)> All =
    [
        (PlanFeature.ZaloOaRieng, "Zalo OA riêng thương hiệu trạm"),
        (PlanFeature.ThongKeLoiNhuan, "Thống kê lợi nhuận, điện mặt trời, chia sẻ nhượng quyền"),
        (PlanFeature.DoanhNghiep, "Khách doanh nghiệp (đội xe dịch vụ)"),
        (PlanFeature.Api, "API mở & webhook"),
        (PlanFeature.HoTroUuTien, "Hỗ trợ ưu tiên"),
    ];

    public static string Label(PlanFeature f) => All.FirstOrDefault(x => x.Feature == f).Ten ?? f.ToString();

    /// <summary>Chưa gán gói (dữ liệu cũ / thử nghiệm) thì coi như đủ tính năng.</summary>
    public static bool Has(Plan? plan, PlanFeature feature) => plan == null || (plan.TinhNang & feature) == feature;
}

/// <summary>Mã gói cố định (giá, tên, giới hạn sửa được trong trang Super Admin).</summary>
public static class PlanCodes
{
    public const string DungThu = "DUNG_THU";
    public const string CoBan = "CO_BAN";
    public const string ChuyenNghiep = "CHUYEN_NGHIEP";
    public const string Chuoi = "CHUOI";
}

/// <summary>Gói dịch vụ bán cho chủ đầu tư (bảng cấp nền tảng, KHÔNG thuộc chủ đầu tư nào).</summary>
public class Plan
{
    public int Id { get; set; }
    public string Ma { get; set; } = string.Empty;
    public string Ten { get; set; } = string.Empty;
    public string? MoTa { get; set; }

    /// <summary>Giá mỗi trạm mỗi tháng (đ), chưa giảm giá theo kỳ, chưa thuế.</summary>
    public decimal GiaTramThang { get; set; }

    /// <summary>Gói dùng thử: miễn phí, không bán, mỗi chủ đầu tư một lần.</summary>
    public bool LaDungThu { get; set; }
    public int SoNgayDungThu { get; set; } = 30;

    /// <summary>Giới hạn (null = không giới hạn). Áp dụng từ giai đoạn 5B.</summary>
    public int? GioiHanTram { get; set; }
    public int? GioiHanPhieuAiTramThang { get; set; }
    public int? GioiHanNhanVienTram { get; set; }

    public PlanFeature TinhNang { get; set; }

    /// <summary>Chủ đầu tư tự chọn mua được trên trang Gói dịch vụ.</summary>
    public bool DangBan { get; set; } = true;
    /// <summary>Gói báo giá riêng: hiện nút "Liên hệ", Super Admin tạo hóa đơn.</summary>
    public bool LienHe { get; set; }
    public int ThuTu { get; set; }
}
