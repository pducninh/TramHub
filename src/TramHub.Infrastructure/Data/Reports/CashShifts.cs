using Microsoft.EntityFrameworkCore;
using TramHub.Core.CarWash;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Shared;

namespace TramHub.Infrastructure.Data.Reports;

/// <summary>Một khoản tiền mặt nhân viên đang giữ. <paramref name="DungGiuaChung"/>: lượt rửa bị dừng / lỗi, không tính vào tiền phải nộp.</summary>
public sealed record CashItem(string UserId, string? TenNguoiThu, string Nguon, string Ma, string MoTa, DateTime Luc, decimal SoTien, bool DungGiuaChung, string? GhiChu);

public sealed record CashHolder(string UserId, string HoTen, IReadOnlyList<CashItem> Items)
{
    public decimal PhaiNop => Items.Where(i => !i.DungGiuaChung).Sum(i => i.SoTien);
    public decimal DungGiuaChung => Items.Where(i => i.DungGiuaChung).Sum(i => i.SoTien);
    public DateTime TuLuc => Items.Min(i => i.Luc);
}

/// <summary>
/// Chốt ca tiền mặt (nơi ghép vì gom Bán hàng + Rửa xe), chạy trên <see cref="AppDbContext"/> theo chủ đầu tư.
/// Khoản đang giữ = khoản tiền mặt có <c>NguoiThuId</c> mà chưa có <c>ChotCaId</c>. Tiền của quán chủ khác không thuộc chủ trạm nên không tính;
/// quán đó chốt ca RIÊNG: truyền <c>quan</c> (Id quán đối tác) — chỉ gồm bán hàng của quán, trừ khoản nhân viên đã chi từ tiền đang giữ.
/// </summary>
public static class CashShifts
{
    private static IQueryable<PosOrder> Orders(AppDbContext db, string? userId, int? quan) =>
        db.PosOrders.Where(o => o.NguoiThuId != null && o.ChotCaId == null && (userId == null || o.NguoiThuId == userId)
            && o.TrangThai == PosOrderStatus.DaThanhToan && o.TienMat > 0
            && (quan == null
                ? o.ShopId == null || o.Shop!.LaCuaChuTram
                : o.ShopId == quan && !o.Shop!.LaCuaChuTram && (o.Shop.ChotCaTu == null || o.ThanhToanLuc >= o.Shop.ChotCaTu)));

    // Nhân viên quán đối tác lấy tiền bán hàng đang giữ để mua đồ cho quán.
    private static IQueryable<PosShopExpense> Spends(AppDbContext db, string? userId, int? quan) =>
        db.PosShopExpenses.Where(x => quan != null && x.ShopId == quan && x.TuTienBan && x.XoaLuc == null && x.ChotCaId == null && (userId == null || x.NguoiTaoId == userId));

    // Chỉ lượt máy đã chạy thật (BatDauLuc). Máy không chạy thì nhân viên trả lại tiền hoặc thu lại ở lượt mới.
    private static IQueryable<CarWashSession> Washes(AppDbContext db, string? userId, int? quan) =>
        db.CarWashSessions.Where(s => quan == null && s.NguoiThuId != null && s.ChotCaId == null && (userId == null || s.NguoiThuId == userId)
            && (s.HinhThucThanhToan == CarWashPaymentMethod.TienMat || s.HinhThucThanhToan == CarWashPaymentMethod.HonHopTienMat)
            && s.SoTien > 0 && s.BatDauLuc != null && s.NhanTienLuc == null);

    // Tiền mặt khách nạp vào ví (bỏ lần nạp đã hủy vì ghi nhầm).
    private static IQueryable<MoneyLedger> TopUps(AppDbContext db, string? userId, int? quan) =>
        db.MoneyLedgers.Where(l => quan == null && l.Loai == MoneyEntryType.Nap && l.HinhThuc == MoneyMethod.TienMat && l.NguoiThuId != null && l.ChotCaId == null
            && (userId == null || l.NguoiThuId == userId)
            && !db.MoneyLedgers.Any(x => x.TenantId == l.TenantId && x.ReferenceId == l.ReferenceId && x.Loai == MoneyEntryType.HuyNap));

    private static CashItem Item(MoneyLedger l) =>
        new(l.NguoiThuId!, l.NguoiThucHien, "Nạp ví", l.ReferenceId, "Khách nạp tiền vào ví", l.ThoiGian, l.SoTien, false, null);

    private static CashItem Item(PosShopExpense x) =>
        new(x.NguoiTaoId, x.NguoiTao, "Đã chi", "", x.GhiChu ?? PosExpenseRules.Label(x.Loai), x.TaoLuc, -x.SoTien, false, null);

    private static CashItem Item(PosOrder o) =>
        new(o.NguoiThuId!, o.NguoiThu, "Bán hàng", o.SoHoaDon, "Hóa đơn bán hàng", o.ThanhToanLuc ?? o.TaoLuc, o.TienMat, false, o.GhiChu);

    private static CashItem Item(CarWashSession s) =>
        new(s.NguoiThuId!, s.NguoiXacNhanThanhToan, "Rửa xe", s.MaLuot, s.TenGoi, s.XacNhanThanhToanLuc ?? s.TaoLuc, s.SoTien,
            s.TrangThai is not (CarWashSessionStatus.HoanThanh or CarWashSessionStatus.DangRua), s.GhiChu);

    /// <summary>Ai đang giữ tiền mặt chưa nộp (<paramref name="userId"/> null = mọi người).</summary>
    public static async Task<List<CashHolder>> HoldersAsync(AppDbContext db, string? userId = null, CancellationToken ct = default, int? quan = null)
    {
        var items = (await Orders(db, userId, quan).AsNoTracking().ToListAsync(ct)).Select(Item)
            .Concat((await Washes(db, userId, quan).AsNoTracking().ToListAsync(ct)).Select(Item))
            .Concat((await TopUps(db, userId, quan).AsNoTracking().ToListAsync(ct)).Select(Item))
            .Concat((await Spends(db, userId, quan).AsNoTracking().ToListAsync(ct)).Select(Item));
        return items.GroupBy(i => i.UserId)
            .Select(g =>
            {
                var ds = g.OrderByDescending(i => i.Luc).ToList();
                return new CashHolder(g.Key, ds.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.TenNguoiThu))?.TenNguoiThu ?? "Nhân viên", ds);
            })
            .OrderByDescending(h => h.PhaiNop).ToList();
    }

    /// <summary>
    /// Chốt toàn bộ khoản đang giữ của một người. <paramref name="tienDaXem"/> = số "phải nộp" lúc mở trang: khác số hiện tại
    /// (vừa có khoản mới) thì từ chối để người bấm xem lại. <paramref name="nguoiNhan"/> khác null = chủ trạm nhận tiền luôn.
    /// </summary>
    public static async Task<ServiceResult<CashHandover>> SubmitAsync(AppDbContext db, string userId, string hoTen, decimal tienDaXem,
        decimal tienNop, string? ghiChu, string? nguoiNhan, DateTime now, CancellationToken ct = default, int? quan = null)
    {
        try
        {
            // Serializable: bấm hai lần cùng lúc không tạo hai lần chốt cho cùng khoản tiền.
            await using var tx = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct)
                : null;
            var orders = await Orders(db, userId, quan).ToListAsync(ct);
            var washes = await Washes(db, userId, quan).ToListAsync(ct);
            var naps = await TopUps(db, userId, quan).ToListAsync(ct);
            var chis = await Spends(db, userId, quan).ToListAsync(ct);
            var items = orders.Select(Item).Concat(washes.Select(Item)).Concat(naps.Select(Item)).Concat(chis.Select(Item)).ToList();
            if (items.Count == 0) return ServiceResult<CashHandover>.Fail("Không có khoản tiền mặt nào cần nộp.");
            var phaiNop = items.Where(i => !i.DungGiuaChung).Sum(i => i.SoTien);
            if (phaiNop != tienDaXem) return ServiceResult<CashHandover>.Fail("Số tiền vừa thay đổi (có khoản thu mới). Vui lòng xem lại rồi bấm lại.");
            if (phaiNop < 0) return ServiceResult<CashHandover>.Fail("Khoản đã chi đang lớn hơn tiền mặt giữ. Xóa khoản chi ghi nhầm hoặc chờ thu thêm rồi chốt ca.");
            if (CashHandoverRules.Validate(tienNop, phaiNop, ghiChu) is { } loi) return ServiceResult<CashHandover>.Fail(loi);

            var h = new CashHandover
            {
                QuanId = quan, UserId = userId, HoTen = Cut(hoTen, 150)!, TuLuc = items.Min(i => i.Luc), DenLuc = items.Max(i => i.Luc), SoKhoan = items.Count,
                TienHeThong = phaiNop, TienDungGiuaChung = items.Where(i => i.DungGiuaChung).Sum(i => i.SoTien),
                TienNop = tienNop, GhiChu = Cut(ghiChu, 300), TaoLuc = now,
            };
            if (nguoiNhan != null)
            {
                h.TrangThai = CashHandoverStatus.DaNhan;
                h.TienNhan = tienNop;
                h.NhanLuc = now;
                h.NguoiNhan = Cut(nguoiNhan, 150);
            }
            db.CashHandovers.Add(h);
            await db.SaveChangesAsync(ct);
            foreach (var o in orders) o.ChotCaId = h.Id;
            foreach (var s in washes) s.ChotCaId = h.Id;
            foreach (var l in naps) l.ChotCaId = h.Id;
            foreach (var x in chis) x.ChotCaId = h.Id;
            await db.SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);
            return ServiceResult<CashHandover>.Success(h);
        }
        catch (Exception ex) when (DbConflicts.IsConflict(ex))
        {
            db.ChangeTracker.Clear();
            return ServiceResult<CashHandover>.Fail("Hệ thống đang xử lý một yêu cầu khác. Vui lòng tải lại trang và thử lại.");
        }
    }

    /// <summary>Nhân viên quán đối tác ghi khoản chi từ tiền mặt đang giữ (không vượt số đang giữ).</summary>
    public static async Task<ServiceResult<PosShopExpense>> SpendAsync(AppDbContext db, int quan, PosExpenseKind loai, decimal? soTien, string? ghiChu,
        PosActor nguoi, DateTime now, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(nguoi.Id)) return ServiceResult<PosShopExpense>.Fail("Vui lòng đăng nhập lại.");
        var giu = (await HoldersAsync(db, nguoi.Id, ct, quan)).FirstOrDefault()?.PhaiNop ?? 0;
        if (soTien > giu) return ServiceResult<PosShopExpense>.Fail($"Bạn đang giữ {PosRules.Money(Math.Max(0, giu))}, không chi quá số này được.");
        return await PosShopBooks.AddAsync(db, quan, loai, soTien, now, ghiChu, true, nguoi, now, ct);
    }

    /// <summary>Chủ trạm (quán đối tác: quản lý quán) đếm tiền và xác nhận lần nộp của nhân viên.</summary>
    public static async Task<ServiceResult<CashHandover>> ConfirmAsync(AppDbContext db, long id, decimal tienNhan, string? ghiChu, string nguoiNhan,
        DateTime now, CancellationToken ct = default, int? quan = null)
    {
        var h = await db.CashHandovers.FirstOrDefaultAsync(x => x.Id == id && x.QuanId == quan, ct);
        if (h == null) return ServiceResult<CashHandover>.Fail("Không tìm thấy lần chốt ca.");
        if (h.TrangThai == CashHandoverStatus.DaNhan) return ServiceResult<CashHandover>.Fail("Lần chốt ca này đã được xác nhận.");
        // Nhân viên đã khai số lệch kèm lý do thì chủ trạm nhận đúng số đó không phải ghi lại.
        if (CashHandoverRules.Validate(tienNhan, h.TienNop, ghiChu) is { } loi) return ServiceResult<CashHandover>.Fail(loi);
        h.TienNhan = tienNhan;
        h.GhiChuNhan = Cut(ghiChu, 300);
        h.TrangThai = CashHandoverStatus.DaNhan;
        h.NhanLuc = now;
        h.NguoiNhan = Cut(nguoiNhan, 150);
        await db.SaveChangesAsync(ct);
        return ServiceResult<CashHandover>.Success(h);
    }

    private static string? Cut(string? s, int n) => string.IsNullOrWhiteSpace(s) ? null : s.Trim() is var t && t.Length > n ? t[..n] : s.Trim();
}
