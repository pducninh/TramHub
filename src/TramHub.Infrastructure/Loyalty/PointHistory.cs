using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Loyalty;

/// <param name="SoDuSau">Số điểm trong ví ngay sau lần này.</param>
public sealed record PointHistoryItem(long Id, DateTime ThoiGian, int SoDiem, string TieuDe, string? ChiTiet, int SoDuSau);

public sealed record PointHistoryPage(IReadOnlyList<PointHistoryItem> Items, long? TiepTheo);

/// <summary>Lịch sử điểm cho khách (db ngữ cảnh hệ thống — TỰ lọc theo khách và chủ đầu tư).</summary>
public static class PointHistory
{
    public const int MoiTrang = 30;

    /// <param name="truoc">Chỉ lấy các lần trước bút toán này (trang sau).</param>
    public static async Task<PointHistoryPage> LoadAsync(AppDbContext db, int customerId, int tenantId, long? truoc = null, CancellationToken ct = default)
    {
        var cua = db.PointLedgers.AsNoTracking().Where(l => l.CustomerId == customerId && l.TenantId == tenantId);
        var rows = await (truoc is long t ? cua.Where(l => l.Id < t) : cua)
            .OrderByDescending(l => l.Id).Take(MoiTrang + 1).ToListAsync(ct);
        var conNua = rows.Count > MoiTrang;
        if (conNua) rows.RemoveAt(MoiTrang);
        if (rows.Count == 0) return new([], null);

        var refs = rows.Select(l => l.ReferenceId).Distinct().ToList();
        var phien = (await db.PointClaims.AsNoTracking()
                .Where(c => c.CustomerId == customerId && c.TenantId == tenantId && refs.Contains(c.MaPhien))
                .Select(c => new { c.MaPhien, TenTram = c.Station!.TenTram, Kwh = c.Session != null ? c.Session.Kwh : c.AnhKwh })
                .ToListAsync(ct))
            .GroupBy(c => c.MaPhien).ToDictionary(g => g.Key, g => g.First());
        var maQua = rows.Where(l => l.SourceModule == SourceModule.PartnerRedeem)
            .Select(l => long.TryParse(l.ReferenceId, out var id) ? id : 0).Where(id => id > 0).Distinct().ToList();
        var qua = await db.Redemptions.AsNoTracking().Where(r => r.CustomerId == customerId && maQua.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => r.TenQua, ct);

        var dau = rows[0].Id;
        var soDu = await cua.Where(l => l.Id <= dau).SumAsync(l => l.SoDiem, ct);
        var items = new List<PointHistoryItem>(rows.Count);
        foreach (var l in rows)
        {
            string? chiTiet = null;
            if (l.SourceModule == SourceModule.Loyalty && phien.TryGetValue(l.ReferenceId, out var p))
                chiTiet = p.Kwh is > 0 ? $"{p.TenTram} · {p.Kwh.Value:0.##} kWh" : p.TenTram;
            else if (l.SourceModule == SourceModule.PartnerRedeem && long.TryParse(l.ReferenceId, out var rid))
                chiTiet = qua.GetValueOrDefault(rid);
            else if (PointHistoryRules.SoHoaDon(l) is { } so)
                chiTiet = "Hóa đơn " + so;
            items.Add(new(l.Id, l.ThoiGian, l.SoDiem, PointHistoryRules.Title(l), chiTiet, soDu));
            soDu -= l.SoDiem;
        }
        return new(items, conNua ? rows[^1].Id : null);
    }
}
