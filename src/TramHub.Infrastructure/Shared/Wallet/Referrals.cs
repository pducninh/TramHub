using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Shared.Wallet;

/// <summary>
/// Khách giới thiệu khách. Khách mới (có <see cref="Customer.GioiThieuBoiId"/>) được cộng điểm lần đầu ở một chủ đầu tư
/// (tức đã có phiên sạc thật / mua hàng thật) → cả hai bên nhận <see cref="Tenant.ThuongGioiThieuDiem"/> điểm của chủ đầu tư đó.
/// Xét MỘT lần cho mỗi khách mới (chủ đầu tư nơi khách được cộng điểm đầu tiên quyết định). Chạy hằng ngày.
/// </summary>
public static class Referrals
{
    /// <summary>Lấy (hoặc tạo) mã giới thiệu của khách. Tự SaveChanges khi tạo mới.</summary>
    public static async Task<string> EnsureCodeAsync(AppDbContext db, int customerId, CancellationToken ct = default)
    {
        var c = await db.Customers.FirstAsync(x => x.Id == customerId, ct);
        if (c.MaGioiThieu != null) return c.MaGioiThieu;
        for (var i = 0; i < 10; i++)
        {
            var code = ReferralRules.NewCode();
            if (await db.Customers.AnyAsync(x => x.MaGioiThieu == code, ct)) continue;
            c.MaGioiThieu = code;
            await db.SaveChangesAsync(ct);
            return code;
        }
        throw new InvalidOperationException("Không tạo được mã giới thiệu.");
    }

    /// <summary>Id khách sở hữu mã (null nếu mã sai / khách bị khóa).</summary>
    public static async Task<int?> FindReferrerAsync(AppDbContext db, string? code, CancellationToken ct = default)
    {
        var norm = ReferralRules.Normalize(code);
        if (norm == null) return null;
        return await db.Customers.Where(c => c.MaGioiThieu == norm && c.DangHoatDong).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
    }

    /// <summary>Xét thưởng cho các khách mới đã có điểm. Trả về số cặp được thưởng.</summary>
    public static async Task<int> RunAsync(AppDbContext db, DateTime now, CancellationToken ct = default)
    {
        var from = now.AddDays(-ReferralRules.XetTrongNgay);
        var candidates = await db.Customers
            .Where(c => c.GioiThieuBoiId != null && c.ThuongGioiThieuLuc == null && c.NgayTao >= from)
            .OrderBy(c => c.Id).Take(500).ToListAsync(ct);
        var thuong = 0;
        var monthStart = new DateTime(now.Year, now.Month, 1);
        foreach (var c in candidates)
        {
            var first = await db.PointLedgers.AsNoTracking()
                .Where(l => l.CustomerId == c.Id && l.Loai == LedgerType.Cong && l.SoDiem > 0
                            && (l.SourceModule == SourceModule.Loyalty || l.SourceModule == SourceModule.Pos)
                            && !l.ReferenceId.StartsWith("GT-") && !l.ReferenceId.StartsWith("KH-") && !l.ReferenceId.StartsWith("ZL-"))
                .OrderBy(l => l.ThoiGian).FirstOrDefaultAsync(ct);
            if (first == null)
            {
                if (c.NgayTao < from.AddDays(1)) c.ThuongGioiThieuLuc = now; // sắp quá hạn xét, chưa sạc → thôi
                continue;
            }
            c.ThuongGioiThieuLuc = now;

            var t = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == first.TenantId, ct);
            var diem = t?.ThuongGioiThieuDiem ?? 0;
            if (t == null || diem <= 0 || !t.DangHoatDong || !SubscriptionRules.Evaluate(t, now).ChoDichVu) continue;

            var referrer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c.GioiThieuBoiId, ct);
            if (referrer == null || !referrer.DangHoatDong || referrer.Id == c.Id) continue;

            var daThuongThang = await db.PointLedgers.CountAsync(l => l.CustomerId == referrer.Id && l.ReferenceId.StartsWith("GT-")
                && l.ReferenceId.EndsWith("-NGT") && l.ThoiGian >= monthStart, ct);
            var refMoi = ReferralRules.RefMoi(c.Id);
            if (await db.PointLedgers.AnyAsync(l => l.ReferenceId == refMoi && l.SourceModule == SourceModule.Loyalty, ct)) continue;

            WalletLedger.Add(db, t.Id, c.Id, LedgerType.Cong, diem, SourceModule.Loyalty, refMoi,
                "Thưởng được bạn bè giới thiệu", null, now);
            if (daThuongThang < ReferralRules.MaxRewardsPerMonth)
                WalletLedger.Add(db, t.Id, referrer.Id, LedgerType.Cong, diem, SourceModule.Loyalty, ReferralRules.RefNguoiGioiThieu(c.Id),
                    "Thưởng giới thiệu bạn bè", null, now);
            thuong++;
        }
        await db.SaveChangesAsync(ct);
        return thuong;
    }
}
