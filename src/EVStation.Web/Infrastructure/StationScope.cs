using EVStation.Core.Entities;
using EVStation.Core.Tenancy;
using EVStation.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Web.Infrastructure;

/// <summary>Trạm người đăng nhập được xem: chủ đầu tư — mọi trạm; nhân viên — trạm được gán.</summary>
public sealed class StationScope
{
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _http;
    private readonly ITenantContext _tenant;

    public StationScope(AppDbContext db, IHttpContextAccessor http, ITenantContext tenant)
    {
        _db = db;
        _http = http;
        _tenant = tenant;
    }

    /// <summary>null = không giới hạn (mọi trạm của chủ đầu tư).</summary>
    public async Task<HashSet<int>?> AllowedStationIdsAsync()
    {
        var user = _http.HttpContext?.User;
        if (user == null || user.IsInRole(Roles.ChuDauTu) || user.IsInRole(Roles.SuperAdmin)) return null;
        var uid = _tenant.UserId;
        return (await _db.StaffStations.Where(s => s.UserId == uid).Select(s => s.StationId).ToListAsync()).ToHashSet();
    }

    public async Task<List<Station>> StationsAsync()
    {
        var allowed = await AllowedStationIdsAsync();
        var q = _db.Stations.AsNoTracking();
        if (allowed != null) q = q.Where(s => allowed.Contains(s.Id));
        return await q.OrderBy(s => s.TenTram).ToListAsync();
    }
}

public sealed class AuditWriter
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;

    public AuditWriter(AppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    /// <summary>Thêm nhật ký vào DbContext — được lưu cùng lần SaveChanges kế tiếp.</summary>
    public void Add(string hanhDong, string? chiTiet = null, int? tenantId = null) =>
        _db.AuditLogs.Add(new AuditLog
        {
            TenantId = tenantId ?? _tenant.TenantId,
            UserId = _tenant.UserId,
            UserName = _tenant.UserName,
            HanhDong = hanhDong,
            ChiTiet = chiTiet,
        });
}
