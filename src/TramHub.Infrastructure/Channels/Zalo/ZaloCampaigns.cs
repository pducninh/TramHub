using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Infrastructure.Channels.Zalo;

public sealed record CampaignAudienceCount(int TrongHan, int QuaHan, bool CoOa);

/// <summary>
/// Chiến dịch chăm sóc khách qua Zalo OA của chủ đầu tư. Chỉ nhắm khách CÓ VÍ ở chủ đầu tư (OA chung có khách của nhiều chủ đầu tư)
/// và đã liên kết Zalo (đã xác minh); chỉ xếp hàng cho người còn trong hạn tin tư vấn — người quá hạn chỉ đếm.
/// </summary>
public static class ZaloCampaigns
{
    /// <summary>(khách trong hạn, số khách quá hạn) của một nhóm.</summary>
    public static async Task<(List<int> TrongHan, int QuaHan, bool CoOa)> AudienceAsync(AppDbContext db, int tenantId,
        CampaignAudience doiTuong, DateTime now, CancellationToken ct = default)
    {
        var oa = await ZaloOaResolver.ForTenantAsync(db, tenantId, ct);
        if (oa == null) return ([], 0, false);

        var linked = (await db.ZaloFollowers.AsNoTracking()
                .Where(f => f.ZaloOaId == oa.Id && f.CustomerId != null && f.DangQuanTam)
                .Select(f => new { CustomerId = f.CustomerId!.Value, f.TuongTacCuoi })
                .ToListAsync(ct))
            .GroupBy(f => f.CustomerId)
            .ToDictionary(g => g.Key, g => g.Max(x => x.TuongTacCuoi));
        if (linked.Count == 0) return ([], 0, true);

        var ids = linked.Keys.ToList();
        var coVi = await db.PointLedgers.AsNoTracking()
            .Where(l => l.TenantId == tenantId && ids.Contains(l.CustomerId))
            .Select(l => l.CustomerId).Distinct().ToListAsync(ct);
        var nhom = await FilterAsync(db, tenantId, doiTuong, coVi, now, ct);

        var trongHan = nhom.Where(id => ZaloWindow.CanSendFree(linked[id], now)).ToList();
        return (trongHan, nhom.Count - trongHan.Count, true);
    }

    private static async Task<List<int>> FilterAsync(AppDbContext db, int tenantId, CampaignAudience a, List<int> ids, DateTime now, CancellationToken ct)
    {
        switch (a)
        {
            case CampaignAudience.LauChuaQuayLai:
            {
                var moc = now.AddDays(-CampaignRules.NgayLauChuaQuayLai);
                var ganDay = await db.PointLedgers.AsNoTracking()
                    .Where(l => l.TenantId == tenantId && ids.Contains(l.CustomerId) && l.Loai == LedgerType.Cong && l.ThoiGian >= moc)
                    .Select(l => l.CustomerId).Distinct().ToListAsync(ct);
                return ids.Except(ganDay).ToList();
            }
            case CampaignAudience.SapHetHanDiem:
            {
                var han = await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.HanDiemThang).FirstOrDefaultAsync(ct);
                if (han == null) return [];
                var list = new List<int>();
                foreach (var id in ids)
                    if (await PointExpiry.ExpiringSoonAsync(db, id, tenantId, han, now, ct) > 0) list.Add(id);
                return list;
            }
            case CampaignAudience.HangCao:
            {
                var list = new List<int>();
                foreach (var id in ids)
                    if (MemberTiers.Of(await PointExpiry.Earned12MonthsAsync(db, id, tenantId, now, ct)) >= MemberTier.Vang) list.Add(id);
                return list;
            }
            default:
                return ids;
        }
    }

    /// <summary>Lưu chiến dịch và xếp hàng tin (một lần SaveChanges). Kiểm giới hạn 1 chiến dịch / ngày trước khi gọi.</summary>
    public static async Task<ZaloCampaign> SendAsync(AppDbContext db, ZaloCampaign c, string tenChuDauTu, string? link, DateTime now, CancellationToken ct = default)
    {
        var (ids, quaHan, _) = await AudienceAsync(db, c.TenantId, c.DoiTuong, now, ct);
        if (ids.Count == 0) return c; // không ai nhận được → không lưu, không chiếm lượt gửi trong ngày
        var text = CampaignRules.Compose(c.NoiDung, tenChuDauTu, c.KemLinkDoiQua ? link : null);
        foreach (var id in ids) ZaloNotify.Customer(db, c.TenantId, id, ZaloKinds.ChienDich, text);
        c.SoNguoiNhan = ids.Count;
        c.SoQuaHan = quaHan;
        c.TaoLuc = now;
        db.ZaloCampaigns.Add(c);
        await db.SaveChangesAsync(ct);
        return c;
    }
}

internal sealed class ZaloCampaignModel : IEntityTypeConfiguration<ZaloCampaign>
{
    public void Configure(EntityTypeBuilder<ZaloCampaign> e)
    {
        e.Property(x => x.NoiDung).HasMaxLength(CampaignRules.MaxNoiDung).IsRequired();
        e.Property(x => x.NguoiTao).HasMaxLength(150);
        e.HasIndex(x => new { x.TenantId, x.TaoLuc });
    }
}
