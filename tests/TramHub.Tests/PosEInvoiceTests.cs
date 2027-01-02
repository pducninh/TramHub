using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Hóa đơn điện tử: số tiền khớp tuyệt đối, và KHÔNG BAO GIỜ gửi lại khi chưa chắc lần trước thất bại.</summary>
public class PosEInvoiceTests
{
    private const int Chu = 1;

    /// <summary>SePay giả: trả lời theo kịch bản, đếm số lần tạo hóa đơn.</summary>
    private sealed class FakeSePay : HttpMessageHandler, IHttpClientFactory
    {
        public Func<HttpRequestMessage, (int, object)?> Tao = _ => (200, new { success = true, data = new { tracking_code = "trk-1" } });
        public Func<(int, object)> KiemTra = () => (200, new { success = true, data = new { status = "Pending", message = "" } });
        public Func<(int, object)> Tim = () => (404, new { success = false, error = new { code = "NOT_FOUND", message = "x" } });
        public object[] Mau = [new { template_code = "2", invoice_series = $"C{DateTime.Now:yy}TSE", invoice_label = "Bán hàng" }];
        public int SoLanTao, SoLanToken;
        public JsonElement Body;
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var path = r.RequestUri!.AbsolutePath;
            (int, object)? kq;
            if (path == "/v1/token")
            {
                SoLanToken++;
                var ok = Encoding.UTF8.GetString(Convert.FromBase64String(r.Headers.Authorization!.Parameter!)) == "cid:sec";
                kq = ok ? (200, new { success = true, data = new { access_token = "t" + SoLanToken, expires_in = 86400 } }) : (401, new { success = false, error = new { code = "UNAUTHORIZED", message = "x" } });
            }
            else if (path == "/v1/invoices/create")
            {
                SoLanTao++;
                Body = JsonDocument.Parse(await r.Content!.ReadAsStringAsync(ct)).RootElement.Clone();
                kq = Tao(r);
            }
            else if (path.StartsWith("/v1/invoices/create/check/")) kq = KiemTra();
            else if (path == "/v1/provider-accounts") kq = (200, new { data = new { items = new[] { new { id = "acc", provider = "matbao", active = true } } } });
            else if (path.StartsWith("/v1/provider-accounts/")) kq = (200, new { success = true, data = new { templates = Mau } });
            else kq = Tim();
            if (kq is not (var code, var body)) throw new HttpRequestException("mất mạng");
            return new HttpResponseMessage((HttpStatusCode)code) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
        }
    }

    private readonly SystemDbFactory _dbf = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);
    private readonly FakeSePay _sepay = new();
    private readonly EInvoiceSecretProtector _secrets = new(new EphemeralDataProtectionProvider());
    private readonly PosEInvoiceService _hd;
    private readonly PosService _pos;
    private readonly Station _st = new() { TenantId = Chu, MaTram = "T1", TenTram = "Trạm 1" };
    private readonly PosProduct _mon = new() { TenantId = Chu, Ten = "Cà phê", Gia = 20000 };

    public PosEInvoiceTests()
    {
        _hd = new PosEInvoiceService(new SePayEInvoiceClient(_sepay, _secrets, new ConfigurationBuilder().Build()), NullLogger<PosEInvoiceService>.Instance);
        _pos = new PosService(new WalletService(_dbf, TimeProvider.System), NullLogger<PosService>.Instance);
        using var db = _dbf.Create();
        db.Tenants.Add(new Tenant { Id = Chu, Ten = "Chủ A", DangHoatDong = true, EnablePos = true });
        db.AddRange(_st, _mon);
        db.SaveChanges();
    }

    private async Task CauHinhAsync(string mau = "2", bool tuXuat = false, string? kyHieu = null)
    {
        await using var db = _dbf.Create();
        db.PosEInvoiceConfigs.Add(new PosEInvoiceConfig
        {
            TenantId = Chu, ClientId = "cid", SecretMaHoa = _secrets.Protect("sec"), DangBat = true, TuXuat = tuXuat, TaiKhoanId = "acc",
            MauSo = mau, KyHieu = kyHieu ?? $"C{DateTime.Now:yy}TSE",
        });
        await db.SaveChangesAsync();
    }

    private async Task<PosOrder> DonDaThuAsync(int sl = 1)
    {
        await using var db = _dbf.Create();
        var o = (await _pos.CreateAsync(db, _st, null, PosCart.From([new(_mon.Id, sl)]), PosOrderSource.TaiQuay, null, null, null)).Value!;
        var r = await _pos.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.TienMat, "Lan");
        Assert.True(r.Ok, r.Error);
        return r.Value!;
    }

    private async Task<PosEInvoice> GuiAsync(long don)
    {
        await using var db = _dbf.Create();
        var r = await PosEInvoiceService.QueueAsync(db, don, null);
        Assert.True(r.Ok, r.Error);
        return r.Value!;
    }

    private async Task<PosEInvoice> ChayAsync(DateTime? luc = null)
    {
        await using (var db = _dbf.Create()) await _hd.ProcessDueAsync(db, luc ?? DateTime.Now.AddSeconds(5), default);
        await using var xem = _dbf.Create();
        return await xem.PosEInvoices.AsNoTracking().SingleAsync();
    }

    private static object HoaDon(string status) => new { invoice_number = "589", invoice_series = "C26TSE", status, pdf_url = "https://x.vn/a.pdf" };

    // ---------- Số tiền ----------

    [Fact]
    public void Lines_always_add_up_to_what_the_customer_paid()
    {
        var o = new PosOrder { Lines = [new() { ProductId = 1, TenMon = "A", DonGia = 33000, SoLuong = 3 }, new() { ProductId = 2, TenMon = "B", DonGia = 17000, SoLuong = 1 }, new() { ProductId = 3, TenMon = "C", DonGia = 0, SoLuong = 1 }] };
        foreach (var tong in new[] { 116000m, 100000m, 99999m, 127600m, 1m })
        {
            o.TongTien = tong;
            foreach (var thue in new Func<int?, int>?[] { null, _ => 8, p => p == 1 ? 10 : 5, _ => 0, _ => -2 })
            {
                var l = PosEInvoiceRules.Lines(o, thue);
                Assert.Equal(tong, l.Sum(x => x.TruocThue + x.TienThue));
                Assert.All(l, x => Assert.True(x.TienThue >= 0 && x.TienThue == Math.Truncate(x.TienThue)));
            }
        }
        o.TongTien = 116000;
        var g = PosEInvoiceRules.Lines(o, _ => 10)[0];
        Assert.Equal((90000m, 9000m, 30000m), (g.TruocThue, g.TienThue, g.DonGia));
        Assert.Equal(0, PosEInvoiceRules.Lines(o, null).Sum(x => x.TienThue));
    }

    [Theory]
    [InlineData(null, null, null, null, true)]
    [InlineData("0101234567", "Công ty A", "1 Hà Nội", null, true)]
    [InlineData("0101234567-001", "Công ty A", "1 Hà Nội", "ke.toan@a.vn", true)]
    [InlineData("0101234567", "Công ty A", null, null, false)]
    [InlineData("12345", "Công ty A", "1 Hà Nội", null, false)]
    [InlineData(null, "Công ty A", "1 Hà Nội", null, false)]
    [InlineData(null, null, null, "sai", false)]
    public void Buyer_details_are_checked(string? mst, string? ten, string? diaChi, string? email, bool ok) =>
        Assert.Equal(ok, PosEInvoiceRules.Clean(new(null, ten, mst, diaChi, email), out _) == null);

    [Fact]
    public void Auto_send_waits_ten_minutes_but_stays_in_the_day()
    {
        var d = new DateTime(2026, 12, 31);
        Assert.Equal(d.AddHours(9).AddMinutes(10), PosEInvoiceRules.AutoSendAt(d.AddHours(9)));
        Assert.Equal(d.AddHours(23).AddMinutes(50), PosEInvoiceRules.AutoSendAt(d.AddHours(23).AddMinutes(45)));
        Assert.Equal(d.AddHours(23).AddMinutes(55), PosEInvoiceRules.AutoSendAt(d.AddHours(23).AddMinutes(55)));
    }

    [Fact]
    public void New_year_series_keeps_the_same_kind()
    {
        Assert.False(PosEInvoiceRules.SeriesOfYear("C26TSE", 2027));
        Assert.Equal("C27TSE", PosEInvoiceRules.NextSeries("C26TSE", "2", [("1", "C27TSE"), ("2", "C27TAA"), ("2", "C27TSE")], 2027));
        Assert.Null(PosEInvoiceRules.NextSeries("C26TSE", "2", [("2", "C27TAA"), ("2", "C27TBB")], 2027));
        Assert.Null(PosEInvoiceRules.NextSeries("C26TSE", "2", [("2", "C26TSE")], 2027));
    }

    // ---------- Luồng ----------

    [Fact]
    public async Task Paid_order_is_issued_and_tracked()
    {
        await CauHinhAsync("1");
        var o = await DonDaThuAsync(2);
        await GuiAsync(o.Id);
        Assert.Equal(PosEInvoiceStatus.ChoKetQua, (await ChayAsync()).TrangThai);
        Assert.Equal(o.SoHoaDon, _sepay.Body.GetProperty("reference_code").GetString());
        Assert.Equal(40000, _sepay.Body.GetProperty("total_amount").GetInt64());
        Assert.False(_sepay.Body.GetProperty("is_draft").GetBoolean());
        Assert.Equal(8, _sepay.Body.GetProperty("items")[0].GetProperty("tax_rate").GetInt32());
        _sepay.KiemTra = () => (200, new { success = true, data = new { status = "Success", invoice = HoaDon("issued") } });
        var h = await ChayAsync(DateTime.Now.AddMinutes(1));
        Assert.Equal((PosEInvoiceStatus.DaXuat, "589", 2963m), (h.TrangThai, h.SoHddt, h.TienThue));
        await using var db = _dbf.Create();
        Assert.False((await PosEInvoiceService.QueueAsync(db, o.Id, null)).Ok);
        await ChayAsync(DateTime.Now.AddDays(1));
        Assert.Equal((1, 1), (_sepay.SoLanTao, _sepay.SoLanToken));
    }

    [Fact]
    public async Task Sales_template_sends_no_tax_and_product_rate_overrides_default()
    {
        await CauHinhAsync("2");
        await GuiAsync((await DonDaThuAsync()).Id);
        await ChayAsync();
        Assert.False(_sepay.Body.GetProperty("items")[0].TryGetProperty("tax_rate", out _));
        await using var db = _dbf.Create();
        (await db.PosEInvoiceConfigs.SingleAsync()).MauSo = "1";
        (await db.PosProducts.SingleAsync()).ThueSuat = -2;
        db.PosEInvoices.RemoveRange(db.PosEInvoices);
        await db.SaveChangesAsync();
        await GuiAsync((await DonDaThuAsync()).Id);
        await ChayAsync();
        Assert.Equal(-2, _sepay.Body.GetProperty("items")[0].GetProperty("tax_rate").GetInt32());
    }

    [Fact]
    public async Task Lost_answer_is_looked_up_and_never_resent()
    {
        await CauHinhAsync();
        await GuiAsync((await DonDaThuAsync()).Id);
        _sepay.Tao = _ => null;   // gửi đi rồi mất mạng
        Assert.Equal(PosEInvoiceStatus.DangGui, (await ChayAsync()).TrangThai);
        Assert.Equal(PosEInvoiceStatus.DangGui, (await ChayAsync(DateTime.Now.AddMinutes(30))).TrangThai);   // chưa thấy, còn trong hạn xử lý
        Assert.Equal(1, _sepay.SoLanTao);
        _sepay.Tim = () => (200, new { success = true, data = HoaDon("issued") });
        Assert.Equal(PosEInvoiceStatus.DaXuat, (await ChayAsync(DateTime.Now.AddHours(1))).TrangThai);
        Assert.Equal(1, _sepay.SoLanTao);
    }

    [Fact]
    public async Task Lost_answer_can_be_resent_only_after_sepay_gave_up()
    {
        await CauHinhAsync();
        var o = await DonDaThuAsync();
        await GuiAsync(o.Id);
        _sepay.Tao = _ => (502, new { });
        await ChayAsync();
        await using var db = _dbf.Create();
        Assert.False((await PosEInvoiceService.QueueAsync(db, o.Id, null)).Ok);
        Assert.Equal(PosEInvoiceStatus.Loi, (await ChayAsync(DateTime.Now.AddHours(3))).TrangThai);
        await GuiAsync(o.Id);
    }

    [Fact]
    public async Task Existing_document_is_adopted_not_duplicated()
    {
        await CauHinhAsync();
        await GuiAsync((await DonDaThuAsync()).Id);
        _sepay.Tao = _ => (409, new { success = false, error = new { code = "EINVOICE_DOCUMENT_EXISTED", message = "x" } });
        _sepay.Tim = () => (200, new { success = true, data = HoaDon("issued") });
        await ChayAsync();
        Assert.Equal(PosEInvoiceStatus.DaXuat, (await ChayAsync(DateTime.Now.AddMinutes(5))).TrangThai);
    }

    [Fact]
    public async Task Unconfirmed_failure_is_locked_until_a_person_decides()
    {
        await CauHinhAsync();
        var o = await DonDaThuAsync();
        await GuiAsync(o.Id);
        await ChayAsync();
        _sepay.KiemTra = () => (200, new { success = true, data = new { status = "Failed", message = "Hệ thống chưa xác nhận được kết quả phát hành với nhà cung cấp hóa đơn" } });
        var h = await ChayAsync(DateTime.Now.AddMinutes(1));
        Assert.Equal(PosEInvoiceStatus.CanKiemTra, h.TrangThai);
        await using var db = _dbf.Create();
        Assert.False((await PosEInvoiceService.QueueAsync(db, o.Id, null)).Ok);
        await PosEInvoiceService.RecheckAsync(db, h.Id);
        // SePay "không thấy" vẫn không được coi là chưa lên thuế, dù đã qua bao lâu.
        Assert.Equal(PosEInvoiceStatus.CanKiemTra, (await ChayAsync(DateTime.Now.AddDays(2))).TrangThai);
        db.ChangeTracker.Clear();
        Assert.True(await PosEInvoiceService.AllowResendAsync(db, h.Id));
        await GuiAsync(o.Id);
        Assert.Equal(1, _sepay.SoLanTao);
    }

    [Fact]
    public async Task Plain_failure_is_checked_before_resend_is_allowed()
    {
        await CauHinhAsync();
        await GuiAsync((await DonDaThuAsync()).Id);
        await ChayAsync();
        _sepay.KiemTra = () => (200, new { success = true, data = new { status = "Failed", message = "Mã số thuế không tồn tại" } });
        _sepay.Tim = () => (200, new { success = true, data = HoaDon("issued") });
        Assert.Equal(PosEInvoiceStatus.DaXuat, (await ChayAsync(DateTime.Now.AddMinutes(1))).TrangThai);
    }

    [Fact]
    public async Task Rejection_explains_what_to_do_and_can_be_resent()
    {
        await CauHinhAsync();
        var o = await DonDaThuAsync();
        await GuiAsync(o.Id);
        _sepay.Tao = _ => (500, new { success = false, error = new { code = "QUOTA_HAS_BEEN_USERD_UP", message = "x" } });
        var h = await ChayAsync();
        Assert.Equal(PosEInvoiceStatus.Loi, h.TrangThai);
        Assert.Contains("hết số hóa đơn", h.Loi);
        await GuiAsync(o.Id);
    }

    [Fact]
    public async Task Expired_token_is_renewed_once()
    {
        await CauHinhAsync();
        await GuiAsync((await DonDaThuAsync()).Id);
        _sepay.Tao = r => r.Headers.Authorization!.Parameter == "t1" ? (401, new { success = false, error = new { code = "TOKEN_EXPIRED", message = "x" } })
            : (200, new { success = true, data = new { tracking_code = "trk" } });
        Assert.Equal(PosEInvoiceStatus.ChoKetQua, (await ChayAsync()).TrangThai);
        Assert.Equal(2, _sepay.SoLanToken);
    }

    [Fact]
    public async Task Auto_issue_waits_and_cancelling_in_time_drops_it()
    {
        await CauHinhAsync(tuXuat: true);
        var o = await DonDaThuAsync();
        await using var db = _dbf.Create();
        Assert.Equal(PosEInvoiceRules.AutoSendAt(o.ThanhToanLuc!.Value), (await db.PosEInvoices.AsNoTracking().SingleAsync()).LanToi);
        Assert.True((await _pos.CancelAsync(db, o.Id, "Thu nhầm", new PosActor("Lan"))).Ok);
        Assert.Equal(PosEInvoiceStatus.DaBo, (await ChayAsync(DateTime.Now.AddHours(1))).TrangThai);
        Assert.Equal(0, _sepay.SoLanTao);
    }

    [Fact]
    public async Task Cancelling_after_issue_warns_and_keeps_the_invoice()
    {
        await CauHinhAsync();
        var o = await DonDaThuAsync();
        await GuiAsync(o.Id);
        await ChayAsync();
        await using var db = _dbf.Create();
        Assert.True((await _pos.CancelAsync(db, o.Id, "Khách trả", new PosActor("Lan"))).Ok);
        Assert.Contains("điều chỉnh", await PosEInvoiceService.OrderCancelledAsync(db, o.Id));
        var h = await db.PosEInvoices.Include(x => x.Order).SingleAsync();
        Assert.Equal(PosEInvoiceStatus.ChoKetQua, h.TrangThai);
        Assert.True(PosEInvoiceRules.HuySauKhiXuat(h, h.Order));
    }

    [Fact]
    public async Task Old_year_series_is_renewed_or_stops_with_a_clear_message()
    {
        await CauHinhAsync(kyHieu: "C20TSE");
        var o = await DonDaThuAsync();
        await GuiAsync(o.Id);
        await ChayAsync();
        Assert.Equal($"C{DateTime.Now:yy}TSE", _sepay.Body.GetProperty("invoice_series").GetString());
        await using var db = _dbf.Create();
        (await db.PosEInvoiceConfigs.SingleAsync()).KyHieu = "C20TSE";
        db.PosEInvoices.RemoveRange(db.PosEInvoices);
        await db.SaveChangesAsync();
        _sepay.Mau = [new { template_code = "2", invoice_series = "C20TSE", invoice_label = "cũ" }];
        await GuiAsync(o.Id);
        Assert.Contains("năm cũ", (await ChayAsync()).Loi);
        Assert.Equal(1, _sepay.SoLanTao);
    }

    [Fact]
    public async Task Unpaid_or_unconfigured_order_is_refused()
    {
        var o = await DonDaThuAsync();
        await using var db = _dbf.Create();
        Assert.False((await PosEInvoiceService.QueueAsync(db, o.Id, null)).Ok);
        await CauHinhAsync();
        var cho = (await _pos.CreateAsync(db, _st, null, PosCart.From([new(_mon.Id, 1)]), PosOrderSource.TaiQuay, null, null, null)).Value!;
        Assert.False((await PosEInvoiceService.QueueAsync(db, cho.Id, null)).Ok);
    }

    [Fact]
    public void Other_owners_shop_issues_in_its_own_name()
    {
        Assert.Null(PosEInvoiceRules.SellerShopId(null));
        Assert.Null(PosEInvoiceRules.SellerShopId(new PosShop { Id = 5, LaCuaChuTram = true }));
        Assert.Equal(5, PosEInvoiceRules.SellerShopId(new PosShop { Id = 5 }));
    }
}
