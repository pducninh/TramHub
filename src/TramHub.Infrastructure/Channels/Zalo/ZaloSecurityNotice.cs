using Microsoft.EntityFrameworkCore;
using TramHub.Core.Channels.Zalo;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Channels.Zalo;

/// <summary>
/// Thông báo bảo mật cho khách qua Zalo. Tài khoản khách dùng chung nhiều chủ đầu tư → gửi qua MỌI Zalo OA khách đã
/// liên kết (mỗi OA một tin, OA chung dùng cho nhiều chủ đầu tư chỉ gửi một lần). Chỉ xếp hàng qua <see cref="ZaloNotify"/>.
/// </summary>
public static class ZaloSecurityNotice
{
    /// <summary>Xếp hàng tin "mật khẩu vừa được đặt". Trả số tin đã xếp. Không SaveChanges. <paramref name="db"/> là CSDL hệ thống.</summary>
    public static async Task<int> PasswordChangedAsync(AppDbContext db, int customerId, string text, CancellationToken ct = default)
    {
        var tenants = await db.PointLedgers.Where(l => l.CustomerId == customerId)
            .Select(l => l.TenantId).Distinct().Take(50).ToListAsync(ct);
        var oaTenants = await db.ZaloFollowers.Where(f => f.CustomerId == customerId && f.DangQuanTam && f.ZaloOa!.TenantId != null)
            .Select(f => f.ZaloOa!.TenantId!.Value).Distinct().Take(50).ToListAsync(ct);

        var sentOa = new HashSet<int>();
        var n = 0;
        foreach (var tid in tenants.Union(oaTenants))
        {
            var oa = await ZaloOaResolver.ForTenantAsync(db, tid, ct);
            if (oa == null || sentOa.Contains(oa.Id)) continue;
            if (!await db.ZaloFollowers.AnyAsync(f => f.ZaloOaId == oa.Id && f.CustomerId == customerId && f.DangQuanTam, ct)) continue;
            sentOa.Add(oa.Id);
            ZaloNotify.Customer(db, tid, customerId, ZaloKinds.BaoMat, text);
            n++;
        }
        return n;
    }
}
