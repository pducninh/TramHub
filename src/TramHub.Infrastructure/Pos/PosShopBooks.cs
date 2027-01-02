using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Pos;

/// <summary>Sổ chi của quán đối tác: nơi DUY NHẤT ghi / xóa / đọc <see cref="PosShopExpense"/> (trừ dấu chốt ca do CashShifts gán).</summary>
public static class PosShopBooks
{
    public static async Task<PosShopBook> LoadAsync(AppDbContext db, int shopId, DateTime thang, CancellationToken ct = default)
    {
        var tu = new DateTime(thang.Year, thang.Month, 1);
        var den = tu.AddMonths(1);
        var ban = await db.PosOrders.AsNoTracking()
            .Where(o => o.ShopId == shopId && o.TrangThai == PosOrderStatus.DaThanhToan && o.ThanhToanLuc >= tu && o.ThanhToanLuc < den)
            .Select(o => new { o.TienMat, o.ChuyenKhoan }).ToListAsync(ct);
        // Tính vào tháng tiền thật sự trao tay (lúc chốt), không phải tháng đối soát.
        var doiSoat = await db.PosShopPayouts.Where(p => p.ShopId == shopId && p.ChotLuc >= tu && p.ChotLuc < den).SumAsync(p => p.SoTien, ct);
        var chi = await db.PosShopExpenses.AsNoTracking().Where(x => x.ShopId == shopId && x.Ngay >= tu && x.Ngay < den).ToListAsync(ct);
        var nhap = await db.PosPurchases.AsNoTracking().Where(p => p.ShopId == shopId && p.HuyLuc == null && p.Luc >= tu && p.Luc < den).ToListAsync(ct);
        return PosShopBook.Build(ban.Sum(x => x.TienMat), ban.Sum(x => x.ChuyenKhoan), doiSoat, chi, nhap);
    }

    public static async Task<ServiceResult<PosShopExpense>> AddAsync(AppDbContext db, int shopId, PosExpenseKind loai, decimal? soTien, DateTime ngay,
        string? ghiChu, bool tuTienBan, PosActor nguoi, DateTime now, CancellationToken ct = default)
    {
        if (PosExpenseRules.Validate(loai, soTien, ngay, ghiChu, tuTienBan, now) is { } loi) return ServiceResult<PosShopExpense>.Fail(loi);
        var shop = await db.PosShops.AsNoTracking().FirstOrDefaultAsync(s => s.Id == shopId && !s.LaCuaChuTram, ct);
        if (shop == null) return ServiceResult<PosShopExpense>.Fail("Sổ chi này chỉ dành cho quán đối tác.");
        var e = new PosShopExpense
        {
            TenantId = shop.TenantId, ShopId = shopId, Loai = loai, SoTien = soTien!.Value, Ngay = ngay.Date, TuTienBan = tuTienBan,
            GhiChu = PosTableRules.Clean(ghiChu, PosExpenseRules.MaxGhiChu), NguoiTaoId = nguoi.Id ?? "", NguoiTao = PosTableRules.Clean(nguoi.Ten, 150), TaoLuc = now,
        };
        db.PosShopExpenses.Add(e);
        await db.SaveChangesAsync(ct);
        return ServiceResult<PosShopExpense>.Success(e);
    }

    /// <summary><paramref name="chiCuaToi"/>: nhân viên chỉ xóa khoản chính mình chi từ tiền đang giữ.</summary>
    public static async Task<ServiceResult<PosShopExpense>> DeleteAsync(AppDbContext db, int shopId, long id, bool chiCuaToi, PosActor nguoi, DateTime now, CancellationToken ct = default)
    {
        var e = await db.PosShopExpenses.FirstOrDefaultAsync(x => x.Id == id && x.ShopId == shopId && x.XoaLuc == null, ct);
        if (e == null || (chiCuaToi && (!e.TuTienBan || e.NguoiTaoId != nguoi.Id))) return ServiceResult<PosShopExpense>.Fail("Không tìm thấy khoản chi.");
        if (e.ChotCaId != null) return ServiceResult<PosShopExpense>.Fail("Khoản này đã trừ khi chốt ca nên không xóa được.");
        e.XoaLuc = now;
        e.NguoiXoa = PosTableRules.Clean(nguoi.Ten, 150);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return ServiceResult<PosShopExpense>.Fail("Khoản này vừa được chốt ca hoặc xóa ở máy khác. Vui lòng tải lại trang.");
        }
        return ServiceResult<PosShopExpense>.Success(e);
    }
}
