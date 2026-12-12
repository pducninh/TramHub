using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Loyalty;

/// <summary>
/// Cài đặt <see cref="ICustomerChargingStats"/> cho module Loyalty:
/// tính tổng kWh sạc hợp lệ gần đây của khách (từ phiếu đã xác nhận hoặc đang chờ đối soát).
/// </summary>
public sealed class LoyaltyChargingStats : ICustomerChargingStats
{
    private readonly SystemDbFactory _dbf;

    public LoyaltyChargingStats(SystemDbFactory dbf) => _dbf = dbf;

    public async Task<decimal> GetRecentChargedKwhAsync(int customerId, int tenantId, DateTime since, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var claims = await db.PointClaims.AsNoTracking()
            .Where(c => c.TenantId == tenantId
                        && c.CustomerId == customerId
                        && c.NgayGui >= since
                        && (c.TrangThai == ClaimStatus.DaXacNhan || c.TrangThai == ClaimStatus.ChoDoiSoat))
            .Select(c => new { KwhSession = c.Session != null ? (decimal?)c.Session.Kwh : null, c.AnhKwh })
            .ToListAsync(ct);

        return claims.Sum(c => c.KwhSession ?? c.AnhKwh ?? 0m);
    }
}
