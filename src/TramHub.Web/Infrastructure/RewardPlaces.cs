using Microsoft.EntityFrameworkCore;
using TramHub.Infrastructure.Data;

namespace TramHub.Web.Infrastructure;

/// <summary>
/// Nơi khách nhận quà đổi điểm: quà gắn quán (<c>Reward.QuanId</c>, module Bán hàng) → "Tên quán · Tên trạm".
/// Ghép ở tầng Web vì module Tích điểm không tham chiếu module Bán hàng.
/// </summary>
public static class RewardPlaces
{
    public const string ViewDataKey = "NoiNhanQua";

    /// <summary>Id quán → "Tên quán · Tên trạm" (chỉ quán có trong danh sách).</summary>
    public static async Task<Dictionary<int, string>> LoadAsync(AppDbContext db, IEnumerable<int?> quanIds, CancellationToken ct = default)
    {
        var ids = quanIds.Where(i => i != null).Select(i => i!.Value).Distinct().ToList();
        if (ids.Count == 0) return new();
        return await db.PosShops.AsNoTracking().Where(s => ids.Contains(s.Id))
            .Select(s => new { s.Id, Ten = s.Ten + " · " + s.Station!.TenTram })
            .ToDictionaryAsync(s => s.Id, s => s.Ten, ct);
    }
}
