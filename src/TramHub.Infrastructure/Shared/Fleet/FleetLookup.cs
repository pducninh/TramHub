using TramHub.Core.Shared;
using TramHub.Core.Shared.Fleet;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Shared.Fleet;

/// <summary>Tra cứu khách doanh nghiệp: hệ số điểm của tài xế, chỉ mục biển số / SĐT → doanh nghiệp.</summary>
public static class FleetLookup
{
    /// <summary>Tài xế được tích điểm bằng ảnh màn hình trụ (doanh nghiệp đang hoạt động và bật cách này).</summary>
    public static IQueryable<FleetDriver> ScreenPhotoDrivers(AppDbContext db) =>
        db.FleetDrivers.AsNoTracking().Where(d => d.FleetCompany!.DangHoatDong && d.FleetCompany.ChoGuiAnhTru);

    /// <summary>
    /// Hệ số điểm của tài xế có SĐT trong danh sách doanh nghiệp ĐANG HOẠT ĐỘNG của chủ đầu tư; không có → 1.
    /// Chỉ theo SĐT do chủ trạm nhập (không theo biển số khách tự khai).
    /// </summary>
    public static async Task<decimal> MultiplierAsync(AppDbContext db, int tenantId, string? phone, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(phone)) return 1m;
        var heSo = await db.FleetDrivers.AsNoTracking()
            .Where(d => d.TenantId == tenantId && d.SoDienThoai == phone && d.FleetCompany!.DangHoatDong)
            .Select(d => (decimal?)d.FleetCompany!.HeSoDiem)
            .FirstOrDefaultAsync(ct);
        return heSo is > 1m ? FleetRules.ClampHeSo(heSo.Value) : 1m;
    }

    /// <summary>Hệ số điểm theo khách (CustomerId) — dùng khi đối soát / duyệt hàng loạt.</summary>
    public static async Task<Dictionary<int, decimal>> MultipliersAsync(AppDbContext db, int tenantId, IReadOnlyCollection<int> customerIds, CancellationToken ct = default)
    {
        var result = new Dictionary<int, decimal>();
        if (customerIds.Count == 0) return result;
        var phones = await db.Customers.AsNoTracking()
            .Where(c => customerIds.Contains(c.Id))
            .Select(c => new { c.Id, c.SoDienThoai })
            .ToListAsync(ct);
        var phoneList = phones.Select(p => p.SoDienThoai).ToList();
        var drivers = await db.FleetDrivers.AsNoTracking()
            .Where(d => d.TenantId == tenantId && phoneList.Contains(d.SoDienThoai) && d.FleetCompany!.DangHoatDong)
            .Select(d => new { d.SoDienThoai, d.FleetCompany!.HeSoDiem })
            .ToListAsync(ct);
        var byPhone = drivers.GroupBy(d => d.SoDienThoai).ToDictionary(g => g.Key, g => g.Max(x => x.HeSoDiem));
        foreach (var p in phones)
            if (byPhone.TryGetValue(p.SoDienThoai, out var h) && h > 1m)
                result[p.Id] = FleetRules.ClampHeSo(h);
        return result;
    }

    /// <summary>Doanh nghiệp + chỉ mục của chủ đầu tư hiện tại (AppDbContext đã lọc theo chủ đầu tư).</summary>
    public static async Task<(List<FleetCompany> Companies, FleetIndex Index)> LoadAsync(AppDbContext db, CancellationToken ct = default)
    {
        var companies = await db.FleetCompanies.AsNoTracking()
            .Include(c => c.Vehicles)
            .Include(c => c.Drivers)
            .AsSplitQuery()
            .OrderBy(c => c.Ten)
            .ToListAsync(ct);
        var active = companies.Where(c => c.DangHoatDong).ToList();
        var index = new FleetIndex(
            active.SelectMany(c => c.Vehicles.Select(v => (v.BienSo, c.Id))),
            active.SelectMany(c => c.Drivers.Select(d => (d.SoDienThoai, c.Id))));
        return (companies, index);
    }
}
