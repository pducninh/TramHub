using TramHub.Core.Shared;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Data;

/// <summary>
/// DbContext cấp hệ thống (thấy mọi chủ đầu tư) — CHỈ dùng cho luồng khách hàng không thuộc
/// chủ đầu tư nào (gửi phiếu, ví điểm, đổi quà). Mọi truy vấn phải tự lọc theo khách/trạm.
/// </summary>
public sealed class SystemDbFactory
{
    private readonly DbContextOptions<AppDbContext> _options;

    public SystemDbFactory(DbContextOptions<AppDbContext> options) => _options = options;

    public AppDbContext Create() => new(_options, new FixedTenantContext(null, isSuperAdmin: true, userName: "Hệ thống"));

    /// <summary>DbContext gắn đúng phạm vi một chủ đầu tư (dùng cho tác vụ nền như nhập Excel qua Zalo).</summary>
    public AppDbContext CreateForTenant(ITenantContext tenant) => new(_options, tenant);
}
