using TramHub.Core.Shared;

namespace TramHub.Core.Loyalty;

/// <summary>Sản lượng điện mặt trời thực tế ghi nhận theo ngày và trạm.</summary>
public sealed class ChargingSolarProduction : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public DateTime Ngay { get; set; }
    public decimal KwhPhat { get; set; }
    public DateTime CapNhatLuc { get; set; } = DateTime.Now;

    public Station? Station { get; set; }
}
