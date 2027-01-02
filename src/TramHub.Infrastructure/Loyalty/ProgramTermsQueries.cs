using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Discovery;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Loyalty;

public sealed class ProgramTermsData
{
    public required Tenant ChuDauTu { get; init; }
    /// <summary>Trạm đang nhận tích điểm và chủ trạm cho hiện công khai (có thể rỗng khi mọi trạm đều để ẩn).</summary>
    public required IReadOnlyList<PublicStation> Tram { get; init; }
    public required IReadOnlyList<TermsRate> MucDiem { get; init; }
    public required IReadOnlyList<Reward> Qua { get; init; }
    /// <summary>Gói dịch vụ quá hạn → trạm vẫn nhận phiếu nhưng chưa đổi quà được.</summary>
    public bool TamNgungDoiQua { get; init; }
}

/// <summary>Số liệu cho trang thể lệ công khai của một chủ đầu tư.</summary>
public static class ProgramTermsQueries
{
    /// <summary>Mã đường dẫn của các chủ đầu tư có trang thể lệ (còn trạm nhận tích điểm) — nơi đặt link phải hỏi qua đây để không dẫn tới trang 404.</summary>
    public static async Task<List<string>> SlugsAsync(AppDbContext db, int? tenantId = null, CancellationToken ct = default) =>
        await ClaimService.ActiveStations(db).Where(s => (tenantId == null || s.TenantId == tenantId) && s.Tenant!.Slug != null && s.Tenant.Slug != "")
            .Select(s => s.Tenant!.Slug!).Distinct().ToListAsync(ct);

    /// <summary>null khi không có chủ đầu tư này hoặc không còn trạm nào nhận tích điểm.</summary>
    /// <param name="danhBa">Danh bạ trạm công khai (<see cref="Shared.Discovery.IStationDirectory"/>).</param>
    public static async Task<ProgramTermsData?> LoadAsync(AppDbContext db, string? slug, IReadOnlyList<PublicStation> danhBa, DateTime now, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(slug)) return null;
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Slug == slug, ct);
        if (tenant == null) return null;

        if (!await ClaimService.ActiveStations(db).AnyAsync(s => s.TenantId == tenant.Id, ct)) return null;
        var congKhai = danhBa.Where(s => s.TenantId == tenant.Id && s.DichVu.Contains(StationService.TichDiem))
            .OrderBy(s => s.TenTram).ThenBy(s => s.Id).ToList();

        var rules = await db.PointRateRules.AsNoTracking().ConHien(now).Where(r => r.TenantId == tenant.Id).ToListAsync(ct);
        var doiQua = SubscriptionRules.Evaluate(tenant, now).ChoDichVu;
        return new ProgramTermsData
        {
            ChuDauTu = tenant,
            Tram = congKhai,
            MucDiem = ProgramTerms.Rates(rules, congKhai.ToDictionary(s => s.Id, s => s.TenTram), now),
            Qua = doiQua ? await LoyaltyCatalog.OpenRewards(db, tenant.Id).ToListAsync(ct) : [],
            TamNgungDoiQua = !doiQua,
        };
    }
}
