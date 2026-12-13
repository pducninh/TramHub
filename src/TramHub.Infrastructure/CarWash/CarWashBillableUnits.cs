using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.CarWash;

/// <summary>Rửa xe tính phí theo số khoang đang hoạt động.</summary>
internal sealed class CarWashBillableUnits : IBillableUnits
{
    public SourceModule Module => SourceModule.CarWash;

    public Task<int> CountAsync(AppDbContext db, int tenantId, CancellationToken ct = default) =>
        db.CarWashBays.IgnoreQueryFilters().CountAsync(b => b.TenantId == tenantId && b.DangHoatDong, ct);
}
