using TramHub.Core.Shared;

namespace TramHub.Core.CarWash;

/// <summary>4 loại chương trình khuyến mãi phổ biến cho Rửa xe tự động.</summary>
public enum CarWashPromoType
{
    /// <summary>Tích lượt trong chu kỳ (VD: rửa 5 lần trong tháng → tặng 1 lần miễn phí).</summary>
    TichLuotMienPhi = 1,
    /// <summary>Giờ vàng / khung giờ thấp điểm (VD: 11h–14h giảm 20% hoặc giảm 5.000đ).</summary>
    KhungGioVang = 2,
    /// <summary>Ưu đãi lượt rửa đầu tiên cho khách đã đăng nhập.</summary>
    KhachLanDau = 3,
    /// <summary>Combo Sạc + Rửa xe: khách sạc từ X kWh trong N giờ gần nhất được giảm giá / miễn phí.</summary>
    ComboSacRua = 4,
}

/// <summary>Chu kỳ tính số lượt cho khuyến mãi Tích lượt tặng miễn phí.</summary>
public enum CarWashPromoCycle
{
    /// <summary>Tính từ ngày mùng 1 đến hết tháng dương lịch hiện tại.</summary>
    ThangDuongLich = 0,
    /// <summary>Tính trượt trong 30 ngày gần nhất.</summary>
    BaMuoiNgayGanNhat = 1,
}

/// <summary>Cách giảm giá khi khuyến mãi được áp dụng.</summary>
public enum CarWashDiscountType
{
    /// <summary>Miễn phí 100% (0đ và 0 điểm, máy tự chạy ngay).</summary>
    MienPhi = 0,
    /// <summary>Giảm theo phần trăm (%) trên giá tiền và số điểm.</summary>
    PhanTram = 1,
    /// <summary>Giảm cố định số tiền (VNĐ).</summary>
    SoTienCoDinh = 2,
}

/// <summary>Chương trình khuyến mãi rửa xe tự động của chủ đầu tư.</summary>
public class CarWashPromotion : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>Null = áp dụng tất cả trạm của chủ đầu tư.</summary>
    public int? StationId { get; set; }

    /// <summary>Null = áp dụng tất cả gói rửa xe.</summary>
    public int? PackageId { get; set; }

    public string Ten { get; set; } = string.Empty;
    public string? MoTa { get; set; }

    public CarWashPromoType Loai { get; set; } = CarWashPromoType.TichLuotMienPhi;
    public CarWashDiscountType KieuGiam { get; set; } = CarWashDiscountType.MienPhi;

    /// <summary>Giá trị giảm: % (1–100) nếu PhanTram; VNĐ nếu SoTienCoDinh; 0 nếu MienPhi.</summary>
    public decimal GiaTriGiam { get; set; }

    /// <summary>Mức giảm tối đa (VNĐ) khi giảm % hoặc giới hạn giá gói được miễn phí (null = không giới hạn).</summary>
    public decimal? GiamToiDaVnd { get; set; }

    // ---- Tích lượt miễn phí ----
    /// <summary>Số lượt hoàn thành cần đạt để nhận 1 lượt ưu đãi (VD: 5 lần).</summary>
    public int SoLuotYeuCau { get; set; } = 5;

    public CarWashPromoCycle ChuKyTichLuot { get; set; } = CarWashPromoCycle.ThangDuongLich;

    // ---- Khung giờ vàng ----
    public TimeOnly? TuGio { get; set; }
    public TimeOnly? DenGio { get; set; }

    // ---- Combo Sạc + Rửa xe ----
    /// <summary>Số kWh sạc tối thiểu để hưởng ưu đãi (VD: 20 kWh).</summary>
    public decimal? SacToiThieuKwh { get; set; }

    /// <summary>Phiên sạc trong vòng bao nhiêu giờ gần nhất (mặc định 24 giờ).</summary>
    public int SacTrongSoGio { get; set; } = 24;

    // ---- Thời hạn & trạng thái ----
    public DateTime? TuNgay { get; set; }
    public DateTime? DenNgay { get; set; }
    public int UuTien { get; set; }
    public bool DangBat { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public Station? Station { get; set; }
    public CarWashPackage? Package { get; set; }
}
