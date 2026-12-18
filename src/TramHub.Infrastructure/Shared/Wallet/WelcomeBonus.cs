using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Shared.Wallet;

/// <summary>
/// Thưởng chào mừng khách mới (kích hoạt ví / liên kết Zalo OA) — xem <see cref="WelcomeBonusRules"/>.
/// Cộng CHỈ qua sổ cái, ReferenceId <c>KH-{khách}</c> / <c>ZL-{khách}</c> (chỉ mục duy nhất chặn thưởng hai lần).
/// Gọi ngay lúc khách kích hoạt / liên kết; khách chưa có điểm thật thì việc hằng ngày xét lại khi khách sạc lần đầu.
/// Shared không đọc bảng Zalo: kênh Zalo tự xác định khách đã liên kết rồi gọi với <see cref="WelcomeBonusKind.LienKetZalo"/>.
/// </summary>
public static class WelcomeBonus
{
    public sealed record Granted(int TenantId, string TenChuDauTu, int SoDiem);

    /// <summary>
    /// Cộng thưởng nếu đủ điều kiện (người gọi đã chắc khách đã kích hoạt / đã liên kết Zalo). Tự SaveChanges riêng
    /// (gọi SAU khi đã lưu nghiệp vụ). Trả về null nếu không thưởng (chưa đủ điều kiện, tắt, đã thưởng).
    /// </summary>
    public static async Task<Granted?> GrantAsync(AppDbContext db, int customerId, WelcomeBonusKind kind, DateTime now, CancellationToken ct = default)
    {
        var reference = WelcomeBonusRules.Ref(kind, customerId);
        if (await db.PointLedgers.AnyAsync(l => l.SourceModule == SourceModule.Loyalty && l.ReferenceId == reference, ct)) return null;

        var c = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == customerId, ct);
        if (c == null || !c.DangHoatDong || c.NgayTao < now.AddDays(-WelcomeBonusRules.XetTrongNgay)) return null;
        if (kind == WelcomeBonusKind.KichHoat && !c.DaKichHoat) return null;

        // Chủ đầu tư nơi khách được cộng điểm thật đầu tiên (đã sạc / mua hàng) quyết định.
        var first = await db.PointLedgers.AsNoTracking()
            .Where(l => l.CustomerId == customerId && l.Loai == LedgerType.Cong && l.SoDiem > 0
                        && (l.SourceModule == SourceModule.Loyalty || l.SourceModule == SourceModule.Pos)
                        && !l.ReferenceId.StartsWith("GT-") && !l.ReferenceId.StartsWith("KH-") && !l.ReferenceId.StartsWith("ZL-"))
            .OrderBy(l => l.ThoiGian).ThenBy(l => l.Id).Select(l => (int?)l.TenantId).FirstOrDefaultAsync(ct);
        if (first is not int tenantId) return null;

        var t = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == tenantId, ct);
        var diem = t == null ? 0 : WelcomeBonusRules.Points(t, kind) ?? 0;
        if (t == null || diem <= 0 || !t.DangHoatDong || !TenantModules.IsEnabled(t, SourceModule.Loyalty)
            || !SubscriptionRules.Evaluate(t, now).ChoDichVu) return null;

        var entry = WalletLedger.Add(db, t.Id, customerId, LedgerType.Cong, diem, SourceModule.Loyalty, reference,
            WelcomeBonusRules.Note(kind), null, now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.Entry(entry).State = EntityState.Detached; // lượt khác vừa thưởng
            return null;
        }
        return new Granted(t.Id, t.Ten, diem);
    }

    /// <summary>Việc hằng ngày: khách đã kích hoạt nhưng lúc đó chưa có điểm thật. Trả về số khách được thưởng.</summary>
    public static async Task<int> RunActivatedAsync(AppDbContext db, DateTime now, CancellationToken ct = default) =>
        await RunAsync(db, await db.Customers.AsNoTracking()
            .Where(c => c.DangHoatDong && c.KichHoatLuc != null && c.MatKhauHash != null
                        && c.NgayTao >= now.AddDays(-WelcomeBonusRules.XetTrongNgay))
            .Select(c => c.Id).ToListAsync(ct), WelcomeBonusKind.KichHoat, now, ct);

    /// <summary>Xét thưởng cho danh sách khách (bỏ qua khách đã thưởng). Trả về số khách được thưởng.</summary>
    public static async Task<int> RunAsync(AppDbContext db, IReadOnlyCollection<int> customerIds, WelcomeBonusKind kind, DateTime now, CancellationToken ct = default)
    {
        if (customerIds.Count == 0) return 0;
        var prefix = kind == WelcomeBonusKind.KichHoat ? "KH-" : "ZL-";
        var done = (await db.PointLedgers.AsNoTracking()
                .Where(l => l.SourceModule == SourceModule.Loyalty && l.ReferenceId.StartsWith(prefix) && customerIds.Contains(l.CustomerId))
                .Select(l => l.CustomerId).ToListAsync(ct)).ToHashSet();
        var n = 0;
        foreach (var id in customerIds.Where(x => !done.Contains(x)).Take(500))
            if (await GrantAsync(db, id, kind, now, ct) != null) n++;
        return n;
    }
}
