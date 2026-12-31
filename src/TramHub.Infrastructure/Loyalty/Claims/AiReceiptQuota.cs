using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Loyalty;

/// <summary>
/// Hạn mức lượt AI đọc ảnh phiếu mỗi tháng = <c>Plan.GioiHanPhieuAiTramThang</c> × số trạm tính phí (null = không giới hạn).
/// Đếm phiếu đã lưu có kết quả AI trong tháng dương lịch hiện tại. Hết lượt thì KHÔNG chặn khách: bỏ qua AI,
/// khách nhập tay / nhân viên duyệt như khi AI lỗi.
/// </summary>
public static class AiReceiptQuota
{
    public static DateTime MonthStart(DateTime now) => new(now.Year, now.Month, 1);

    public static async Task<int> UsedAsync(AppDbContext db, int tenantId, DateTime now, CancellationToken ct = default)
    {
        var from = MonthStart(now);
        return await db.PointClaims.IgnoreQueryFilters()
            .CountAsync(c => c.TenantId == tenantId && c.AiNhaCungCap != null && c.NgayGui >= from, ct)
            + await db.DriverCharges.IgnoreQueryFilters().CountAsync(c => c.TenantId == tenantId && c.AiNhaCungCap != null && c.GuiLuc >= from, ct);
    }

    public static async Task<int?> LimitAsync(AppDbContext db, int tenantId, CancellationToken ct = default)
    {
        var plan = await PlanLimits.PlanAsync(db, tenantId, ct);
        if (plan?.GioiHanPhieuAiTramThang is not int perStation) return null;
        return perStation * Math.Max(1, await PlanLimits.ActiveStationsAsync(db, tenantId, ct));
    }

    /// <summary>Còn được dùng AI đọc phiếu cho chủ đầu tư này trong tháng không.</summary>
    public static async Task<bool> AllowedAsync(AppDbContext db, int tenantId, DateTime now, CancellationToken ct = default)
    {
        var limit = await LimitAsync(db, tenantId, ct);
        return limit == null || await UsedAsync(db, tenantId, now, ct) < limit;
    }

    public static async Task<PlanUsageLine> UsageAsync(AppDbContext db, int tenantId, DateTime now, CancellationToken ct = default) =>
        new($"Lượt AI đọc phiếu tháng {now:MM/yyyy}", await UsedAsync(db, tenantId, now, ct), await LimitAsync(db, tenantId, ct), "lượt");
}
