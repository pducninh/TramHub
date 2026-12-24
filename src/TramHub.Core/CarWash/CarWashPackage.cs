using TramHub.Core.Shared;

namespace TramHub.Core.CarWash;

/// <summary>
/// Gói rửa xe tự động do chủ đầu tư cấu hình (áp dụng toàn chuỗi hoặc riêng một trạm).
/// Linh động: có thể đặt chỉ thu tiền (<see cref="GiaTien"/>), chỉ đổi điểm (<see cref="SoDiem"/>), hoặc cả hai.
/// </summary>
public class CarWashPackage : ITenantOwned, ICarWashMachineTimes
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>Null = áp dụng cho mọi trạm của chủ đầu tư; có giá trị = chỉ áp dụng riêng trạm đó.</summary>
    public int? StationId { get; set; }

    public string TenGoi { get; set; } = string.Empty;
    public string? MoTa { get; set; }

    /// <summary>Các máy khách được dùng khi mua gói này (không gồm đèn — đèn theo khoang).</summary>
    public CarWashMachines ThietBi { get; set; } = CarWashMachines.MayRua;

    /// <summary>Thời lượng cả lượt (giây). Tính theo từng máy thì = tổng các máy (+ thời gian chuyển máy), tự tính khi lưu.</summary>
    public int ThoiLuongGiay { get; set; } = 180;

    /// <summary>Cách 2: thời gian riêng từng máy (xem <see cref="CarWashTimeRules"/>).</summary>
    public bool TheoTungMay { get; set; }
    public int? GiayXitNuoc { get; set; }
    public int? GiayBotTuyet { get; set; }
    public int? GiayHutBui { get; set; }

    /// <summary>Số điểm để rửa trọn gói bằng điểm (null hoặc 0 = không đổi trọn gói bằng điểm).</summary>
    public int? SoDiem { get; set; }

    /// <summary>Giá tiền rửa mỗi lượt tính theo VNĐ (null hoặc 0 = không bán bằng tiền).</summary>
    public decimal? GiaTien { get; set; }

    /// <summary>Lượng điện dự kiến tiêu thụ mỗi lượt rửa (kWh, VD: 0,35 kWh).</summary>
    public decimal DienDuKienKwh { get; set; }

    /// <summary>Chi phí nước, bọt tuyết / hóa chất và vật tư dự kiến mỗi lượt (VNĐ, tùy chọn = 0).</summary>
    public decimal ChiPhiVatTuVnd { get; set; }

    public int ThuTu { get; set; }
    public bool DangMo { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public bool HoTroDiem => SoDiem is > 0;
    public bool HoTroTien => GiaTien is > 0;

    public Station? Station { get; set; }
}
