using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Pos;

/// <summary>Một bàn và các đơn còn mở (chưa thu, hoặc đã trả trước nhưng chưa mang ra).</summary>
/// <param name="DaTra">Từ lúc khách ngồi đã có đơn thu tiền xong.</param>
public sealed record PosTableView(PosTable Ban, List<PosOrder> Don, bool DaTra, DateTime Luc)
{
    public PosTableState TrangThai => PosTableRules.StateOf(Ban, Don, DaTra, Luc);
    public DateTime? CoKhachTu => PosTableRules.CoKhachTu(Ban, Don, Luc);
    public bool CoKhach => TrangThai != PosTableState.Trong;
    public decimal ConPhaiThu => Don.Where(o => o.TrangThai == PosOrderStatus.ChoThanhToan).Sum(o => o.TongTien);
}

/// <param name="CanLam">Đơn có nơi giao (tại bàn, ra xe, tự lấy) chưa mang ra, cũ trước.</param>
public sealed record PosBoard(List<PosTableView> Ban, List<PosOrder> CanLam);

/// <summary>Bàn khách vừa quét, kèm nơi bán đang nhận đơn.</summary>
public sealed record PosTableOrdering(PosTable Ban, Station Tram, PosSeller NguoiBan);

/// <summary>Truy vấn gọi món tại bàn: màn hình "Đơn theo bàn" của quán và tra bàn theo mã QR.</summary>
public static class PosTableBoard
{
    public static Task<List<PosTable>> TablesAsync(AppDbContext db, int stationId, int? shopId, CancellationToken ct = default) =>
        db.PosTables.AsNoTracking().Where(t => t.StationId == stationId && t.ShopId == shopId && t.DangDung)
            .OrderBy(t => t.KhuVuc).ThenBy(t => t.ThuTu).ThenBy(t => t.Id).ToListAsync(ct);

    public static async Task<PosBoard> LoadAsync(AppDbContext db, int stationId, int? shopId, DateTime today, CancellationToken ct = default, DateTime? luc = null)
    {
        var now = luc ?? DateTime.Now;
        var tables = await TablesAsync(db, stationId, shopId, ct);
        var orders = await Open(db, today).Where(o => o.StationId == stationId && o.ShopId == shopId)
            .OrderBy(o => o.TaoLuc).ToListAsync(ct);
        var byTable = orders.Where(o => o.TableId != null).ToLookup(o => o.TableId!.Value);
        var daTra = await PaidAsync(db, tables.Where(t => !byTable.Contains(t.Id)).ToList(), now, ct);
        return new PosBoard(tables.Select(t => new PosTableView(t, byTable[t.Id].ToList(), daTra.Contains(t.Id), now)).ToList(),
            orders.Where(o => PosRules.CoNoiGiao(o) && o.PhucVuXongLuc == null).ToList());
    }

    public static async Task<PosTableView> TableAsync(AppDbContext db, PosTable ban, DateTime today, CancellationToken ct = default) =>
        new(ban, await Open(db, today).Where(o => o.TableId == ban.Id).OrderBy(o => o.TaoLuc).ToListAsync(ct),
            (await PaidAsync(db, [ban], DateTime.Now, ct)).Count > 0, DateTime.Now);

    /// <summary>Trong các bàn còn khách ngồi, bàn nào đã có đơn thu tiền từ lúc khách ngồi.</summary>
    private static async Task<HashSet<int>> PaidAsync(AppDbContext db, List<PosTable> tables, DateTime now, CancellationToken ct)
    {
        var ngoi = tables.Where(t => PosTableRules.CoKhachTu(t, [], now) != null).ToDictionary(t => t.Id, t => t.CoKhachTu!.Value);
        if (ngoi.Count == 0) return [];
        var ids = ngoi.Keys.ToList();
        var tu = ngoi.Values.Min();
        var thu = await db.PosOrders.AsNoTracking().Where(o => o.TableId != null && ids.Contains(o.TableId.Value)
            && o.TrangThai == PosOrderStatus.DaThanhToan && o.ThanhToanLuc >= tu).Select(o => new { Ban = o.TableId!.Value, o.ThanhToanLuc }).ToListAsync(ct);
        return thu.Where(x => x.ThanhToanLuc >= ngoi[x.Ban]).Select(x => x.Ban).ToHashSet();
    }

    /// <summary>Khách vừa ngồi vào bàn, chưa gọi món (bàn đang có khách thì giữ giờ cũ).</summary>
    public static async Task SeatAsync(AppDbContext db, int tableId, DateTime now, CancellationToken ct = default)
    {
        var ban = await db.PosTables.FirstAsync(t => t.Id == tableId, ct);
        ban.CoKhachTu = PosTableRules.CoKhachTu(ban, [], now) ?? now;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Khách đã về, bàn dọn xong. Còn đơn chưa thu hoặc món chưa mang ra thì không cho.</summary>
    public static async Task<ServiceResult<bool>> ClearAsync(AppDbContext db, int tableId, DateTime today, CancellationToken ct = default)
    {
        var don = await Open(db, today).Where(o => o.TableId == tableId).Select(o => o.TrangThai).ToListAsync(ct);
        if (don.Contains(PosOrderStatus.ChoThanhToan)) return ServiceResult<bool>.Fail("Bàn còn đơn chưa thu tiền. Thu hoặc hủy đơn trước rồi dọn bàn.");
        if (don.Count > 0) return ServiceResult<bool>.Fail("Bàn còn món chưa mang ra. Bấm \"Đã mang ra\" trước rồi dọn bàn.");
        var ban = await db.PosTables.FirstAsync(t => t.Id == tableId, ct);
        (ban.CoKhachTu, ban.GoiLuc) = (null, null);
        await db.SaveChangesAsync(ct);
        return ServiceResult<bool>.Success(true);
    }

    /// <summary>Đơn còn việc phải làm: chưa thu tiền, hoặc đơn có nơi giao đã trả trước mà chưa mang ra. Đơn cũ hơn hôm qua coi như bỏ quên.</summary>
    private static IQueryable<PosOrder> Open(AppDbContext db, DateTime today)
    {
        var tu = today.AddDays(-1);
        return db.PosOrders.AsNoTracking().Include(o => o.Lines).Where(o => o.TaoLuc >= tu
            && (o.TrangThai == PosOrderStatus.ChoThanhToan
                || (o.TrangThai == PosOrderStatus.DaThanhToan && (o.TableId != null || o.Nguon != PosOrderSource.TaiQuay) && o.PhucVuXongLuc == null)));
    }

    /// <summary>
    /// Khách quét QR bàn (<paramref name="db"/> là ngữ cảnh hệ thống): bàn còn dùng + trạm / chủ đầu tư đang phục vụ + quầy / quán
    /// đang nhận gọi món và có món. Null = không nhận đơn được.
    /// </summary>
    public static async Task<PosTableOrdering?> FindAsync(AppDbContext db, string? ma, DateTime now, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ma) || ma.Length > 16) return null;
        var key = ma.Trim().ToLowerInvariant();
        var ban = await db.PosTables.Include(t => t.Station).FirstOrDefaultAsync(t => t.Ma == key && t.DangDung, ct);
        if (ban?.Station == null) return null;
        var st = await PosService.OrderableStationAsync(db, ban.Station.MaTram, now, ct, taiBan: true);
        if (st == null) return null;
        var seller = PosSellers.Find(await PosSellers.ListAsync(db, [st], PosViewer.KhachGoiMon, ct: ct), st.Id, ban.ShopId);
        return seller == null ? null : new PosTableOrdering(ban, st, seller);
    }
}
