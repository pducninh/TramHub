using EVStation.Core.Loyalty;
using EVStation.Core.Shared.Wallet;
using EVStation.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Infrastructure.Loyalty;

/// <summary>Một ví của khách (theo chủ đầu tư) kèm điểm đang chờ đối soát.</summary>
public sealed class WalletInfo
{
    public int TenantId { get; init; }
    public string TenChuDauTu { get; init; } = string.Empty;

    /// <summary>Điểm khả dụng (đã trừ điểm đang tạm giữ).</summary>
    public int SoDu { get; init; }

    /// <summary>Điểm dự kiến của các phiếu chưa đối soát xong.</summary>
    public int DiemCho { get; init; }

    public bool ChuDauTuHoatDong { get; init; }
}

/// <summary>Danh sách ví của khách cho trang khách hàng / Zalo (db ngữ cảnh hệ thống — đã lọc theo khách).</summary>
public static class LoyaltyWallets
{
    public static async Task<List<WalletInfo>> ListAsync(AppDbContext db, int customerId, CancellationToken ct = default)
    {
        var now = DateTime.Now;
        var balances = await db.PointLedgers.Where(l => l.CustomerId == customerId)
            .GroupBy(l => l.TenantId).Select(g => new { g.Key, Sum = g.Sum(x => x.SoDiem) }).ToListAsync(ct);
        var held = await db.PointHolds.Where(h => h.CustomerId == customerId && h.TrangThai == HoldStatus.DangGiu && h.HetHanLuc > now)
            .GroupBy(h => h.TenantId).Select(g => new { g.Key, Sum = g.Sum(x => x.SoDiem) }).ToListAsync(ct);
        var pending = await db.PointClaims
            .Where(c => c.CustomerId == customerId && (c.TrangThai == ClaimStatus.ChoDoiSoat || c.TrangThai == ClaimStatus.CanXemLai))
            .GroupBy(c => c.TenantId).Select(g => new { g.Key, Sum = g.Sum(x => x.DiemDuKien) }).ToListAsync(ct);
        var tenantIds = balances.Select(b => b.Key).Union(pending.Select(p => p.Key)).ToList();
        var tenants = await db.Tenants.Where(t => tenantIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        return tenantIds.Where(tenants.ContainsKey).Select(t => new WalletInfo
        {
            TenantId = t,
            TenChuDauTu = tenants[t].Ten,
            ChuDauTuHoatDong = tenants[t].DangHoatDong,
            SoDu = (balances.FirstOrDefault(b => b.Key == t)?.Sum ?? 0) - (held.FirstOrDefault(h => h.Key == t)?.Sum ?? 0),
            DiemCho = pending.FirstOrDefault(p => p.Key == t)?.Sum ?? 0,
        }).OrderByDescending(w => w.SoDu).ToList();
    }
}
