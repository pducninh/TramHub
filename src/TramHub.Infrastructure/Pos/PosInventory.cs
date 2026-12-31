using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Pos;

/// <summary>Một dòng của phiếu nhập: món, số lượng, tổng tiền trả cho số lượng đó.</summary>
public sealed record PosPurchaseItem(int ProductId, int SoLuong, decimal ThanhTien);

/// <summary>
/// Kho bán hàng: nơi DUY NHẤT đổi <see cref="PosStock"/> và ghi <see cref="PosStockMove"/>. Hai máy cùng đổi một món thì máy sau
/// tự đọc lại và làm lại. Chỉ món bật <see cref="PosProduct.TheoDoiKho"/>.
/// </summary>
public static class PosInventory
{
    private const int SoLanThu = 6;

    /// <summary>Đơn đã thu gần đây mà chưa trừ kho (máy chủ tắt giữa chừng) được trừ bù khi mở trang kho.</summary>
    public const int NgayTruBu = 7;

    private static async Task<T> RetryAsync<T>(AppDbContext db, Func<Task<T>> work)
    {
        for (var i = 1; ; i++)
        {
            try { return await work(); }
            // Trùng số tồn (concurrency) hoặc hai máy cùng tạo dòng tồn đầu tiên (chỉ mục duy nhất): bỏ phần dở, đọc lại từ CSDL.
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                if (i >= SoLanThu) throw;
                await Task.Delay(Random.Shared.Next(10, 40 * i));
            }
        }
    }

    private static async Task<PosStock> StockAsync(AppDbContext db, int tenantId, int stationId, int productId, CancellationToken ct)
    {
        var s = db.PosStocks.Local.FirstOrDefault(x => x.StationId == stationId && x.ProductId == productId)
                ?? await db.PosStocks.FirstOrDefaultAsync(x => x.StationId == stationId && x.ProductId == productId, ct);
        if (s == null) db.PosStocks.Add(s = new PosStock { TenantId = tenantId, StationId = stationId, ProductId = productId });
        return s;
    }

    private static PosStockMove Move(AppDbContext db, PosStock s, PosStockKind loai, int sl, decimal? gia, string? nguoi, string? ghiChu = null)
    {
        s.Ton += sl;
        var m = new PosStockMove
        {
            TenantId = s.TenantId, StationId = s.StationId, ProductId = s.ProductId, Loai = loai, SoLuong = sl, TonSau = s.Ton, DonGia = gia,
            NguoiLam = PosTableRules.Clean(nguoi, 150), GhiChu = PosTableRules.Clean(ghiChu, PosStockRules.MaxGhiChu),
        };
        db.PosStockMoves.Add(m);
        return m;
    }

    /// <summary>Trừ kho cho hóa đơn ĐÃ THU. Gọi lại nhiều lần không trừ thêm.</summary>
    public static Task SellAsync(AppDbContext db, long orderId, CancellationToken ct = default) => RetryAsync(db, async () =>
    {
        var o = await db.PosOrders.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == orderId, ct);
        if (o is not { TrangThai: PosOrderStatus.DaThanhToan, TruKhoLuc: null }) return false;
        var ids = o.Lines.Where(l => l.ProductId != null).Select(l => l.ProductId!.Value).Distinct().ToList();
        var mon = await db.PosProducts.AsNoTracking().Where(p => p.TenantId == o.TenantId && ids.Contains(p.Id) && p.TheoDoiKho).ToListAsync(ct);
        foreach (var p in mon.OrderBy(p => p.Id))
        {
            var s = await StockAsync(db, o.TenantId, o.StationId, p.Id, ct);
            Move(db, s, PosStockKind.Ban, -o.Lines.Where(l => l.ProductId == p.Id).Sum(l => l.SoLuong), p.GiaVon, o.NguoiThu, o.SoHoaDon).OrderId = o.Id;
        }
        o.TruKhoLuc = DateTime.Now;
        await db.SaveChangesAsync(ct);
        return true;
    });

    /// <summary>Hóa đơn đã thu bị hủy: trả lại đúng số đã trừ. Gọi lại nhiều lần không trả thêm.</summary>
    public static Task ReturnAsync(AppDbContext db, long orderId, string? nguoi, CancellationToken ct = default) => RetryAsync(db, async () =>
    {
        var xs = await db.PosStockMoves.AsNoTracking().Where(m => m.OrderId == orderId).ToListAsync(ct);
        foreach (var m in xs.Where(m => m.Loai == PosStockKind.Ban && xs.All(h => h.Loai != PosStockKind.HoanBan || h.ProductId != m.ProductId)).OrderBy(m => m.ProductId))
            Move(db, await StockAsync(db, m.TenantId, m.StationId, m.ProductId, ct), PosStockKind.HoanBan, -m.SoLuong, m.DonGia, nguoi, m.GhiChu).OrderId = orderId;
        await db.SaveChangesAsync(ct);
        return true;
    });

    /// <summary>Trừ bù các hóa đơn đã thu của nơi bán mà lần trước chưa trừ được.</summary>
    public static async Task CatchUpAsync(AppDbContext db, int stationId, int? shopId, CancellationToken ct = default)
    {
        // Chừa 1 phút: hóa đơn vừa thu đang được trừ ở yêu cầu khác.
        DateTime tu = DateTime.Today.AddDays(-NgayTruBu), den = DateTime.Now.AddMinutes(-1);
        var ids = await db.PosOrders.Where(o => o.StationId == stationId && o.ShopId == shopId && o.TrangThai == PosOrderStatus.DaThanhToan
                                                && o.TruKhoLuc == null && o.ThanhToanLuc >= tu && o.ThanhToanLuc < den)
            .OrderBy(o => o.Id).Select(o => o.Id).Take(200).ToListAsync(ct);
        foreach (var id in ids) await SellAsync(db, id, ct);
    }

    /// <summary>Món của người bán (kể cả đang ngưng bán).</summary>
    public static IQueryable<PosProduct> ProductsOf(AppDbContext db, int stationId, int? shopId) =>
        db.PosProducts.Where(p => p.ShopId == shopId && (shopId != null || p.StationId == null || p.StationId == stationId));

    /// <summary>
    /// Nhập hàng: cộng tồn, tính lại giá vốn bình quân, tùy chọn ghi khoản chi "Nhập hàng bán" vào sổ thu chi
    /// (<paramref name="ghiSoChi"/> — CHỈ quầy / quán của chủ trạm). Món chưa theo dõi kho sẽ được bật.
    /// </summary>
    public static async Task<ServiceResult<PosPurchase>> PurchaseAsync(AppDbContext db, int tenantId, int stationId, int? shopId, IReadOnlyCollection<PosPurchaseItem> items,
        string? nhaCungCap, bool ghiSoChi, string nguoi, CancellationToken ct = default)
    {
        items = items.Where(i => i.ProductId > 0 && (i.SoLuong != 0 || i.ThanhTien != 0)).ToList();
        if (items.Count == 0) return ServiceResult<PosPurchase>.Fail("Nhập số lượng cho ít nhất một món.");
        if (items.Count > PosStockRules.MaxDongNhap) return ServiceResult<PosPurchase>.Fail($"Mỗi phiếu nhập tối đa {PosStockRules.MaxDongNhap} món.");
        if (items.Any(i => i.SoLuong is < 1 or > PosStockRules.MaxSoLuong)) return ServiceResult<PosPurchase>.Fail("Số lượng nhập phải là số từ 1 trở lên.");
        if (items.Any(i => i.ThanhTien is < 0 or > PosStockRules.MaxTien)) return ServiceResult<PosPurchase>.Fail("Số tiền nhập hàng chưa đúng.");
        if (items.GroupBy(i => i.ProductId).Any(g => g.Count() > 1)) return ServiceResult<PosPurchase>.Fail("Có món bị chọn hai lần. Gộp lại thành một dòng.");
        return await RetryAsync(db, async () =>
        {
            var ids = items.Select(i => i.ProductId).ToList();
            var mon = await ProductsOf(db, stationId, shopId).Where(p => p.TenantId == tenantId && ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
            if (mon.Count != items.Count) return ServiceResult<PosPurchase>.Fail("Có món không còn trong thực đơn. Tải lại trang rồi chọn lại.");
            var phieu = new PosPurchase
            {
                TenantId = tenantId, StationId = stationId, ShopId = shopId, TongTien = items.Sum(i => i.ThanhTien),
                NhaCungCap = PosTableRules.Clean(nhaCungCap, PosStockRules.MaxGhiChu), NguoiNhap = PosTableRules.Clean(nguoi, 150),
            };
            foreach (var i in items.OrderBy(i => i.ProductId))
            {
                var p = mon[i.ProductId];
                var gia = Math.Round(i.ThanhTien / i.SoLuong, 0, MidpointRounding.AwayFromZero);
                // Món quầy bán chung nhiều trạm có một giá vốn: bình quân trên tổng tồn các trạm.
                var ton = await db.PosStocks.Where(s => s.ProductId == p.Id).SumAsync(s => s.Ton, ct);
                p.GiaVon = PosStockRules.Average(p.TheoDoiKho ? ton : 0, p.GiaVon, i.SoLuong, gia);
                p.TheoDoiKho = true;
                Move(db, await StockAsync(db, tenantId, stationId, p.Id, ct), PosStockKind.Nhap, i.SoLuong, gia, nguoi, phieu.NhaCungCap).Purchase = phieu;
            }
            db.PosPurchases.Add(phieu);
            if (!ghiSoChi || phieu.TongTien <= 0)
            {
                await db.SaveChangesAsync(ct);
                return ServiceResult<PosPurchase>.Success(phieu);
            }
            var chi = new CashEntry
            {
                TenantId = tenantId, StationId = stationId, Ngay = phieu.Luc.Date, Loai = CashKind.Chi, DanhMuc = CashCategory.NhapHang, SoTien = phieu.TongTien,
                GhiChu = "Nhập hàng bán" + (phieu.NhaCungCap != null ? " – " + phieu.NhaCungCap : ""), NguoiTao = phieu.NguoiNhap,
            };
            db.CashEntries.Add(chi);
            // Hai lần lưu (cần mã khoản chi) trong một giao dịch.
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.SaveChangesAsync(ct);
            phieu.CashEntryId = chi.Id;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return ServiceResult<PosPurchase>.Success(phieu);
        });
    }

    /// <summary>Hủy phiếu nhập ghi nhầm: trừ lại tồn, tính lại giá vốn, xóa khoản chi đã ghi.</summary>
    public static Task<ServiceResult<PosPurchase>> CancelPurchaseAsync(AppDbContext db, int id, string nguoi, CancellationToken ct = default) => RetryAsync(db, async () =>
    {
        var phieu = await db.PosPurchases.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (phieu == null) return ServiceResult<PosPurchase>.Fail("Không tìm thấy phiếu nhập.");
        if (phieu.HuyLuc != null) return ServiceResult<PosPurchase>.Fail("Phiếu nhập này đã hủy.");
        foreach (var l in phieu.Lines.Where(l => l.Loai == PosStockKind.Nhap).OrderBy(l => l.ProductId).ToList())
        {
            var ton = await db.PosStocks.Where(s => s.ProductId == l.ProductId).SumAsync(s => s.Ton, ct);
            var p = await db.PosProducts.FirstOrDefaultAsync(x => x.Id == l.ProductId, ct);
            if (p != null) p.GiaVon = PosStockRules.Undo(ton, p.GiaVon, l.SoLuong, l.DonGia ?? 0);
            Move(db, await StockAsync(db, l.TenantId, l.StationId, l.ProductId, ct), PosStockKind.HuyNhap, -l.SoLuong, l.DonGia, nguoi).Purchase = phieu;
        }
        phieu.HuyLuc = DateTime.Now;
        phieu.NguoiHuy = PosTableRules.Clean(nguoi, 150);
        if (phieu.CashEntryId is long chi && await db.CashEntries.FirstOrDefaultAsync(x => x.Id == chi, ct) is { } e) db.CashEntries.Remove(e);
        await db.SaveChangesAsync(ct);
        return ServiceResult<PosPurchase>.Success(phieu);
    });

    /// <summary>
    /// Kiểm kho: mỗi món gồm số hệ thống nhân viên NHÌN THẤY và số đếm được. Cộng phần chênh vào tồn hiện tại, nên hàng bán ra
    /// trong lúc đang đếm không bị mất. Trả số món có chênh lệch.
    /// </summary>
    public static async Task<ServiceResult<int>> CountAsync(AppDbContext db, int tenantId, int stationId, int? shopId,
        IReadOnlyDictionary<int, (int DaXem, int Dem)> dem, string? ghiChu, string nguoi, CancellationToken ct = default)
    {
        if (dem.Count == 0) return ServiceResult<int>.Fail("Nhập số đếm được cho ít nhất một món.");
        if (dem.Values.Any(x => x.Dem is < 0 or > PosStockRules.MaxSoLuong)) return ServiceResult<int>.Fail("Số đếm phải từ 0 trở lên.");
        return await RetryAsync(db, async () =>
        {
            var ids = dem.Keys.ToList();
            var mon = await ProductsOf(db, stationId, shopId).AsNoTracking().Where(p => p.TenantId == tenantId && p.TheoDoiKho && ids.Contains(p.Id)).ToListAsync(ct);
            var lech = 0;
            foreach (var p in mon.OrderBy(p => p.Id))
            {
                var chenh = dem[p.Id].Dem - dem[p.Id].DaXem;
                if (chenh == 0) continue;
                Move(db, await StockAsync(db, tenantId, stationId, p.Id, ct), PosStockKind.KiemKho, chenh, p.GiaVon, nguoi, ghiChu);
                lech++;
            }
            await db.SaveChangesAsync(ct);
            return ServiceResult<int>.Success(lech);
        });
    }

    /// <summary>Hàng hỏng, hết hạn, dùng nội bộ: trừ kho, bắt buộc có lý do.</summary>
    public static async Task<ServiceResult<int>> WasteAsync(AppDbContext db, int tenantId, int stationId, int? shopId, int productId, int soLuong, string? lyDo, string nguoi, CancellationToken ct = default)
    {
        if (PosTableRules.Clean(lyDo, PosStockRules.MaxGhiChu) == null) return ServiceResult<int>.Fail("Nhập lý do hao hụt.");
        if (soLuong is < 1 or > PosStockRules.MaxSoLuong) return ServiceResult<int>.Fail("Số lượng phải từ 1 trở lên.");
        return await RetryAsync(db, async () =>
        {
            var p = await ProductsOf(db, stationId, shopId).AsNoTracking().FirstOrDefaultAsync(x => x.Id == productId && x.TenantId == tenantId && x.TheoDoiKho, ct);
            if (p == null) return ServiceResult<int>.Fail("Món này chưa theo dõi kho.");
            var s = await StockAsync(db, tenantId, stationId, productId, ct);
            Move(db, s, PosStockKind.HaoHut, -soLuong, p.GiaVon, nguoi, lyDo);
            await db.SaveChangesAsync(ct);
            return ServiceResult<int>.Success(s.Ton);
        });
    }
}
