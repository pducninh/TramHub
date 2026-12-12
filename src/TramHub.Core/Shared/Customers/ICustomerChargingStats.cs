namespace TramHub.Core.Shared;

/// <summary>
/// Hợp đồng đọc dữ liệu sạc gần đây của khách hàng (đặt ở Shared để CarWash không tham chiếu trực tiếp Loyalty).
/// Dùng cho khuyến mãi Combo Sạc + Rửa xe.
/// </summary>
public interface ICustomerChargingStats
{
    /// <summary>Tổng số kWh sạc hợp lệ (đã xác nhận hoặc đang chờ đối soát) của khách tại chủ đầu tư từ mốc <paramref name="since"/>.</summary>
    Task<decimal> GetRecentChargedKwhAsync(int customerId, int tenantId, DateTime since, CancellationToken ct = default);
}
