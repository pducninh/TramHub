using System.Text.Json;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Notifications;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Infrastructure.Shared.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TramHub.Tests;

/// <summary>Quy tắc thuần GĐ 5B: mã giảm giá, email, đọc webhook SePay.</summary>
public class SelfServiceRulesTests
{
    [Theory]
    [InlineData(" khai truong ", "KHAITRUONG")]
    [InlineData("tet-2027", "TET-2027")]
    [InlineData("ab", null)]
    [InlineData("mã!", null)]
    [InlineData(null, null)]
    public void Coupon_codes_are_normalized(string? input, string? expected) =>
        Assert.Equal(expected, CouponRules.Normalize(input));

    [Fact]
    public void Coupon_problems_cover_disabled_expired_used_up_and_first_time_only()
    {
        var today = new DateTime(2027, 1, 10);
        Assert.NotNull(CouponRules.Problem(null, today, false));
        Assert.NotNull(CouponRules.Problem(new Coupon { DangBat = false }, today, false));
        Assert.NotNull(CouponRules.Problem(new Coupon { HetHan = today.AddDays(-1) }, today, false));
        Assert.Null(CouponRules.Problem(new Coupon { HetHan = today }, today, false)); // còn dùng được trọn ngày cuối
        Assert.NotNull(CouponRules.Problem(new Coupon { SoLanToiDa = 2, DaDung = 2 }, today, false));
        Assert.NotNull(CouponRules.Problem(new Coupon { ChiLanDau = true }, today, daTungTraPhi: true));
        Assert.Null(CouponRules.Problem(new Coupon { ChiLanDau = true }, today, daTungTraPhi: false));
    }

    [Fact]
    public void Coupon_discount_rounds_to_thousand_and_never_exceeds_amount()
    {
        Assert.Equal(60_000m, CouponRules.Discount(new Coupon { PhanTramGiam = 15 }, 399_000)); // 59.850 → 60.000
        Assert.Equal(100_000m, CouponRules.Discount(new Coupon { SoTienGiam = 100_000 }, 399_000));
        Assert.Equal(50_000m, CouponRules.Discount(new Coupon { SoTienGiam = 100_000 }, 50_000));
        Assert.Equal(0m, CouponRules.Discount(new Coupon { PhanTramGiam = 10 }, 0));
    }

    [Fact]
    public void Email_layout_encodes_text_and_retry_backs_off()
    {
        var html = EmailRules.Layout("TramHub", "Chào <b>", new[] { "A & B\nC" }, "Mở", "https://x.vn/a?b=1&c=2");
        Assert.Contains("Chào &lt;b&gt;", html);
        Assert.Contains("A &amp; B<br>C", html);
        Assert.Contains("href=\"https://x.vn/a?b=1&amp;c=2\"", html);
        var now = new DateTime(2027, 1, 1, 8, 0, 0);
        Assert.Equal(now.AddMinutes(5), EmailRules.NextTry(now, 1));
        Assert.Equal(now.AddMinutes(45), EmailRules.NextTry(now, 3));
        Assert.True(EmailRules.IsValidAddress("a@b.vn"));
        Assert.False(EmailRules.IsValidAddress("a@b"));
    }

    [Fact]
    public void SePay_payload_is_parsed_and_code_is_appended_to_content()
    {
        using var doc = JsonDocument.Parse("""
            {"id":92704,"gateway":"MBBank","transactionDate":"2027-01-05 14:02:37","accountNumber":"0123456789",
             "code":"TH000012","content":"NGUYEN VAN A chuyen tien","transferType":"in","transferAmount":399000,
             "referenceCode":"FT27005","description":""}
            """);
        var x = BankReconciler.ParseSePay(doc.RootElement, "SePay")!;
        Assert.Equal("92704", x.MaNguon);
        Assert.True(x.LaTienVao);
        Assert.Equal(399_000m, x.SoTien);
        Assert.Equal(new DateTime(2027, 1, 5, 14, 2, 37), x.ThoiGian);
        Assert.Equal("TH000012", BillingRules.ExtractInvoiceCode(x.NoiDung));

        using var bad = JsonDocument.Parse("""{"transferAmount":1}""");
        Assert.Null(BankReconciler.ParseSePay(bad.RootElement, "SePay"));
    }
}

/// <summary>Dịch vụ GĐ 5B: mã giảm giá, thưởng giới thiệu, tự đối soát ngân hàng, giới hạn gói, email nhắc gia hạn.</summary>
public class SelfServiceTests
{
    private readonly SystemDbFactory _dbf;
    private readonly TestClock _clock = new() { UtcNow = new DateTimeOffset(2027, 3, 10, 3, 0, 0, TimeSpan.Zero) };
    private readonly BillingService _billing;
    private DateTime Today => _clock.GetLocalNow().Date;

    public SelfServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbf = new SystemDbFactory(options);
        _billing = new BillingService([], _clock);
        using var db = _dbf.Create();
        _billing.EnsureSeedAsync(db).GetAwaiter().GetResult();
    }

    private async Task<int> NewTenantAsync(int stations = 1, Action<Tenant>? setup = null)
    {
        await using var db = _dbf.Create();
        var t = new Tenant { Ten = "Trạm " + Guid.NewGuid().ToString("N")[..6], Slug = "t" + Guid.NewGuid().ToString("N")[..8] };
        setup?.Invoke(t);
        db.Tenants.Add(t);
        await db.SaveChangesAsync();
        for (var i = 0; i < stations; i++)
            db.Stations.Add(new Station { TenantId = t.Id, MaTram = "C." + Guid.NewGuid().ToString("N")[..8], TenTram = "Trạm " + i });
        await db.SaveChangesAsync();
        return t.Id;
    }

    private async Task<int> PlanIdAsync(string ma)
    {
        await using var db = _dbf.Create();
        return await db.Plans.Where(p => p.Ma == ma).Select(p => p.Id).FirstAsync();
    }

    private async Task<Tenant> TenantAsync(int id)
    {
        await using var db = _dbf.Create();
        return await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == id);
    }

    private async Task StartTrialAsync(int id)
    {
        await using var db = _dbf.Create();
        var t = await db.Tenants.FirstAsync(x => x.Id == id);
        Assert.True((await _billing.StartTrialAsync(db, t, "test")).Ok);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Coupon_lowers_invoice_and_counts_only_when_paid()
    {
        await using (var db = _dbf.Create())
        {
            db.Coupons.Add(new Coupon { Ma = "KHAITRUONG", PhanTramGiam = 20, SoLanToiDa = 1, ChiLanDau = true });
            await db.SaveChangesAsync();
        }
        var id = await NewTenantAsync();
        var pro = await PlanIdAsync(PlanCodes.ChuyenNghiep);

        Invoice inv;
        await using (var db = _dbf.Create())
        {
            var bad = await _billing.CreateInvoiceAsync(db, id, pro, 1, "chu", maGiamGia: "SAIMA");
            Assert.False(bad.Ok);
            var r = await _billing.CreateInvoiceAsync(db, id, pro, 1, "chu", maGiamGia: " khaitruong ");
            Assert.True(r.Ok, r.Error);
            inv = r.Value!;
            Assert.Equal("KHAITRUONG", inv.MaGiamGia);
            Assert.Equal(80_000m, inv.TienGiamMa);           // 20% × 399.000 → 79.800 → 80.000
            Assert.Equal(319_000m, inv.TongTien);
            Assert.Equal(0, (await db.Coupons.FirstAsync()).DaDung);
        }
        await using (var db = _dbf.Create())
        {
            Assert.True((await _billing.RecordPaymentAsync(db, inv.Id, 319_000, PaymentSource.XacNhanTay, "GD1", null, "admin")).Ok);
            Assert.Equal(1, (await db.Coupons.FirstAsync()).DaDung);
            // Hết lượt + chỉ lần đầu → không dùng lại được.
            Assert.False((await _billing.CreateInvoiceAsync(db, id, pro, 1, "chu", maGiamGia: "KHAITRUONG")).Ok);
        }
    }

    [Fact]
    public async Task Referral_rewards_both_sides_once_on_first_payment()
    {
        var referrer = await NewTenantAsync(setup: t => t.HetHan = new DateTime(2027, 6, 30));
        var referred = await NewTenantAsync(setup: t => t.GioiThieuBoiId = referrer);
        await StartTrialAsync(referred);
        var coBan = await PlanIdAsync(PlanCodes.CoBan);

        BillingService.PaymentOutcome o;
        await using (var db = _dbf.Create())
        {
            var inv = (await _billing.CreateInvoiceAsync(db, referred, coBan, 1, "chu")).Value!;
            o = (await _billing.RecordPaymentAsync(db, inv.Id, inv.TongTien, PaymentSource.XacNhanTay, "GD-REF", null, "admin")).Value!;
        }
        Assert.Equal(referrer, o.NguoiGioiThieu!.Id);
        Assert.Equal(30, o.NgayThuong);
        Assert.Equal(new DateTime(2027, 7, 30), (await TenantAsync(referrer)).HetHan);
        // Dùng thử đến 08/04 + 1 tháng = 08/05, + 30 ngày thưởng = 07/06.
        Assert.Equal(new DateTime(2027, 6, 7), (await TenantAsync(referred)).HetHan);

        await using (var db = _dbf.Create())
        {
            var inv2 = (await _billing.CreateInvoiceAsync(db, referred, coBan, 1, "chu")).Value!;
            var o2 = (await _billing.RecordPaymentAsync(db, inv2.Id, inv2.TongTien, PaymentSource.XacNhanTay, "GD-REF2", null, "admin")).Value!;
            Assert.Null(o2.NguoiGioiThieu); // chỉ thưởng lần đầu
            Assert.Equal(2, await db.SubscriptionHistories.CountAsync(h => h.Loai == SubscriptionChange.ThuongGioiThieu));
        }
    }

    [Fact]
    public async Task Bank_webhook_records_matching_invoice_and_ignores_repeats_and_strangers()
    {
        var id = await NewTenantAsync();
        await StartTrialAsync(id);
        var coBan = await PlanIdAsync(PlanCodes.CoBan);
        Invoice inv;
        await using (var db = _dbf.Create())
        {
            var s = await db.BillingSettings.FirstAsync();
            s.SoTaiKhoan = "0123456789";
            await db.SaveChangesAsync();
            inv = (await _billing.CreateInvoiceAsync(db, id, coBan, 1, "chu")).Value!;
        }
        var reconciler = new BankReconciler(_billing, _clock);
        BankTxInput Tx(string ma, string noiDung, decimal tien, string tk = "0123456789", bool vao = true) =>
            new("SePay", ma, vao, tien, noiDung, tk, null, Today);

        await using (var db = _dbf.Create())
        {
            var ok = await reconciler.ProcessAsync(db, Tx("1", $"MBVCB.123.{inv.Ma[..2]} {inv.Ma[2..]}.CT", inv.TongTien));
            Assert.Equal(BankTxResult.DaGhiNhan, ok.Transaction.KetQua);
            Assert.True(ok.Payment!.VuaKichHoat);
        }
        await using (var db = _dbf.Create())
        {
            Assert.Equal(BankTxResult.Trung, (await reconciler.ProcessAsync(db, Tx("1", inv.Ma!, inv.TongTien))).Transaction.KetQua);
            Assert.Equal(BankTxResult.HoaDonKhongCho, (await reconciler.ProcessAsync(db, Tx("2", inv.Ma!, 1000))).Transaction.KetQua);
            Assert.Equal(BankTxResult.KhongThayMa, (await reconciler.ProcessAsync(db, Tx("3", "tien an trua", 50_000))).Transaction.KetQua);
            Assert.Equal(BankTxResult.KhongThayHoaDon, (await reconciler.ProcessAsync(db, Tx("4", "TH999999", 50_000))).Transaction.KetQua);
            Assert.Equal(BankTxResult.BoQua, (await reconciler.ProcessAsync(db, Tx("5", inv.Ma!, 50_000, tk: "999"))).Transaction.KetQua);
            Assert.Equal(BankTxResult.BoQua, (await reconciler.ProcessAsync(db, Tx("6", inv.Ma!, 50_000, vao: false))).Transaction.KetQua);

            Assert.Equal(1, await db.Payments.CountAsync());
            Assert.Equal(6, await db.BankTransactions.CountAsync()); // mọi giao dịch đều lưu, lần lặp thì không
            Assert.False((await db.Tenants.FirstAsync(t => t.Id == id)).LaDungThu);
        }
    }

    [Fact]
    public async Task Trial_allows_one_station_and_paid_plan_limits_staff_per_station()
    {
        var id = await NewTenantAsync(stations: 1);
        await StartTrialAsync(id);
        await using var db = _dbf.Create();
        Assert.NotNull(await PlanLimits.CanAddStationAsync(db, id)); // dùng thử: tối đa 1 trạm

        var t = await db.Tenants.FirstAsync(x => x.Id == id);
        t.PlanId = await PlanIdAsync(PlanCodes.CoBan); // 3 nhân viên / trạm, không giới hạn trạm
        await db.SaveChangesAsync();
        Assert.Null(await PlanLimits.CanAddStationAsync(db, id));

        db.Roles.Add(new Microsoft.AspNetCore.Identity.IdentityRole(Roles.NhanVien) { Id = "r-nv", NormalizedName = "NHANVIEN" });
        for (var i = 0; i < 3; i++)
        {
            db.Users.Add(new ApplicationUser { Id = "u" + i, UserName = "09000000" + i, HoTen = "NV", TenantId = id, DangHoatDong = true });
            db.UserRoles.Add(new() { UserId = "u" + i, RoleId = "r-nv" });
        }
        db.Users.Add(new ApplicationUser { Id = "u-khoa", UserName = "0900000099", HoTen = "Đã khóa", TenantId = id, DangHoatDong = false });
        db.UserRoles.Add(new() { UserId = "u-khoa", RoleId = "r-nv" });
        await db.SaveChangesAsync();

        Assert.Equal(3, await PlanLimits.StaffAsync(db, id)); // tài khoản khóa không tính
        Assert.NotNull(await PlanLimits.CanAddStaffAsync(db, id));
        db.Stations.Add(new Station { TenantId = id, MaTram = "C.THEM", TenTram = "Thêm" });
        await db.SaveChangesAsync();
        Assert.Null(await PlanLimits.CanAddStaffAsync(db, id)); // 2 trạm → 6 nhân viên
    }

    [Fact]
    public async Task Ai_quota_counts_ai_read_claims_in_current_month()
    {
        var id = await NewTenantAsync(stations: 1);
        await StartTrialAsync(id); // dùng thử: 200 lượt / trạm / tháng
        var now = _clock.GetLocalNow().DateTime;
        await using var db = _dbf.Create();
        var st = await db.Stations.FirstAsync(s => s.TenantId == id);
        for (var i = 0; i < 200; i++)
            db.PointClaims.Add(new PointClaim
            {
                TenantId = id, StationId = st.Id, CustomerId = 1, MaPhien = "P" + i, AnhPath = "x", AnhSha256 = "s" + i,
                AiNhaCungCap = i < 199 ? "Gemini" : null, NgayGui = now,
            });
        db.PointClaims.Add(new PointClaim { TenantId = id, StationId = st.Id, CustomerId = 1, MaPhien = "OLD", AnhPath = "x", AnhSha256 = "old", AiNhaCungCap = "Gemini", NgayGui = now.AddMonths(-1) });
        await db.SaveChangesAsync();

        Assert.Equal(199, await AiReceiptQuota.UsedAsync(db, id, now));
        Assert.True(await AiReceiptQuota.AllowedAsync(db, id, now));
        db.PointClaims.Add(new PointClaim { TenantId = id, StationId = st.Id, CustomerId = 1, MaPhien = "P-last", AnhPath = "x", AnhSha256 = "last", AiNhaCungCap = "Gemini", NgayGui = now });
        await db.SaveChangesAsync();
        Assert.False(await AiReceiptQuota.AllowedAsync(db, id, now));
    }

    [Fact]
    public async Task Email_reminders_queue_only_when_smtp_configured_and_due()
    {
        var now = new DateTime(2027, 3, 10, 9, 30, 0);
        var due = await NewTenantAsync(setup: t => { t.HetHan = now.Date.AddDays(7); t.HoaDonEmail = "ke-toan@tram.vn"; });
        await NewTenantAsync(setup: t => { t.HetHan = now.Date.AddDays(8); t.Email = "chu@tram.vn"; });
        await NewTenantAsync(setup: t => t.HetHan = now.Date.AddDays(7)); // không có email

        await using var db = _dbf.Create();
        Assert.Equal(0, await BillingService.EmailRenewalRemindersAsync(db, new EmailQueue(new EmailOptions()), now));
        var queue = new EmailQueue(new EmailOptions { Host = "smtp.x.vn", From = "no-reply@x.vn", ThuongHieu = "TramHub", PublicUrl = "https://x.vn" });
        Assert.Equal(1, await BillingService.EmailRenewalRemindersAsync(db, queue, now));
        var m = await db.EmailMessages.SingleAsync();
        Assert.Equal("ke-toan@tram.vn", m.Den);
        Assert.Equal(due, m.TenantId);
        Assert.Contains("https://x.vn/Manage/GoiDichVu", m.NoiDungHtml);
    }
}
