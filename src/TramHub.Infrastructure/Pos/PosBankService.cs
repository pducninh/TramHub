using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Pos;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;

namespace TramHub.Infrastructure.Pos;

/// <summary>Hóa đơn thu chuyển khoản mà SePay chưa báo tiền về.</summary>
public sealed record PosMissingTransfer(long OrderId, string SoHoaDon, DateTime ThuLuc, decimal ChuyenKhoan, decimal DaNhan, string? NguoiThu);

/// <summary>
/// Tự nhận tiền chuyển khoản bán hàng qua SePay, khóa riêng từng người bán. Lưu giao dịch TRƯỚC rồi mới thu hóa đơn: thu không được
/// (nhân viên vừa thu / sửa đơn ở máy khác) thì khoản tiền vẫn còn đó để xem lại.
/// </summary>
public sealed class PosBankService
{
    private readonly SystemDbFactory _dbf;
    private readonly PosService _pos;
    private readonly ILogger<PosBankService> _log;

    public PosBankService(SystemDbFactory dbf, PosService pos, ILogger<PosBankService> log)
    {
        _dbf = dbf;
        _pos = pos;
        _log = log;
    }

    /// <param name="shopId">null = kết nối của chủ trạm; có giá trị = kết nối riêng của quán.</param>
    private static async Task<IPosCheckoutConfig?> ConfigAsync(AppDbContext db, int tenantId, int? shopId, CancellationToken ct) => shopId is int q
        ? await db.PosShops.FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == q, ct)
        : await db.PosSettings.FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);

    public async Task<bool> AuthenticateAsync(int tenantId, int? shopId, string? key, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        await using var db = _dbf.Create();
        return PosBankRules.VerifyKey(key, (await ConfigAsync(db, tenantId, shopId, ct))?.SePayKhoaHash);
    }

    /// <summary>Xử lý một tin báo. Null = không cần lưu (tiền ra) hoặc đã nhận trước đó.</summary>
    public async Task<PosBankPayment?> ProcessAsync(int tenantId, int? shopId, BankTxInput input, CancellationToken ct = default)
    {
        await using var db = _dbf.Create();
        var now = DateTime.Now;
        if (await ConfigAsync(db, tenantId, shopId, ct) is not { } cfg) return null;
        cfg.SePayTinCuoiLuc = now;

        var ma = Cut($"{input.Nguon}-{input.MaNguon}", 100)!;
        if (!input.LaTienVao || input.SoTien <= 0 || await SeenAsync(db, tenantId, shopId, ma, ct))
        {
            await db.SaveChangesAsync(ct);
            return null;
        }

        var pay = new PosBankPayment
        {
            TenantId = tenantId, ShopId = shopId, MaGiaoDich = ma, SoTien = input.SoTien, NoiDung = Cut(input.NoiDung, 500),
            ThoiGianGiaoDich = input.ThoiGian, NhanLuc = now,
        };
        var thu = await MatchAsync(db, cfg, pay, input, ct);
        db.PosBankPayments.Add(pay);
        var cu = now.AddDays(-PosBankRules.NgayGiuKhoanLa);
        db.PosBankPayments.RemoveRange(await db.PosBankPayments.Where(p => p.TenantId == tenantId && p.NhanLuc < cu
            && (p.KetQua == PosBankResult.KhongCoMa || p.KetQua == PosBankResult.KhacTaiKhoan)).OrderBy(p => p.Id).Take(100).ToListAsync(ct));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // SePay gửi lặp cùng lúc: lượt kia đã lưu. Lỗi khác thì ném ra để SePay gửi lại.
            await using var check = _dbf.Create();
            if (!await SeenAsync(check, tenantId, shopId, ma, ct)) throw;
            return null;
        }

        if (thu) pay = await CollectAsync(pay.Id, ct);
        await NotifyAsync(pay, ct);
        _log.LogInformation("Tiền bán hàng {Ma} của chủ đầu tư {TenantId}: {SoTien} → {KetQua}", ma, tenantId, pay.SoTien, pay.KetQua);
        return pay;
    }

    private static Task<bool> SeenAsync(AppDbContext db, int tenantId, int? shopId, string ma, CancellationToken ct) =>
        db.PosBankPayments.AsNoTracking().AnyAsync(p => p.TenantId == tenantId && p.ShopId == shopId && p.MaGiaoDich == ma, ct);

    /// <summary>Tìm hóa đơn cho khoản tiền; trả true khi đủ tiền và nên thu ngay.</summary>
    private static async Task<bool> MatchAsync(AppDbContext db, IPosCheckoutConfig cfg, PosBankPayment pay, BankTxInput input, CancellationToken ct)
    {
        var nhan = PosBankRules.Account(cfg.BankAccountNo);
        if (nhan.Length == 0 || (PosBankRules.Account(input.SoTaiKhoan) != nhan && PosBankRules.Account(input.TaiKhoanPhu) != nhan))
        {
            (pay.KetQua, pay.NoiDung, pay.GhiChu) = (PosBankResult.KhacTaiKhoan, null, "Không phải tài khoản nhận tiền bán hàng, hoặc là tin gửi thử của SePay.");
            return false;
        }
        var so = PosBankRules.InvoiceNos(input.NoiDung);
        if (so.Count == 0)
        {
            pay.KetQua = PosBankResult.KhongCoMa;
            return false;
        }
        var o = await db.PosOrders.AsNoTracking().Include(x => x.Shop).Where(x => x.TenantId == pay.TenantId && so.Contains(x.SoHoaDon)).OrderBy(x => x.Id).FirstOrDefaultAsync(ct);
        if (o == null)
        {
            (pay.KetQua, pay.GhiChu) = (PosBankResult.KhongThayDon, $"Không có hóa đơn {string.Join(", ", so)}.");
            return false;
        }
        // Hóa đơn thuộc kết nối khác (VD quán có tài khoản riêng) → khoản này để kết nối kia ghi nhận, không tính hai lần.
        var setting = await PosService.SettingAsync(db, pay.TenantId, ct);
        var ketNoi = PosBankRules.ConfigOf(o.Shop, setting);
        if (ketNoi is not (PosSetting or PosShop) || (ketNoi as PosShop)?.Id != pay.ShopId)
        {
            if (ketNoi != null && PosBankRules.Account(ketNoi.BankAccountNo) == nhan)
            {
                (pay.KetQua, pay.GhiChu) = (PosBankResult.KhongCoMa, $"Hóa đơn {o.SoHoaDon} được ghi nhận ở kết nối riêng của {o.Shop?.Ten ?? "quầy"}.");
                return false;
            }
            (pay.KetQua, pay.GhiChu) = (PosBankResult.KhongThayDon, $"Hóa đơn {o.SoHoaDon} của {o.Shop?.Ten ?? "quầy trạm"} dùng tài khoản khác. Kiểm tra lại tài khoản nhận tiền.");
            return false;
        }
        pay.NoiDung = o.SoHoaDon;   // không giữ tên người chuyển
        for (var i = 0; i < 5 && o.GopVaoId is long gop; i++)
            o = await db.PosOrders.AsNoTracking().Include(x => x.Shop).FirstAsync(x => x.Id == gop, ct);
        pay.OrderId = o.Id;
        return Apply(pay, PosBankRules.Match(o, await ReceivedAsync(db, o.Id, pay.Id, ct), pay.SoTien));
    }

    private static bool Apply(PosBankPayment pay, PosBankMatch m)
    {
        (pay.KetQua, pay.GhiChu) = (m.KetQua, Cut(m.GhiChu, 300));
        return m.ThuNgay;
    }

    /// <summary>Tổng tiền đã về của một hóa đơn (kể cả tiền chuyển cho các đơn đã gộp vào nó).</summary>
    public static async Task<decimal> ReceivedAsync(AppDbContext db, long orderId, long truPayId = 0, CancellationToken ct = default) =>
        (await ReceivedAsync(db, [orderId], truPayId, ct)).GetValueOrDefault(orderId);

    public static async Task<Dictionary<long, decimal>> ReceivedAsync(AppDbContext db, IReadOnlyCollection<long> orderIds, long truPayId = 0, CancellationToken ct = default)
    {
        var dich = orderIds.Distinct().ToDictionary(x => x, x => x);
        var lop = dich.Keys.ToList();
        for (var i = 0; i < 5 && lop.Count > 0; i++)   // hóa đơn gộp có thể lại được gộp tiếp
        {
            var gop = await db.PosOrders.AsNoTracking().Where(o => o.GopVaoId != null && lop.Contains(o.GopVaoId.Value)).Select(o => new { o.Id, Dich = o.GopVaoId!.Value }).ToListAsync(ct);
            lop = gop.Where(g => dich.TryAdd(g.Id, dich[g.Dich])).Select(g => g.Id).ToList();
        }
        var ids = dich.Keys.ToList();
        var tien = await db.PosBankPayments.AsNoTracking()
            .Where(p => p.Id != truPayId && p.OrderId != null && ids.Contains(p.OrderId.Value) && (p.KetQua == PosBankResult.DaKhop || p.KetQua == PosBankResult.MotPhan))
            .Select(p => new { Id = p.OrderId!.Value, p.SoTien }).ToListAsync(ct);
        return tien.GroupBy(t => dich[t.Id]).ToDictionary(g => g.Key, g => g.Sum(t => t.SoTien));
    }

    /// <summary>Thu hóa đơn bằng khoản đã lưu. Hóa đơn vừa đổi ở máy khác thì xét lại theo số mới (tối đa 3 lần).</summary>
    private async Task<PosBankPayment> CollectAsync(long payId, CancellationToken ct)
    {
        for (var lan = 0; ; lan++)
        {
            await using var db = _dbf.Create();
            var pay = await db.PosBankPayments.FirstAsync(p => p.Id == payId, ct);
            var o = await db.PosOrders.AsNoTracking().FirstAsync(x => x.Id == pay.OrderId, ct);
            if (lan > 0)
            {
                for (var i = 0; i < 5 && o.GopVaoId is long gop; i++) o = await db.PosOrders.AsNoTracking().FirstAsync(x => x.Id == gop, ct);
                pay.OrderId = o.Id;
                var thu = Apply(pay, PosBankRules.Match(o, await ReceivedAsync(db, o.Id, payId, ct), pay.SoTien));
                await db.SaveChangesAsync(ct);
                if (!thu) return pay;
            }
            if (lan >= 3) return pay;   // nhân viên vẫn thấy "Đã nhận" trên màn hình và bấm thu tay
            try
            {
                // Đơn có nơi giao: chưa chắc món đã mang ra → còn hiện ở màn hình "Đơn theo bàn".
                var r = await _pos.PayAsync(db, o.Id, 0, null, o.SoDienThoai, PosMoneyMethod.ChuyenKhoan, PosBankRules.NguoiThu, ct,
                    tongDaXem: o.TongTien, daMangRa: !PosRules.CoNoiGiao(o));
                if (r.Ok) return pay;
                // Số điện thoại trên đơn bị khóa không được chặn việc ghi nhận tiền đã về.
                if (lan > 0 && o.SoDienThoai != null && (await _pos.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.ChuyenKhoan, PosBankRules.NguoiThu, ct,
                        tongDaXem: o.TongTien, daMangRa: !PosRules.CoNoiGiao(o))).Ok) return pay;
                _log.LogWarning("Tiền đã về nhưng chưa tự thu được hóa đơn {So}: {Loi}", o.SoHoaDon, r.Error);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogError(ex, "Lỗi khi tự thu hóa đơn {So}", o.SoHoaDon);
            }
        }
    }

    /// <summary>Báo chủ trạm khoản phải xử lý (hoàn tiền, tìm đơn). Tiền của quán chủ khác không phải việc của chủ trạm.</summary>
    private async Task NotifyAsync(PosBankPayment pay, CancellationToken ct)
    {
        if (pay.KetQua is not (PosBankResult.KhongThayDon or PosBankResult.DonDaDong)) return;
        await using var db = _dbf.Create();
        if (pay.ShopId is int q && await db.PosShops.AnyAsync(s => s.Id == q && !s.LaCuaChuTram, ct)) return;
        ZaloNotify.Owners(db, pay.TenantId, ZaloKinds.TienBanHang,
            $"⚠️ Tiền bán hàng {PosRules.Money(pay.SoTien)} cần xem lại: {pay.GhiChu}\nXem ở mục Bán hàng → Tiền chuyển khoản.");
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Hóa đơn ghi là khách chuyển khoản mà tiền chưa về đủ — để chủ quán soát. Chỉ tính từ khi kết nối chạy
    /// (<paramref name="tu"/>) và bỏ qua đơn vừa thu.
    /// </summary>
    public static async Task<List<PosMissingTransfer>> MissingAsync(AppDbContext db, int? shopId, DateTime tu, DateTime now, CancellationToken ct = default)
    {
        var den = now.AddMinutes(-PosBankRules.PhutChoTien);
        var setting = await PosService.SettingAsync(db, db.CurrentTenantId ?? 0, ct);
        var don = (await db.PosOrders.AsNoTracking().Include(o => o.Shop)
                .Where(o => o.TrangThai == PosOrderStatus.DaThanhToan && o.ChuyenKhoan > 0 && o.ThanhToanLuc >= tu && o.ThanhToanLuc <= den
                            && (shopId == null ? o.ShopId == null || o.Shop!.LaCuaChuTram : o.ShopId == shopId))
                .OrderByDescending(o => o.ThanhToanLuc).Take(1000).ToListAsync(ct))
            .Where(o => (PosBankRules.ConfigOf(o.Shop, setting) as PosShop)?.Id == shopId).ToList();
        var nhan = await ReceivedAsync(db, don.Select(o => o.Id).ToList(), 0, ct);
        return don.Where(o => nhan.GetValueOrDefault(o.Id) < o.ChuyenKhoan)
            .Select(o => new PosMissingTransfer(o.Id, o.SoHoaDon, o.ThanhToanLuc!.Value, o.ChuyenKhoan, nhan.GetValueOrDefault(o.Id), o.NguoiThu)).ToList();
    }

    private static string? Cut(string? s, int max) => s == null ? null : s.Length > max ? s[..max] : s;
}
