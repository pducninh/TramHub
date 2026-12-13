using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Shared.Billing;

/// <summary>Một dòng "đã dùng / giới hạn" hiện ở trang Gói dịch vụ.</summary>
public sealed record PlanUsageLine(string Ten, int DaDung, int? GioiHan, string DonVi)
{
    public bool Day => GioiHan is int g && DaDung >= g;
    public int PhanTram => GioiHan is int g && g > 0 ? (int)Math.Min(100, Math.Round(DaDung * 100m / g)) : 0;
}

/// <summary>
/// Giới hạn theo gói (null = không giới hạn). Trạm: tổng số trạm đang hoạt động. Nhân viên: giới hạn mỗi trạm × số trạm tính phí.
/// Lượt AI đọc phiếu do module Tích điểm tự đếm (Shared không đọc bảng của module).
/// </summary>
public static class PlanLimits
{
    public static async Task<Plan?> PlanAsync(AppDbContext db, int tenantId, CancellationToken ct = default) =>
        await db.Tenants.IgnoreQueryFilters().Where(t => t.Id == tenantId).Select(t => t.Plan).FirstOrDefaultAsync(ct);

    public static Task<int> ActiveStationsAsync(AppDbContext db, int tenantId, CancellationToken ct = default) =>
        db.Stations.IgnoreQueryFilters().CountAsync(s => s.TenantId == tenantId && s.DangHoatDong, ct);

    public static async Task<int> StaffAsync(AppDbContext db, int tenantId, CancellationToken ct = default)
    {
        var roleId = await db.Roles.Where(r => r.Name == Roles.NhanVien).Select(r => r.Id).FirstOrDefaultAsync(ct);
        if (roleId == null) return 0;
        return await db.Users.CountAsync(u => u.TenantId == tenantId && u.DangHoatDong && db.UserRoles.Any(r => r.UserId == u.Id && r.RoleId == roleId), ct);
    }

    public static int? StaffLimit(Plan? plan, int billableStations) =>
        plan?.GioiHanNhanVienTram is int n ? n * Math.Max(1, billableStations) : null;

    /// <summary>Lỗi khi thêm / bật thêm một trạm (null = được).</summary>
    public static async Task<string?> CanAddStationAsync(AppDbContext db, int tenantId, CancellationToken ct = default)
    {
        var plan = await PlanAsync(db, tenantId, ct);
        if (plan?.GioiHanTram is not int max) return null;
        var n = await ActiveStationsAsync(db, tenantId, ct);
        return n < max ? null
            : $"Gói {plan.Ten} dùng tối đa {max} trạm đang hoạt động. Chọn gói trả phí ở trang Gói dịch vụ để thêm trạm.";
    }

    /// <summary>Lỗi khi thêm một nhân viên (null = được).</summary>
    public static async Task<string?> CanAddStaffAsync(AppDbContext db, int tenantId, CancellationToken ct = default)
    {
        var plan = await PlanAsync(db, tenantId, ct);
        var max = StaffLimit(plan, await ActiveStationsAsync(db, tenantId, ct));
        if (max == null) return null;
        var n = await StaffAsync(db, tenantId, ct);
        return n < max ? null
            : $"Gói {plan!.Ten} cho tối đa {plan.GioiHanNhanVienTram} nhân viên mỗi trạm ({max} nhân viên). Khóa bớt tài khoản cũ hoặc nâng gói.";
    }

    public static async Task<List<PlanUsageLine>> UsageAsync(AppDbContext db, int tenantId, CancellationToken ct = default)
    {
        var plan = await PlanAsync(db, tenantId, ct);
        var stations = await ActiveStationsAsync(db, tenantId, ct);
        return new List<PlanUsageLine>
        {
            new("Trạm đang hoạt động", stations, plan?.GioiHanTram, "trạm"),
            new("Tài khoản nhân viên", await StaffAsync(db, tenantId, ct), StaffLimit(plan, stations), "tài khoản"),
        };
    }
}
