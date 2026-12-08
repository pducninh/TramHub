using EVStation.Core.Loyalty;
using EVStation.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Infrastructure.Loyalty;

/// <summary>Quà đang đổi được của một chủ đầu tư — dùng chung cho ví khách, trang trạm công khai, Zalo.</summary>
public static class LoyaltyCatalog
{
    /// <summary>Quà đang mở, còn số lượng; đã sắp theo thứ tự hiển thị rồi số điểm.</summary>
    public static IQueryable<Reward> OpenRewards(AppDbContext db, int tenantId) =>
        db.Rewards.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.DangMo && (r.SoLuongCon == null || r.SoLuongCon > 0))
            .OrderBy(r => r.ThuTu).ThenBy(r => r.SoDiem);
}
