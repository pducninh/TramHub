using TramHub.Core.Shared;

namespace TramHub.Core.Loyalty;

/// <summary>
/// Khung giờ quy đổi điểm theo kWh của chủ đầu tư (VD: giờ điện mặt trời 09:00–16:00 → 1,5 điểm/kWh,
/// giờ thấp điểm đêm 22:00–06:00 → 1,5 điểm/kWh). StationId = null áp dụng cho mọi trạm của chủ đầu tư.
/// </summary>
public class PointRateRule : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>Null = áp dụng chung mọi trạm của chủ đầu tư; có giá trị = riêng cho trạm đó (ưu tiên hơn).</summary>
    public int? StationId { get; set; }

    public string Ten { get; set; } = string.Empty;

    /// <summary>Giờ bắt đầu (VD 09:00). Nếu TuGio &gt; DenGio thì hiểu là khung xuyên nửa đêm (VD 22:00 → 06:00).</summary>
    public TimeSpan TuGio { get; set; }

    /// <summary>Giờ kết thúc (VD 16:00).</summary>
    public TimeSpan DenGio { get; set; }

    /// <summary>Số điểm nhận được cho mỗi 1 kWh sạc trong khung giờ này (VD 1.5, 2.0, 0.5).</summary>
    public decimal DiemMoiKwh { get; set; } = 1m;

    /// <summary>Số nhỏ ưu tiên hơn khi có khung giờ chồng nhau.</summary>
    public int UuTien { get; set; } = 1;

    public bool DangBat { get; set; } = true;

    public Station? Station { get; set; }
}
