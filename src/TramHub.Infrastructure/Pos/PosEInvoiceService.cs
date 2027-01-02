using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Pos;

/// <summary>
/// Hóa đơn điện tử cho hóa đơn bán hàng: xếp hàng (<see cref="QueueAsync"/>, <see cref="AutoAsync"/>) và xử lý nền (<see cref="ProcessDueAsync"/>).
/// Nguyên tắc chống xuất trùng: ghi "đang gửi" TRƯỚC khi gọi SePay; không có trả lời rõ ràng thì tra theo số hóa đơn, chỉ cho gửi lại
/// khi chắc chắn SePay không có hóa đơn đó.
/// </summary>
public sealed class PosEInvoiceService
{
    private readonly SePayEInvoiceClient _api;
    private readonly ILogger<PosEInvoiceService> _log;

    public PosEInvoiceService(SePayEInvoiceClient api, ILogger<PosEInvoiceService> log)
    {
        _api = api;
        _log = log;
    }

    public static async Task<PosEInvoiceConfig?> ConfigAsync(AppDbContext db, int tenantId, int? shopId, CancellationToken ct = default) =>
        await db.PosEInvoiceConfigs.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.ShopId == shopId, ct);

    /// <summary>Thu tiền xong: người bán bật tự xuất thì xếp hàng, còn <see cref="PosEInvoiceRules.PhutCho"/> phút để sửa.</summary>
    public static async Task AutoAsync(AppDbContext db, PosOrder o, PosShop? shop, CancellationToken ct = default)
    {
        if (o.TongTien <= 0 || o.ThanhToanLuc is not DateTime luc) return;
        var c = await ConfigAsync(db, o.TenantId, PosEInvoiceRules.SellerShopId(shop), ct);
        if (c is not { SanSang: true, TuXuat: true } || await db.PosEInvoices.AnyAsync(h => h.OrderId == o.Id, ct)) return;
        db.PosEInvoices.Add(New(o, c, PosEInvoiceRules.AutoSendAt(luc)));
        await db.SaveChangesAsync(ct);
    }

    private static PosEInvoice New(PosOrder o, PosEInvoiceConfig c, DateTime lanToi) => new()
    {
        TenantId = o.TenantId, StationId = o.StationId, ShopId = c.ShopId, OrderId = o.Id, SoHoaDon = o.SoHoaDon, TongTien = o.TongTien,
        ChayThu = c.ChayThu, TaoLuc = DateTime.Now, LanToi = lanToi,
    };

    /// <summary>Nhân viên bấm xuất / sửa thông tin người mua / gửi lại. Đã gửi SePay rồi thì từ chối.</summary>
    /// <param name="buyer">null = giữ thông tin người mua đang có.</param>
    public static async Task<ServiceResult<PosEInvoice>> QueueAsync(AppDbContext db, long orderId, PosBuyer? buyer, CancellationToken ct = default)
    {
        PosBuyer sach = PosBuyer.KhachLe;
        if (buyer != null && PosEInvoiceRules.Clean(buyer, out sach) is { } sai) return ServiceResult<PosEInvoice>.Fail(sai);
        var o = await db.PosOrders.Include(x => x.Shop).FirstOrDefaultAsync(x => x.Id == orderId, ct);
        if (o == null || o.TrangThai != PosOrderStatus.DaThanhToan) return ServiceResult<PosEInvoice>.Fail("Chỉ xuất hóa đơn điện tử cho hóa đơn đã thu tiền.");
        if (o.TongTien <= 0) return ServiceResult<PosEInvoice>.Fail("Hóa đơn 0 đồng, không cần xuất hóa đơn điện tử.");
        var c = await ConfigAsync(db, o.TenantId, PosEInvoiceRules.SellerShopId(o.Shop), ct);
        if (c is not { SanSang: true }) return ServiceResult<PosEInvoice>.Fail("Chưa kết nối hóa đơn điện tử.");
        var h = await db.PosEInvoices.FirstOrDefaultAsync(x => x.OrderId == orderId, ct);
        var now = DateTime.Now;
        if (h == null) db.PosEInvoices.Add(h = New(o, c, now));
        else if (!PosEInvoiceRules.SuaDuoc(h))
            return ServiceResult<PosEInvoice>.Fail(h.TrangThai == PosEInvoiceStatus.DaXuat ? $"Đã xuất hóa đơn số {h.SoHddt}. Muốn đổi thông tin phải lập hóa đơn thay thế ở SePay."
                : "Hóa đơn đang được phát hành, chưa sửa được.");
        if (buyer != null) (h.NguoiMua, h.TenDonVi, h.MaSoThue, h.DiaChi, h.Email) = (sach.NguoiMua, sach.TenDonVi, sach.MaSoThue, sach.DiaChi, sach.Email);
        (h.TrangThai, h.LanToi, h.SoLanThu, h.Loi, h.ChayThu, h.MaTheoDoi) = (PosEInvoiceStatus.ChoGui, now, 0, null, c.ChayThu, null);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)   // máy khác vừa xếp hàng / tiến trình nền vừa gửi
        {
            db.ChangeTracker.Clear();
            return ServiceResult<PosEInvoice>.Fail("Hóa đơn vừa được xử lý ở máy khác. Tải lại trang để xem.");
        }
        return ServiceResult<PosEInvoice>.Success(h);
    }

    /// <summary>Hóa đơn bán hàng bị hủy: chưa gửi thì bỏ; đã gửi thì trả câu cảnh báo phải điều chỉnh / thay thế.</summary>
    public static async Task<string?> OrderCancelledAsync(AppDbContext db, long orderId, CancellationToken ct = default)
    {
        for (var lan = 0; ; lan++)
        {
            var h = await db.PosEInvoices.FirstOrDefaultAsync(x => x.OrderId == orderId, ct);
            if (h == null || h.TrangThai == PosEInvoiceStatus.DaBo) return null;
            if (!PosEInvoiceRules.SuaDuoc(h))
                return $"Hóa đơn điện tử {(h.SoHddt == null ? "của đơn này" : "số " + h.SoHddt)} đã gửi đi. Báo kế toán lập hóa đơn điều chỉnh hoặc thay thế ở SePay.";
            (h.TrangThai, h.Loi) = (PosEInvoiceStatus.DaBo, "Hóa đơn bán hàng đã hủy.");
            try { await db.SaveChangesAsync(ct); return null; }
            catch (DbUpdateConcurrencyException) when (lan < 3) { db.ChangeTracker.Clear(); }
        }
    }

    /// <summary>Hỏi lại SePay ngay (nút "Kiểm tra lại").</summary>
    public static async Task RecheckAsync(AppDbContext db, long id, CancellationToken ct = default)
    {
        var h = await db.PosEInvoices.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (h == null || h.TrangThai is not (PosEInvoiceStatus.CanKiemTra or PosEInvoiceStatus.DangGui or PosEInvoiceStatus.ChoKetQua)) return;
        h.LanToi = DateTime.Now;
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); }
    }

    /// <summary>Chủ đã hỏi SePay và SePay xác nhận KHÔNG có hóa đơn này → mở lại cho gửi. Chỉ người cấu hình được bấm.</summary>
    public static async Task<bool> AllowResendAsync(AppDbContext db, long id, CancellationToken ct = default)
    {
        var h = await db.PosEInvoices.FirstOrDefaultAsync(x => x.Id == id && x.TrangThai == PosEInvoiceStatus.CanKiemTra, ct);
        if (h == null) return false;
        Fail(h, "SePay xác nhận chưa có hóa đơn này. Bấm gửi lại.");
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return false; }
    }

    /// <summary>Xử lý các hóa đơn tới lượt (<paramref name="db"/> là ngữ cảnh hệ thống). Trả số hóa đơn đã xử lý.</summary>
    public async Task<int> ProcessDueAsync(AppDbContext db, DateTime now, CancellationToken ct)
    {
        // Người bán tắt kết nối: hóa đơn chưa gửi nằm chờ, hóa đơn đã gửi vẫn theo dõi tới cùng.
        var due = await db.PosEInvoices.AsNoTracking()
            .Where(h => h.LanToi <= now && (h.TrangThai == PosEInvoiceStatus.DangGui || h.TrangThai == PosEInvoiceStatus.ChoKetQua || h.TrangThai == PosEInvoiceStatus.CanKiemTra
                || (h.TrangThai == PosEInvoiceStatus.ChoGui && db.PosEInvoiceConfigs.Any(c => c.TenantId == h.TenantId && c.ShopId == h.ShopId && c.DangBat))))
            .OrderBy(h => h.LanToi).Select(h => h.Id).Take(30).ToListAsync(ct);
        foreach (var id in due)
        {
            db.ChangeTracker.Clear();
            var h = await db.PosEInvoices.FirstOrDefaultAsync(x => x.Id == id, ct);
            var c = h == null ? null : await ConfigAsync(db, h.TenantId, h.ShopId, ct);
            if (h == null || c == null) continue;
            try
            {
                await (h.TrangThai switch
                {
                    PosEInvoiceStatus.ChoGui => SendAsync(db, h, c, now, ct),
                    PosEInvoiceStatus.DangGui or PosEInvoiceStatus.CanKiemTra => LookupAsync(h, c, now, ct),
                    PosEInvoiceStatus.ChoKetQua => PollAsync(h, c, now, ct),
                    _ => Task.CompletedTask,
                });
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException) { }   // người dùng vừa sửa / hủy: lượt sau xử lý theo trạng thái mới
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _log.LogError(ex, "Lỗi xử lý hóa đơn điện tử {So}", h.SoHoaDon);
                await db.PosEInvoices.Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.LanToi, now.AddMinutes(10)), ct);
            }
        }
        return due.Count;
    }

    private async Task SendAsync(AppDbContext db, PosEInvoice h, PosEInvoiceConfig c, DateTime now, CancellationToken ct)
    {
        var o = await db.PosOrders.AsNoTracking().Include(x => x.Lines).FirstAsync(x => x.Id == h.OrderId, ct);
        if (o.TrangThai != PosOrderStatus.DaThanhToan)
        {
            (h.TrangThai, h.Loi) = (PosEInvoiceStatus.DaBo, "Hóa đơn bán hàng đã hủy.");
            return;
        }
        if (!c.SanSang) { Fail(h, "Chưa chọn mẫu hóa đơn. Vào Cài đặt chọn lại rồi bấm gửi lại."); return; }
        if (!PosEInvoiceRules.SeriesOfYear(c.KyHieu, now.Year) && await RenewSeriesAsync(c, now, ct) is { } loiKyHieu)
        {
            c.LoiCuoi = loiKyHieu;
            Fail(h, loiKyHieu);
            return;
        }

        Func<int?, int>? thue = null;
        if (c.CoThue)
        {
            var ids = o.Lines.Where(l => l.ProductId != null).Select(l => l.ProductId!.Value).Distinct().ToList();
            var rieng = await db.PosProducts.AsNoTracking().Where(p => ids.Contains(p.Id) && p.ThueSuat != null).ToDictionaryAsync(p => p.Id, p => p.ThueSuat!.Value, ct);
            thue = pid => pid is int i && rieng.TryGetValue(i, out var t) ? t : c.ThueSuat;
        }
        var lines = PosEInvoiceRules.Lines(o, thue);
        (h.TienThue, h.MauSo, h.KyHieu, h.ChayThu) = (lines.Sum(l => l.TienThue), c.MauSo, c.KyHieu, c.ChayThu);
        // Ghi "đang gửi" trước khi gọi: tắt máy / mất mạng giữa chừng thì lần sau tra lại chứ không gửi lại.
        (h.TrangThai, h.GuiLuc, h.LanToi) = (PosEInvoiceStatus.DangGui, now, now.AddMinutes(2));
        h.SoLanThu++;
        await db.SaveChangesAsync(ct);

        var r = await _api.CreateAsync(c, PosEInvoiceRules.Request(c, h, o, lines, now), ct);
        c.LoiCuoi = r.Ok ? null : Cut(r.Loi, 500);
        switch (r.KetQua)
        {
            case EInvoiceOutcome.Ok:
                h.MaTheoDoi = SePayEInvoiceClient.Str(r.Data, "tracking_code");
                if (h.MaTheoDoi != null) h.TrangThai = PosEInvoiceStatus.ChoKetQua;
                (h.Loi, h.LanToi) = (null, now.AddSeconds(10));
                break;
            case EInvoiceOutcome.ChuaGui when h.SoLanThu < PosEInvoiceRules.SoLanThuToiDa:
                (h.TrangThai, h.Loi, h.LanToi) = (PosEInvoiceStatus.ChoGui, r.Loi, now + PosEInvoiceRules.RetryDelay(h.SoLanThu));
                break;
            case EInvoiceOutcome.TuChoi when r.Ma == "EINVOICE_DOCUMENT_EXISTED":
            case EInvoiceOutcome.KhongRo:
                (h.Loi, h.LanToi) = (Cut(r.Loi, 500), now.AddMinutes(1));   // vẫn "đang gửi" → tra theo số hóa đơn
                break;
            default:
                Fail(h, r.Loi);
                break;
        }
    }

    /// <summary>Không rõ lần gửi trước ra sao → tra theo số hóa đơn; quá hạn xử lý của SePay mà vẫn không có thì cho gửi lại.</summary>
    private async Task LookupAsync(PosEInvoice h, PosEInvoiceConfig c, DateTime now, CancellationToken ct)
    {
        var r = await _api.FindAsync(c, h.SoHoaDon, ct);
        if (r.Ok) { Adopt(h, r.Data, now); return; }
        if (h.TrangThai == PosEInvoiceStatus.CanKiemTra)
        {
            h.LanToi = KhongTuXuLy;   // SePay không thấy cũng KHÔNG có nghĩa là chưa lên thuế → chờ người
            return;
        }
        if (r.KetQua == EInvoiceOutcome.KhongCo && now - (h.GuiLuc ?? h.TaoLuc) >= PosEInvoiceRules.HanXuLy)
        {
            Fail(h, "SePay chưa nhận được hóa đơn này. Bấm gửi lại.");
            return;
        }
        h.LanToi = now.AddMinutes(10);
        if (r.KetQua == EInvoiceOutcome.TuChoi) h.Loi = Cut(r.Loi, 500);
    }

    private async Task PollAsync(PosEInvoice h, PosEInvoiceConfig c, DateTime now, CancellationToken ct)
    {
        var daCho = now - (h.GuiLuc ?? h.TaoLuc);
        h.LanToi = now + PosEInvoiceRules.PollDelay(daCho);
        var r = await _api.CheckAsync(c, h.MaTheoDoi!, ct);
        if (r.KetQua == EInvoiceOutcome.KhongCo)
        {
            h.TrangThai = PosEInvoiceStatus.DangGui;   // mã theo dõi không còn → tra theo số hóa đơn
            return;
        }
        if (!r.Ok) return;
        var message = SePayEInvoiceClient.Str(r.Data, "message");
        switch (SePayEInvoiceClient.Str(r.Data, "status"))
        {
            case "Success":
                if (r.Data.TryGetProperty("invoice", out var hd) && hd.ValueKind == System.Text.Json.JsonValueKind.Object) Adopt(h, hd, now);
                else h.TrangThai = PosEInvoiceStatus.DangGui;
                break;
            case "Failed" when PosEInvoiceRules.KhongChac(message):
                NeedsReview(h, Cut($"SePay chưa xác nhận được hóa đơn đã lên cơ quan thuế hay chưa. Liên hệ SePay, đọc mã {h.MaTheoDoi}. Đừng tự xuất lại.", 500));
                break;
            case "Failed":
                // "Failed" chưa chắc là chưa có hóa đơn → tra lại rồi mới cho gửi lại.
                var f = await _api.FindAsync(c, h.SoHoaDon, ct);
                if (f.Ok) Adopt(h, f.Data, now);
                else if (f.KetQua == EInvoiceOutcome.KhongCo) Fail(h, PosEInvoiceRules.ErrorText(null, message));
                break;
            default:
                if (daCho > PosEInvoiceRules.HanXuLy)
                    NeedsReview(h, $"SePay xử lý quá lâu. Liên hệ SePay, đọc mã {h.MaTheoDoi}.");
                break;
        }
    }

    /// <summary>SePay đang có hóa đơn mang số này: đã phát hành thì xong, còn nháp / đã hủy thì cần người xem.</summary>
    private static void Adopt(PosEInvoice h, System.Text.Json.JsonElement d, DateTime now)
    {
        h.SoHddt = Cut(SePayEInvoiceClient.Str(d, "invoice_number"), 30);
        h.KyHieu = Cut(SePayEInvoiceClient.Str(d, "invoice_series"), 20) ?? h.KyHieu;
        h.PdfUrl = SePayEInvoiceClient.Str(d, "pdf_url") is { Length: <= 1000 } u && Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? u : null;
        if (SePayEInvoiceClient.Str(d, "status") == "issued") (h.TrangThai, h.NgayXuat, h.Loi) = (PosEInvoiceStatus.DaXuat, now, null);
        else NeedsReview(h, "SePay đã có hóa đơn này nhưng chưa phát hành (nháp hoặc đã hủy). Mở SePay để xử lý.");
    }

    /// <summary>Sang năm mới: lấy ký hiệu cùng mẫu của năm nay. Trả câu lỗi khi phải chọn tay.</summary>
    private async Task<string?> RenewSeriesAsync(PosEInvoiceConfig c, DateTime now, CancellationToken ct)
    {
        var (tk, loi) = await _api.AccountsAsync(c, ct);
        if (loi != null) return Cut("Cần ký hiệu hóa đơn của năm mới nhưng chưa lấy được. " + loi, 500);
        var mau = tk.Where(t => t.Id == c.TaiKhoanId).SelectMany(t => t.Mau).Select(m => (m.MauSo, m.KyHieu));
        if (PosEInvoiceRules.NextSeries(c.KyHieu!, c.MauSo!, mau, now.Year) is not { } moi)
            return $"Ký hiệu {c.KyHieu} là của năm cũ. Vào Cài đặt hóa đơn điện tử chọn ký hiệu năm {now.Year}, rồi bấm gửi lại.";
        c.KyHieu = moi;
        return null;
    }

    /// <summary>Mốc "không tự xử lý nữa", chỉ chạy lại khi có người bấm Kiểm tra lại.</summary>
    private static readonly DateTime KhongTuXuLy = new(9999, 1, 1);

    private static void NeedsReview(PosEInvoice h, string? loi) => (h.TrangThai, h.Loi, h.LanToi) = (PosEInvoiceStatus.CanKiemTra, loi, KhongTuXuLy);

    private static void Fail(PosEInvoice h, string? loi) => (h.TrangThai, h.Loi) = (PosEInvoiceStatus.Loi, Cut(loi, 500) ?? "Chưa xuất được.");

    private static string? Cut(string? s, int max) => s == null ? null : s.Length > max ? s[..max] : s;
}

/// <summary>Tác vụ nền: gửi hóa đơn điện tử tới lượt và theo dõi kết quả (15 giây / lần, chạy MỘT máy chủ).</summary>
public sealed class PosEInvoiceWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<PosEInvoiceWorker> _log;

    public PosEInvoiceWorker(IServiceScopeFactory scopes, ILogger<PosEInvoiceWorker> log)
    {
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); }
            catch (OperationCanceledException) { return; }
            try
            {
                using var scope = _scopes.CreateScope();
                await using var db = scope.ServiceProvider.GetRequiredService<SystemDbFactory>().Create();
                await scope.ServiceProvider.GetRequiredService<PosEInvoiceService>().ProcessDueAsync(db, DateTime.Now, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { _log.LogError(ex, "Tác vụ hóa đơn điện tử lỗi"); }
        }
    }
}
