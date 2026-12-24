using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Ai;
using TramHub.Infrastructure.Shared.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace TramHub.Tests;

/// <summary>Mở tạm gói theo ảnh chuyển khoản: quy tắc thuần + luồng BillingService / PaymentProofService.</summary>
public class PaymentProofTests : IDisposable
{
    private const string TaiKhoan = "0123456789";
    private readonly SystemDbFactory _dbf;
    // 10/3/2027 là thứ Tư.
    private readonly TestClock _clock = new() { UtcNow = new DateTimeOffset(2027, 3, 10, 3, 0, 0, TimeSpan.Zero) };
    private readonly BillingService _billing;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "th-proof-" + Guid.NewGuid().ToString("N"));
    private DateTime Today => _clock.GetLocalNow().Date;

    public PaymentProofTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbf = new SystemDbFactory(options);
        _billing = new BillingService([], _clock);
        using var db = _dbf.Create();
        _billing.EnsureSeedAsync(db).GetAwaiter().GetResult();
        var s = db.BillingSettings.First();
        s.NganHangBin = "970422";
        s.SoTaiKhoan = TaiKhoan;
        s.TenTaiKhoan = "CONG TY";
        db.SaveChanges();
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // ------------------------------------------------------------------ quy tắc thuần

    [Fact]
    public void Provision_ends_after_three_working_days()
    {
        Assert.Equal(new DateTime(2027, 3, 15), PaymentProofRules.HanMoTam(new DateTime(2027, 3, 10, 14, 0, 0))); // T4 → T5, T6, T2
        Assert.Equal(new DateTime(2027, 3, 17), PaymentProofRules.HanMoTam(new DateTime(2027, 3, 13)));           // T7 → T2, T3, T4
        Assert.Equal(new DateTime(2027, 3, 11), PaymentProofRules.HanMoTam(new DateTime(2027, 3, 8)));            // T2 → T3, T4, T5
    }

    [Theory]
    [InlineData("0123456789", true)]
    [InlineData("012****789", true)]
    [InlineData("******6789", true)]
    [InlineData("0123 456 789", true)]
    [InlineData("0123456780", false)]
    [InlineData("*********9", false)]   // hiện quá ít chữ số
    [InlineData("123456789", false)]    // sai độ dài
    [InlineData(null, false)]
    public void Account_match_allows_masked_digits(string? read, bool ok) =>
        Assert.Equal(ok, PaymentProofRules.AccountMatches(read, TaiKhoan));

    [Fact]
    public void Check_requires_amount_code_account_and_success()
    {
        var inv = new Invoice { Id = 7, Ma = "TH000007", TongTien = 1_000_000 };
        var s = new BillingSettings { SoTaiKhoan = TaiKhoan, TienThieuChoPhep = 10_000 };
        Assert.Empty(PaymentProofRules.Check(new(true, true, 995_000, "CK TH000007 thanh toan", "012****789", null), inv, s));
        Assert.Single(PaymentProofRules.Check(new(true, true, 900_000, "TH000007", TaiKhoan, null), inv, s));
        Assert.Single(PaymentProofRules.Check(new(true, true, 1_000_000, "TH000008", TaiKhoan, null), inv, s));
        Assert.Single(PaymentProofRules.Check(new(true, true, 1_000_000, "TH000007", "999999999", null), inv, s));
        Assert.Single(PaymentProofRules.Check(new(true, false, 1_000_000, "TH000007", TaiKhoan, null), inv, s));
        Assert.Single(PaymentProofRules.Check(new(false, true, 1_000_000, "TH000007", TaiKhoan, null), inv, s));
        Assert.Single(PaymentProofRules.Check(null, inv, s));
    }

    [Fact]
    public void Prompt_parses_structured_json()
    {
        var d = PaymentProofPrompt.Parse("```json\n{\"la_chuyen_khoan\":true,\"thanh_cong\":true,\"so_tien\":\"1.234.000\",\"noi_dung\":\"TH000001\",\"so_tai_khoan_nhan\":\"0123\",\"ma_giao_dich\":null}\n```");
        Assert.NotNull(d);
        Assert.Equal(1_234_000m, d!.SoTien);
        Assert.Null(d.MaGiaoDich);
        Assert.Null(PaymentProofPrompt.Parse("không phải json"));
    }

    [Fact]
    public void Provisional_access_lifts_expired_states_only_until_end_day()
    {
        var today = new DateTime(2027, 3, 10);
        var a = SubscriptionRules.Evaluate(today.AddDays(-30), false, today, today.AddDays(2));
        Assert.Equal(TenantLifecycle.HoatDong, a.TrangThai);
        Assert.True(a.ChoGhi && a.ChoDichVu && a.HienCongKhai && a.LaTamKichHoat);
        Assert.False(SubscriptionRules.NenNhac(a));
        Assert.Contains("MỞ TẠM", SubscriptionRules.Describe(a));

        var suspended = SubscriptionRules.Evaluate(today.AddDays(-200), false, today, today);
        Assert.True(suspended.ChoNhanPhieu); // còn hạn mở tạm hôm nay

        var over = SubscriptionRules.Evaluate(today.AddDays(-30), false, today, today.AddDays(-1));
        Assert.Equal(TenantLifecycle.ChiXem, over.TrangThai);
        Assert.False(over.LaTamKichHoat);

        var active = SubscriptionRules.Evaluate(today.AddDays(20), false, today, today.AddDays(2));
        Assert.False(active.LaTamKichHoat); // còn hạn thật thì không cần mở tạm
    }

    // ------------------------------------------------------------------ luồng

    private async Task<(int tenantId, Invoice inv)> ExpiredTenantWithInvoiceAsync()
    {
        await using var db = _dbf.Create();
        var t = new Tenant { Ten = "Trạm " + Guid.NewGuid().ToString("N")[..6], HetHan = Today.AddDays(-30) };
        db.Tenants.Add(t);
        await db.SaveChangesAsync();
        db.Stations.Add(new Station { TenantId = t.Id, MaTram = "C." + Guid.NewGuid().ToString("N")[..8], TenTram = "Trạm" });
        await db.SaveChangesAsync();
        var plan = await db.Plans.AsNoTracking().FirstAsync(p => p.Ma == PlanCodes.CoBan);
        var inv = await _billing.CreateInvoiceAsync(db, t.Id, plan.Id, 1, "chu");
        Assert.True(inv.Ok, inv.Error);
        return (t.Id, inv.Value!);
    }

    private PaymentProofService Service(PaymentProofData? read) =>
        new(_billing, new FakeAi(read), new StorageOptions { Root = _root }, NullLogger<PaymentProofService>.Instance);

    private static MemoryStream Png(byte shade)
    {
        using var bmp = new SKBitmap(60, 80);
        bmp.Erase(new SKColor(shade, 100, 100));
        using var img = SKImage.FromBitmap(bmp);
        return new MemoryStream(img.Encode(SKEncodedImageFormat.Png, 100).ToArray());
    }

    [Fact]
    public async Task Matching_screenshot_opens_provisionally_and_payment_closes_it()
    {
        var (tid, inv) = await ExpiredTenantWithInvoiceAsync();
        var svc = Service(new(true, true, inv.TongTien, "chuyen tien " + inv.Ma, TaiKhoan, "FT123"));
        await using var db = _dbf.Create();

        var r = await svc.SubmitAsync(db, inv.Id, Png(1), "chu");
        Assert.True(r.Ok, r.Error);
        Assert.True(r.Value!.MoTam);
        var t = await db.Tenants.AsNoTracking().FirstAsync(x => x.Id == tid);
        Assert.Equal(new DateTime(2027, 3, 15), t.TamKichHoatDen);
        Assert.Equal(Today.AddDays(-30), t.HetHan); // hạn thật KHÔNG đổi
        Assert.Equal(TenantLifecycle.HoatDong, SubscriptionRules.Evaluate(t, _clock.GetLocalNow().DateTime).TrangThai);
        Assert.True(File.Exists(Path.Combine(_root, r.Value.Proof.AnhPath)));
        Assert.Contains(await db.SubscriptionHistories.Where(h => h.TenantId == tid).Select(h => h.Loai).ToListAsync(), l => l == SubscriptionChange.MoTam);

        // Đang mở tạm thì không gửi thêm; cùng ảnh cũng bị chặn.
        Assert.False((await svc.SubmitAsync(db, inv.Id, Png(2), "chu")).Ok);

        // Tiền về thật → ảnh chuyển "Đã xác nhận", bỏ mở tạm, hạn thật thay thế.
        Assert.True((await _billing.RecordPaymentAsync(db, inv.Id, inv.TongTien, PaymentSource.NganHang, "GD1", inv.Ma, "ngan-hang")).Ok);
        var p = await db.PaymentProofs.AsNoTracking().SingleAsync();
        Assert.Equal(PaymentProofStatus.DaXacNhan, p.TrangThai);
        t = await db.Tenants.AsNoTracking().FirstAsync(x => x.Id == tid);
        Assert.Null(t.TamKichHoatDen);
        Assert.True(t.HetHan >= Today);
    }

    [Fact]
    public async Task Same_image_cannot_be_reused()
    {
        var (_, inv) = await ExpiredTenantWithInvoiceAsync();
        var svc = Service(null);
        await using var db = _dbf.Create();
        Assert.True((await svc.SubmitAsync(db, inv.Id, Png(9), "chu")).Ok);
        var again = await svc.SubmitAsync(db, inv.Id, Png(9), "chu");
        Assert.False(again.Ok);
        Assert.Contains("đã được gửi", again.Error);
    }

    [Fact]
    public async Task Mismatch_waits_for_admin_without_opening()
    {
        var (tid, inv) = await ExpiredTenantWithInvoiceAsync();
        var svc = Service(new(true, true, 10_000, inv.Ma, TaiKhoan, null));
        await using var db = _dbf.Create();
        var r = await svc.SubmitAsync(db, inv.Id, Png(3), "chu");
        Assert.True(r.Ok);
        Assert.False(r.Value!.MoTam);
        Assert.Equal(PaymentProofStatus.ChoXuLy, r.Value.Proof.TrangThai);
        Assert.Null((await db.Tenants.AsNoTracking().FirstAsync(x => x.Id == tid)).TamKichHoatDen);
    }

    [Fact]
    public async Task Fraud_rejection_closes_provision_and_blocks_future()
    {
        var (tid, inv) = await ExpiredTenantWithInvoiceAsync();
        var svc = Service(new(true, true, inv.TongTien, inv.Ma, TaiKhoan, null));
        await using var db = _dbf.Create();
        var r = await svc.SubmitAsync(db, inv.Id, Png(4), "chu");
        Assert.True(r.Value!.MoTam);

        Assert.False((await _billing.RejectProofAsync(db, r.Value.Proof.Id, " ", true, "admin")).Ok); // phải có lý do
        Assert.True((await _billing.RejectProofAsync(db, r.Value.Proof.Id, "Không thấy tiền", true, "admin")).Ok);
        Assert.Null((await db.Tenants.AsNoTracking().FirstAsync(x => x.Id == tid)).TamKichHoatDen);

        // Ảnh khớp mới vẫn KHÔNG tự mở tạm.
        var again = await svc.SubmitAsync(db, inv.Id, Png(5), "chu");
        Assert.True(again.Ok);
        Assert.False(again.Value!.MoTam);
        Assert.Contains("không hợp lệ", again.Value.Proof.KetQuaKiem);
    }

    [Fact]
    public async Task Provision_expires_after_end_day_and_cancel_clears()
    {
        var (tid, inv) = await ExpiredTenantWithInvoiceAsync();
        var svc = Service(new(true, true, inv.TongTien, inv.Ma, TaiKhoan, null));
        await using (var db = _dbf.Create())
            Assert.True((await svc.SubmitAsync(db, inv.Id, Png(6), "chu")).Value!.MoTam);

        await using (var db = _dbf.Create())
            Assert.Empty(await _billing.ExpireProofsAsync(db)); // chưa quá hạn

        _clock.UtcNow = _clock.UtcNow.AddDays(6); // 16/3 — sau ngày cuối 15/3
        await using (var db = _dbf.Create())
        {
            var expired = await _billing.ExpireProofsAsync(db);
            Assert.Single(expired);
            var t = await db.Tenants.AsNoTracking().FirstAsync(x => x.Id == tid);
            Assert.Null(t.TamKichHoatDen);
            Assert.Equal(TenantLifecycle.ChiXem, SubscriptionRules.Evaluate(t, _clock.GetLocalNow().DateTime).TrangThai);
            // Lần mở tạm trước không thành → không tự mở tạm lại.
            Assert.NotNull(await _billing.ProvisionBlockedAsync(db, inv));
        }
    }

    [Fact]
    public async Task Cancelling_invoice_ends_provision()
    {
        var (tid, inv) = await ExpiredTenantWithInvoiceAsync();
        var svc = Service(new(true, true, inv.TongTien, inv.Ma, TaiKhoan, null));
        await using var db = _dbf.Create();
        Assert.True((await svc.SubmitAsync(db, inv.Id, Png(7), "chu")).Value!.MoTam);
        Assert.True((await _billing.CancelInvoiceAsync(db, inv.Id, "chu", null)).Ok);
        Assert.Null((await db.Tenants.AsNoTracking().FirstAsync(x => x.Id == tid)).TamKichHoatDen);
        Assert.Equal(PaymentProofStatus.TuChoi, (await db.PaymentProofs.AsNoTracking().SingleAsync()).TrangThai);
    }

    private sealed class FakeAi(PaymentProofData? read) : IAiVisionGateway
    {
        public Task<AiVisionResult> ExtractAsync(AiVisionTask task, byte[] image, string mime, Func<string, bool> accept, CancellationToken ct = default)
        {
            if (read == null) return Task.FromResult(new AiVisionResult { Success = false });
            var json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["la_chuyen_khoan"] = read.LaChuyenKhoan, ["thanh_cong"] = read.ThanhCong, ["so_tien"] = read.SoTien,
                ["noi_dung"] = read.NoiDung, ["so_tai_khoan_nhan"] = read.SoTaiKhoanNhan, ["ma_giao_dich"] = read.MaGiaoDich,
            });
            return Task.FromResult(new AiVisionResult { Success = accept(json), Json = json, Provider = "fake", Model = "m" });
        }
    }
}
