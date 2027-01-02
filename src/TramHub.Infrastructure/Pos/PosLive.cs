using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Pos;

/// <summary>Tình hình NGAY LÚC NÀY của một quầy / quán (đầu Trang quán, tự cập nhật).</summary>
public sealed class PosLiveView
{
    /// <summary>Đơn đã thu từ 0 giờ hôm nay.</summary>
    public PosPeriodTotal HomNay { get; init; } = PosPeriodTotal.Empty;
    public decimal HomQua { get; init; }
    public int SoDonChoThu { get; init; }
    public decimal TienChoThu { get; init; }
    public int TongBan { get; init; }
    public int BanCoKhach { get; init; }
    public int BanChoDon { get; init; }
    /// <summary>Bàn đang bấm gọi nhân viên / tính tiền.</summary>
    public List<PosTable> BanGoi { get; init; } = [];
    /// <summary>Đơn có nơi giao chưa mang ra, và đơn chờ lâu nhất gọi lúc nào.</summary>
    public int DonCanLam { get; init; }
    public DateTime? ChoLauNhat { get; init; }
    public List<string> SapHet { get; init; } = [];
    public int BaoHetMon { get; init; }
    public int TienCanXem { get; init; }
    public int HoaDonLoi { get; init; }
    /// <summary>Quán đối tác: số lần nhân viên nộp tiền chốt ca, chờ quản lý quán nhận.</summary>
    public int ChotCaChoNhan { get; init; }

    public bool CoViec => BanGoi.Count + BanChoDon + SapHet.Count + BaoHetMon + TienCanXem + HoaDonLoi + ChotCaChoNhan > 0;
}

/// <summary>Gom số liệu lúc này. CHỈ đọc (trang hỏi lại liên tục), không ghi gì vào CSDL.</summary>
public static class PosLive
{
    public static async Task<PosLiveView> LoadAsync(AppDbContext db, int stationId, int? shopId, DateTime now, CancellationToken ct = default)
    {
        var today = now.Date;
        var yesterday = today.AddDays(-1);
        var don = db.PosOrders.AsNoTracking().Where(o => o.StationId == stationId && o.ShopId == shopId);
        var thu = await don.Where(o => o.TrangThai == PosOrderStatus.DaThanhToan && o.ThanhToanLuc >= yesterday)
            .Select(o => new { o.ThanhToanLuc, o.TongTien, o.TienMat, o.ChuyenKhoan, o.TienTruBangDiem }).ToListAsync(ct);
        var nay = thu.Where(o => o.ThanhToanLuc >= today).ToList();
        var cho = await don.Where(o => o.TrangThai == PosOrderStatus.ChoThanhToan && o.TaoLuc >= yesterday).Select(o => o.TongTien).ToListAsync(ct);
        var board = await PosTableBoard.LoadAsync(db, stationId, shopId, today, ct, now);

        var mon = await db.PosProducts.AsNoTracking()
            .Where(p => p.ShopId == shopId && p.DangBan && p.TheoDoiKho && (p.StationId == null || p.StationId == stationId)).ToListAsync(ct);
        var monIds = mon.Select(p => p.Id).ToList();
        var ton = await db.PosStocks.AsNoTracking().Where(x => x.StationId == stationId && monIds.Contains(x.ProductId)).ToDictionaryAsync(x => x.ProductId, x => x.Ton, ct);

        return new PosLiveView
        {
            HomNay = new PosPeriodTotal(nay.Count, nay.Sum(o => o.TongTien), nay.Sum(o => o.TienMat), nay.Sum(o => o.ChuyenKhoan), nay.Sum(o => o.TienTruBangDiem)),
            HomQua = thu.Where(o => o.ThanhToanLuc < today).Sum(o => o.TongTien),
            SoDonChoThu = cho.Count,
            TienChoThu = cho.Sum(),
            TongBan = board.Ban.Count,
            BanCoKhach = board.Ban.Count(t => t.CoKhach),
            BanChoDon = board.Ban.Count(t => t.TrangThai == PosTableState.ChoDon),
            BanGoi = board.Ban.Where(t => t.Ban.GoiLuc != null).Select(t => t.Ban).OrderBy(t => t.GoiLuc).ToList(),
            DonCanLam = board.CanLam.Count,
            ChoLauNhat = board.CanLam.Count == 0 ? null : board.CanLam.Min(o => o.TaoLuc),
            SapHet = mon.Where(p => PosStockRules.SapHet(p, ton.GetValueOrDefault(p.Id))).OrderBy(p => ton.GetValueOrDefault(p.Id)).ThenBy(p => p.Ten).Select(p => p.Ten).ToList(),
            BaoHetMon = await db.PosSoldOuts.CountAsync(x => x.StationId == stationId && x.Den > now && x.Product!.ShopId == shopId && x.Product.DangBan, ct),
            ChotCaChoNhan = shopId == null ? 0 : await db.CashHandovers.CountAsync(h => h.QuanId == shopId && h.TrangThai == Core.Shared.CashHandoverStatus.ChoNhan, ct),
            TienCanXem = await BankReviewAsync(db, shopId, now, ct),
            HoaDonLoi = await db.PosEInvoices.CountAsync(e => (e.TrangThai == PosEInvoiceStatus.Loi || e.TrangThai == PosEInvoiceStatus.CanKiemTra)
                && db.PosOrders.Any(o => o.Id == e.OrderId && o.StationId == stationId && o.ShopId == shopId), ct),
        };
    }

    /// <summary>Khoản chuyển khoản chưa ai xử lý, cùng quy tắc <see cref="PosBankRules.CanXuLy"/> với trang Tiền chuyển khoản.</summary>
    private static async Task<int> BankReviewAsync(AppDbContext db, int? shopId, DateTime now, CancellationToken ct)
    {
        var tu = now.AddDays(-30);
        var items = await db.PosBankPayments.AsNoTracking().Where(p => p.ShopId == shopId && p.XuLyLuc == null && p.NhanLuc >= tu
            && p.KetQua != PosBankResult.DaKhop && p.KetQua != PosBankResult.KhongCoMa && p.KetQua != PosBankResult.KhacTaiKhoan).ToListAsync(ct);
        if (items.Count == 0) return 0;
        async Task<Dictionary<long, PosOrder>> Don(IEnumerable<long?> xs)
        {
            var ids = xs.Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
            return await db.PosOrders.AsNoTracking().Where(o => ids.Contains(o.Id)).ToDictionaryAsync(o => o.Id, ct);
        }
        var orders = await Don(items.Select(p => p.OrderId));
        var gop = await Don(orders.Values.Select(o => o.GopVaoId));
        PosOrder? Cua(PosBankPayment p) => p.OrderId is long id && orders.TryGetValue(id, out var o)
            ? o.GopVaoId is long g ? gop.GetValueOrDefault(g) ?? o : o : null;
        var nhan = await PosBankService.ReceivedAsync(db, items.Select(Cua).Where(o => o != null).Select(o => o!.Id).Distinct().ToList(), 0, ct);
        return items.Count(p => PosBankRules.CanXuLy(p, Cua(p), Cua(p) is { } o ? nhan.GetValueOrDefault(o.Id) : 0, now));
    }
}
