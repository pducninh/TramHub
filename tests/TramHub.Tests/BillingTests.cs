using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Infrastructure.Shared.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TramHub.Tests;

/// <summary>Quy tắc vòng đời gói, báo giá, khớp chuyển khoản (thuần).</summary>
public class SubscriptionRulesTests
{
    private static readonly DateTime Today = new(2027, 3, 10);

    [Theory]
    [InlineData(0, TenantLifecycle.HoatDong)]     // hết hạn cuối ngày hôm nay
    [InlineData(15, TenantLifecycle.HoatDong)]
    [InlineData(-1, TenantLifecycle.AnHan)]
    [InlineData(-7, TenantLifecycle.AnHan)]
    [InlineData(-8, TenantLifecycle.ChiXem)]
    [InlineData(-97, TenantLifecycle.ChiXem)]
    [InlineData(-98, TenantLifecycle.TamNgung)]
    public void Lifecycle_follows_expiry_date(int offset, TenantLifecycle expected)
    {
        var a = SubscriptionRules.Evaluate(Today.AddDays(offset), false, Today);
        Assert.Equal(expected, a.TrangThai);
    }

    [Fact]
    public void Access_rules_per_state()
    {
        var trial = SubscriptionRules.Evaluate(Today.AddDays(3), true, Today);
        Assert.Equal(TenantLifecycle.DungThu, trial.TrangThai);
        Assert.Equal(3, trial.SoNgayConLai);
        Assert.True(trial.ChoGhi && trial.ChoDichVu && trial.HienCongKhai);

        var grace = SubscriptionRules.Evaluate(Today.AddDays(-2), false, Today);
        Assert.True(grace.ChoGhi);
        Assert.Equal(5, grace.SoNgayAnHanConLai);

        var readOnly = SubscriptionRules.Evaluate(Today.AddDays(-30), false, Today);
        Assert.False(readOnly.ChoGhi);
        Assert.False(readOnly.ChoDichVu);      // tạm dừng đổi quà mới
        Assert.True(readOnly.ChoNhanPhieu);    // khách vẫn gửi phiếu
        Assert.True(readOnly.HienCongKhai);

        var suspended = SubscriptionRules.Evaluate(Today.AddDays(-120), false, Today);
        Assert.False(suspended.ChoNhanPhieu);
        Assert.False(suspended.HienCongKhai);

        var unlimited = SubscriptionRules.Evaluate(null, false, Today);
        Assert.Equal(TenantLifecycle.KhongGioiHan, unlimited.TrangThai);
        Assert.True(unlimited.ChoGhi && !unlimited.CanNhac);
    }

    [Fact]
    public void Suspended_cutoff_matches_lifecycle()
    {
        var cutoff = SubscriptionRules.TamNgungNeuHetHanTruoc(Today);
        Assert.Equal(TenantLifecycle.ChiXem, SubscriptionRules.Evaluate(cutoff, false, Today).TrangThai);
        Assert.Equal(TenantLifecycle.TamNgung, SubscriptionRules.Evaluate(cutoff.AddDays(-1), false, Today).TrangThai);
    }

    [Fact]
    public void Renewal_continues_after_expiry_or_starts_today()
    {
        // Còn hạn: nối tiếp (trả sớm không mất ngày).
        Assert.Equal(new DateTime(2027, 5, 20), SubscriptionRules.HetHanSauGiaHan(new DateTime(2027, 4, 20), 1, Today));
        // Hết hạn hôm nay: kỳ mới từ ngày mai.
        Assert.Equal(new DateTime(2027, 4, 10), SubscriptionRules.HetHanSauGiaHan(Today, 1, Today));
        // Đã quá hạn: tính từ hôm nay.
        Assert.Equal(new DateTime(2027, 4, 9), SubscriptionRules.HetHanSauGiaHan(Today.AddDays(-20), 1, Today));
        Assert.Equal(new DateTime(2028, 3, 9), SubscriptionRules.HetHanSauGiaHan(null, 12, Today));
    }

    [Fact]
    public void Plan_change_converts_remaining_days_by_price()
    {
        Assert.Equal(14, SubscriptionRules.QuyDoiNgayConLai(30, 199_000, 399_000));
        Assert.Equal(60, SubscriptionRules.QuyDoiNgayConLai(30, 399_000, 199_500));
        Assert.Equal(0, SubscriptionRules.QuyDoiNgayConLai(0, 199_000, 399_000));
    }

    [Fact]
    public void Add_days_from_expiry_or_from_today_when_expired()
    {
        Assert.Equal(Today.AddDays(20), SubscriptionRules.CongNgay(Today.AddDays(5), 15, Today));
        Assert.Equal(Today.AddDays(14), SubscriptionRules.CongNgay(Today.AddDays(-30), 15, Today));
    }

    [Theory]
    [InlineData(15, false, true)]
    [InlineData(14, false, false)]
    [InlineData(7, false, true)]
    [InlineData(0, false, true)]
    [InlineData(15, true, false)]  // dùng thử chỉ nhắc 7/3/1/0
    [InlineData(7, true, true)]
    [InlineData(-3, false, true)]  // ân hạn: mỗi ngày
    [InlineData(-8, false, true)]  // ngày đầu chỉ xem
    [InlineData(-9, false, false)]
    [InlineData(-38, false, true)] // 30 ngày sau
    [InlineData(-98, false, true)] // ngày đầu tạm ngưng
    [InlineData(-99, false, false)]
    public void Reminder_schedule(int offset, bool trial, bool expected) =>
        Assert.Equal(expected, SubscriptionRules.NenNhac(SubscriptionRules.Evaluate(Today.AddDays(offset), trial, Today)));
}

public class BillingRulesTests
{
    private static readonly Plan Pro = new() { Id = 3, Ma = PlanCodes.ChuyenNghiep, Ten = "Chuyên nghiệp", GiaTramThang = 399_000 };

    [Fact]
    public void Cycles_parse_and_skip_invalid_entries()
    {
        var c = BillingRules.ParseCycles("12:15; 1:0;abc;6:5,3;0:10;40:5;6:9;24:95");
        Assert.Equal(new[] { 1, 3, 6, 12 }, c.Select(x => x.SoThang));
        Assert.Equal(15, c.Single(x => x.SoThang == 12).PhanTramGiam);
        Assert.Equal(5, c.Single(x => x.SoThang == 6).PhanTramGiam); // trùng 6 tháng: giữ mục đầu
        Assert.Single(BillingRules.ParseCycles(""));
        Assert.Equal("1:0;3:0;6:5;12:15;24:25", BillingRules.FormatCycles(BillingRules.ParseCycles(BillingRules.DefaultCycles)));
    }

    [Fact]
    public void Quote_multiplies_stations_months_and_addons_then_discounts_and_rounds()
    {
        var q = BillingRules.Quote(Pro, 2, [new BillingAddon("Rửa xe tự động IoT", "khoang", 3, 149_000)], 12, 15, 0);
        Assert.Equal(2, q.Lines.Count);
        Assert.Equal(399_000m * 2 * 12, q.Lines[0].ThanhTien);
        Assert.Equal(149_000m * 3 * 12, q.Lines[1].ThanhTien);
        var truoc = 399_000m * 24 + 149_000m * 36;
        Assert.Equal(truoc, q.TienTruocGiam);
        Assert.Equal(BillingRules.RoundThousand(truoc * 0.85m), q.TongTien);
        Assert.Equal(0, q.TongTien % 1000);
        Assert.Equal(truoc - q.TongTien, q.TienGiam);
    }

    [Fact]
    public void Quote_adds_vat_and_extra_discount()
    {
        var q = BillingRules.Quote(Pro, 1, [], 1, 0, 10, giamThem: 99_000);
        Assert.Equal(300_000, q.TongTien - q.TienThue);
        Assert.Equal(30_000, q.TienThue);
        Assert.Equal(330_000, q.TongTien);
        Assert.Equal(1, BillingRules.Quote(Pro, 0, [], 0, 0, 0).Lines[0].SoLuong); // tối thiểu 1 trạm, 1 tháng
    }

    [Theory]
    [InlineData("TH000123", "TH000123")]
    [InlineData("MBVCB.1234567.TH 000123.CT tu 0123 toi 456", "TH000123")]
    [InlineData("th-000123 thanh toan", "TH000123")]
    [InlineData("IBFT TH000123", "TH000123")]
    [InlineData("NGUYEN VAN A CHUYEN TIEN TH0001234", "TH001234")]
    [InlineData("BOTH000123", null)]
    [InlineData("TH12345", null)]
    [InlineData(null, null)]
    public void Extract_invoice_code_from_bank_transfer(string? content, string? expected) =>
        Assert.Equal(expected, BillingRules.ExtractInvoiceCode(content));

    [Fact]
    public void Payment_status_allows_small_shortfall()
    {
        Assert.Equal(InvoiceStatus.DaThanhToan, BillingRules.StatusAfterPayment(1_000_000, 995_000, 10_000));
        Assert.Equal(InvoiceStatus.MotPhan, BillingRules.StatusAfterPayment(1_000_000, 500_000, 10_000));
        Assert.Equal(InvoiceStatus.DaThanhToan, BillingRules.StatusAfterPayment(1_000_000, 1_200_000, 10_000));
        Assert.Equal(InvoiceStatus.ChoThanhToan, BillingRules.StatusAfterPayment(1_000_000, 0, 10_000));
    }

    [Fact]
    public void Invoice_lines_roundtrip_json()
    {
        var lines = new[] { new InvoiceLine("Gói Chuyên nghiệp", 2, "trạm", 399_000, 3, 2_394_000) };
        Assert.Equal(lines, BillingRules.ParseLines(BillingRules.SerializeLines(lines)));
        Assert.Empty(BillingRules.ParseLines("không phải json"));
    }
}

/// <summary>Dịch vụ gói cước: hóa đơn, thanh toán, kích hoạt, dùng thử, tác vụ định kỳ, điểm chặn.</summary>
public class BillingServiceTests
{
    private readonly SystemDbFactory _dbf;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly TestClock _clock = new() { UtcNow = new DateTimeOffset(2027, 3, 10, 3, 0, 0, TimeSpan.Zero) };
    private readonly BillingService _billing;
    private DateTime Today => _clock.GetLocalNow().Date;

    public BillingServiceTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbf = new SystemDbFactory(_options);
        _billing = new BillingService([], _clock);
        using var db = _dbf.Create();
        _billing.EnsureSeedAsync(db).GetAwaiter().GetResult();
    }

    private async Task<int> NewTenantAsync(int stations = 1, Action<Tenant>? setup = null)
    {
        await using var db = _dbf.Create();
        var t = new Tenant { Ten = "Trạm " + Guid.NewGuid().ToString("N")[..6] };
        setup?.Invoke(t);
        db.Tenants.Add(t);
        await db.SaveChangesAsync();
        for (var i = 0; i < stations; i++)
            db.Stations.Add(new Station { TenantId = t.Id, MaTram = "C." + Guid.NewGuid().ToString("N")[..8], TenTram = "Trạm " + i });
        await db.SaveChangesAsync();
        return t.Id;
    }

    private async Task<Plan> PlanAsync(string ma)
    {
        await using var db = _dbf.Create();
        return await db.Plans.AsNoTracking().FirstAsync(p => p.Ma == ma);
    }

    private async Task<Tenant> TenantAsync(int id)
    {
        await using var db = _dbf.Create();
        return await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == id);
    }

    [Fact]
    public void Agent_commission_rules()
    {
        var gan = new DateTime(2027, 1, 1);
        Assert.Equal(200_000m, AgentRules.Commission(1_080_000, 80_000, 20, gan, 12, new DateTime(2027, 6, 1)));
        Assert.Null(AgentRules.Commission(1_080_000, 80_000, 20, gan, 12, new DateTime(2028, 1, 1))); // hết thời hạn hưởng
        Assert.Null(AgentRules.Commission(1_000_000, 0, 0, gan, 12, gan));
        Assert.Equal("DLHCM01", AgentRules.NormalizeCode(" dl-hcm 01 "));
        Assert.Null(AgentRules.NormalizeCode("ab"));
    }

    [Fact]
    public async Task Paid_invoice_of_agent_tenant_accrues_commission_once()
    {
        int agentId;
        await using (var db = _dbf.Create())
        {
            var ag = new Agent { Ma = "DLTEST", Ten = "Đại lý thử", TyLeHoaHong = 20, SoThangHuong = 12 };
            db.Agents.Add(ag);
            await db.SaveChangesAsync();
            agentId = ag.Id;
        }
        var id = await NewTenantAsync(setup: t => { t.DaiLyId = agentId; t.DaiLyGanLuc = Today.AddDays(-10); });
        var other = await NewTenantAsync();
        var coBan = await PlanAsync(PlanCodes.CoBan);
        await using var db2 = _dbf.Create();
        foreach (var tid in new[] { id, other })
        {
            var inv = await _billing.CreateInvoiceAsync(db2, tid, coBan.Id, 1, "chu");
            Assert.True(inv.Ok, inv.Error);
            Assert.True((await _billing.RecordPaymentAsync(db2, inv.Value!.Id, inv.Value.TongTien, PaymentSource.XacNhanTay, null, null, "admin")).Ok);
        }
        var c = await db2.AgentCommissions.SingleAsync(); // chủ đầu tư không có đại lý → không có hoa hồng
        var hd = await db2.Invoices.FirstAsync(i => i.Id == c.InvoiceId);
        Assert.Equal(id, c.TenantId);
        Assert.Equal(Math.Round((hd.TongTien - hd.TienThue) * 0.2m, 0, MidpointRounding.AwayFromZero), c.SoTien);
        Assert.Equal(CommissionStatus.ChuaTra, c.TrangThai);
    }

    [Fact]
    public async Task Seed_creates_plans_and_gives_legacy_tenants_60_days_pro()
    {
        await using var db = _dbf.Create();
        Assert.Equal(4, await db.Plans.CountAsync());
        Assert.True(await db.BillingSettings.AnyAsync());

        db.Tenants.Add(new Tenant { Ten = "Chủ cũ" });
        await db.SaveChangesAsync();
        Assert.Equal(1, await _billing.EnsureSeedAsync(db));
        var t = await db.Tenants.Include(x => x.Plan).FirstAsync(x => x.Ten == "Chủ cũ");
        Assert.Equal(PlanCodes.ChuyenNghiep, t.Plan!.Ma);
        Assert.Equal(Today.AddDays(59), t.HetHan);
        Assert.Equal(SubscriptionChange.ChuyenDoi, (await db.SubscriptionHistories.SingleAsync(h => h.TenantId == t.Id)).Loai);
        Assert.Equal(0, await _billing.EnsureSeedAsync(db)); // chạy lại không đổi gì
    }

    [Fact]
    public async Task Trial_then_paying_keeps_remaining_trial_days()
    {
        var id = await NewTenantAsync(stations: 2);
        await using (var db = _dbf.Create())
        {
            var t = await db.Tenants.FirstAsync(x => x.Id == id);
            Assert.True((await _billing.StartTrialAsync(db, t, "admin")).Ok);
            await db.SaveChangesAsync();
            Assert.Equal(Today.AddDays(29), t.HetHan);
            Assert.True(t.LaDungThu);
        }

        var coBan = await PlanAsync(PlanCodes.CoBan);
        await using (var db = _dbf.Create())
        {
            var inv = await _billing.CreateInvoiceAsync(db, id, coBan.Id, 12, "chu");
            Assert.True(inv.Ok, inv.Error);
            Assert.Equal("TH" + inv.Value!.Id.ToString("D6"), inv.Value.Ma);
            Assert.Equal(2, inv.Value.SoTram);
            Assert.Equal(BillingRules.RoundThousand(199_000m * 2 * 12 * 0.85m), inv.Value.TongTien);
            Assert.Equal(Today, inv.Value.HanThanhToan.Date.AddDays(-29)); // còn dùng thử: hạn = ngày hết dùng thử

            var pay = await _billing.RecordPaymentAsync(db, inv.Value.Id, inv.Value.TongTien, PaymentSource.XacNhanTay, "FT001", null, "admin");
            Assert.True(pay.Ok, pay.Error);
            Assert.True(pay.Value!.VuaKichHoat);
        }

        var after = await TenantAsync(id);
        Assert.False(after.LaDungThu);
        Assert.Equal(coBan.Id, after.PlanId);
        Assert.Equal(Today.AddDays(30).AddMonths(12).AddDays(-1), after.HetHan); // nối tiếp sau 30 ngày dùng thử
        Assert.Equal(2, after.SoTramDangKy);
    }

    [Fact]
    public async Task Only_one_pending_invoice_and_partial_blocks_new_one()
    {
        var id = await NewTenantAsync(setup: t => t.HetHan = new DateTime(2027, 3, 20));
        var pro = await PlanAsync(PlanCodes.ChuyenNghiep);
        await using var db = _dbf.Create();
        var a = await _billing.CreateInvoiceAsync(db, id, pro.Id, 1, "chu");
        var b = await _billing.CreateInvoiceAsync(db, id, pro.Id, 3, "chu");
        Assert.True(a.Ok && b.Ok);
        Assert.Equal(InvoiceStatus.DaHuy, (await db.Invoices.FindAsync(a.Value!.Id))!.TrangThai);

        var part = await _billing.RecordPaymentAsync(db, b.Value!.Id, 100_000, PaymentSource.XacNhanTay, null, null, "admin");
        Assert.True(part.Ok);
        Assert.Equal(InvoiceStatus.MotPhan, part.Value!.Invoice.TrangThai);
        Assert.False(part.Value.VuaKichHoat);
        Assert.Equal(new DateTime(2027, 3, 20), (await TenantAsync(id)).HetHan); // chưa đủ tiền: chưa gia hạn

        var c = await _billing.CreateInvoiceAsync(db, id, pro.Id, 1, "chu");
        Assert.False(c.Ok);
        Assert.Contains("một phần", c.Error);
        Assert.False((await _billing.CancelInvoiceAsync(db, b.Value.Id, "chu", null)).Ok);

        var rest = await _billing.RecordPaymentAsync(db, b.Value.Id, b.Value.ConThieu - 5_000, PaymentSource.XacNhanTay, null, null, "admin");
        Assert.True(rest.Value!.VuaKichHoat); // thiếu 5.000 đ trong mức cho phép
        Assert.Equal(new DateTime(2027, 6, 20), (await TenantAsync(id)).HetHan);
    }

    [Fact]
    public async Task Same_bank_transaction_is_never_counted_twice()
    {
        var id = await NewTenantAsync(setup: t => t.HetHan = new DateTime(2027, 3, 20));
        var pro = await PlanAsync(PlanCodes.ChuyenNghiep);
        await using var db = _dbf.Create();
        var inv = (await _billing.CreateInvoiceAsync(db, id, pro.Id, 1, "chu")).Value!;
        Assert.True((await _billing.RecordPaymentAsync(db, inv.Id, 100_000, PaymentSource.NganHang, "GD-9", null, "bank")).Ok);
        var dup = await _billing.RecordPaymentAsync(db, inv.Id, 100_000, PaymentSource.NganHang, "GD-9", null, "bank");
        Assert.False(dup.Ok);
        Assert.Equal(100_000, (await db.Invoices.FindAsync(inv.Id))!.DaTra);
    }

    [Fact]
    public async Task Changing_plan_mid_period_converts_remaining_days()
    {
        var coBan = await PlanAsync(PlanCodes.CoBan);
        var pro = await PlanAsync(PlanCodes.ChuyenNghiep);
        var id = await NewTenantAsync(setup: t => { t.PlanId = coBan.Id; t.HetHan = new DateTime(2027, 3, 10).AddDays(29); });
        await using var db = _dbf.Create();
        var inv = (await _billing.CreateInvoiceAsync(db, id, pro.Id, 1, "chu")).Value!;
        await _billing.RecordPaymentAsync(db, inv.Id, inv.TongTien, PaymentSource.XacNhanTay, null, null, "admin");
        var t = await TenantAsync(id);
        Assert.Equal(pro.Id, t.PlanId);
        // 30 ngày còn lại × 199k / 399k = 14 ngày, cộng 1 tháng tính từ hôm nay.
        Assert.Equal(Today.AddDays(14).AddMonths(1).AddDays(-1), t.HetHan);
        Assert.Contains("quy đổi", (await db.SubscriptionHistories.OrderByDescending(h => h.Id).FirstAsync(h => h.TenantId == id)).GhiChu);
    }

    [Fact]
    public async Task Trial_can_be_extended_only_once()
    {
        var id = await NewTenantAsync();
        await using var db = _dbf.Create();
        await _billing.StartTrialAsync(db, await db.Tenants.FirstAsync(t => t.Id == id), "admin");
        await db.SaveChangesAsync();
        Assert.False((await _billing.ExtendTrialAsync(db, id, "", "admin")).Ok); // bắt buộc lý do
        var r = await _billing.ExtendTrialAsync(db, id, "Chờ lắp trạm", "admin");
        Assert.True(r.Ok);
        Assert.Equal(Today.AddDays(29 + SubscriptionRules.SoNgayGiaHanDungThu), r.Value!.HetHan);
        Assert.False((await _billing.ExtendTrialAsync(db, id, "Lần hai", "admin")).Ok);
    }

    [Fact]
    public async Task Trial_plan_and_hidden_plans_cannot_be_bought_by_tenant()
    {
        var id = await NewTenantAsync();
        await using var db = _dbf.Create();
        Assert.False((await _billing.CreateInvoiceAsync(db, id, (await PlanAsync(PlanCodes.DungThu)).Id, 1, "chu")).Ok);
        var chain = await PlanAsync(PlanCodes.Chuoi);
        Assert.Contains("liên hệ", (await _billing.CreateInvoiceAsync(db, id, chain.Id, 12, "chu")).Error);
        Assert.False((await _billing.CreateInvoiceAsync(db, id, (await PlanAsync(PlanCodes.CoBan)).Id, 5, "chu")).Ok); // kỳ không có
        Assert.True((await _billing.CreateInvoiceAsync(db, id, chain.Id, 12, "admin", quanTri: true, soTram: 15, giamThem: 500_000)).Ok);
    }

    [Fact]
    public async Task Renewal_invoices_are_created_once_for_paying_tenants_near_expiry()
    {
        var pro = await PlanAsync(PlanCodes.ChuyenNghiep);
        var soon = await NewTenantAsync(setup: t => { t.PlanId = pro.Id; t.HetHan = new DateTime(2027, 3, 20); });
        var far = await NewTenantAsync(setup: t => { t.PlanId = pro.Id; t.HetHan = new DateTime(2027, 6, 1); });
        var trial = await NewTenantAsync(setup: t => { t.PlanId = pro.Id; t.LaDungThu = true; t.HetHan = new DateTime(2027, 3, 12); });

        await using var db = _dbf.Create();
        Assert.Equal(1, await _billing.CreateRenewalInvoicesAsync(db));
        Assert.Equal(0, await _billing.CreateRenewalInvoicesAsync(db));
        var inv = await db.Invoices.SingleAsync();
        Assert.Equal(soon, inv.TenantId);
        Assert.True(inv.TuDongTao);

        // Chủ đầu tư hủy hóa đơn tự động → không bị tạo lại ngay hôm sau.
        await _billing.CancelInvoiceAsync(db, inv.Id, "chu", null);
        Assert.Equal(0, await _billing.CreateRenewalInvoicesAsync(db));
        Assert.DoesNotContain(await db.Invoices.Select(i => i.TenantId).ToListAsync(), x => x == far || x == trial);
    }

    [Fact]
    public async Task Read_only_tenant_blocks_new_redemptions_but_unlimited_does_not()
    {
        var id = await NewTenantAsync(setup: t => t.HetHan = DateTime.Today.AddDays(-30));
        int customerId, rewardId;
        await using (var db = _dbf.Create())
        {
            var c = new Customer { SoDienThoai = "0912" + Random.Shared.Next(100000, 999999), KichHoatLuc = DateTime.Now, MatKhauHash = "x" };
            db.Customers.Add(c);
            var r = new Reward { TenantId = id, Ten = "Rửa xe", SoDiem = 10 };
            db.Rewards.Add(r);
            await db.SaveChangesAsync();
            (customerId, rewardId) = (c.Id, r.Id);
        }
        var res = await new RedemptionService(_dbf).RedeemAsync(customerId, rewardId);
        Assert.False(res.Ok);
        Assert.Contains("tạm ngưng đổi quà", res.Error);

        await using (var db = _dbf.Create())
        {
            (await db.Tenants.FirstAsync(t => t.Id == id)).HetHan = null;
            await db.SaveChangesAsync();
        }
        var res2 = await new RedemptionService(_dbf).RedeemAsync(customerId, rewardId);
        Assert.DoesNotContain("tạm ngưng", res2.Error ?? ""); // qua được bước gói (thiếu điểm là chuyện khác)
    }

    [Fact]
    public async Task Renewal_reminders_follow_schedule_and_go_to_owners()
    {
        var now = new DateTime(2027, 3, 10, 9, 30, 0);
        var due7 = await NewTenantAsync(setup: t => t.HetHan = now.Date.AddDays(7));
        await NewTenantAsync(setup: t => t.HetHan = now.Date.AddDays(8));
        var grace = await NewTenantAsync(setup: t => t.HetHan = now.Date.AddDays(-2));
        await NewTenantAsync(setup: t => { t.HetHan = now.Date.AddDays(-2); t.DangHoatDong = false; });

        await using var db = _dbf.Create();
        var jobs = new TramHub.Infrastructure.Channels.Zalo.ZaloDailyJobs(new TramHub.Infrastructure.Channels.Zalo.ZaloOptions());
        await jobs.RenewalRemindersAsync(db, now, default);
        await db.SaveChangesAsync();
        var sent = await db.ZaloOutbounds.Where(o => o.Loai == TramHub.Core.Channels.Zalo.ZaloKinds.GiaHan).ToListAsync();
        Assert.Equal(new[] { due7, grace }.OrderBy(x => x), sent.Select(o => o.TenantId!.Value).OrderBy(x => x));
        Assert.All(sent, o => Assert.Equal(TramHub.Core.Channels.Zalo.ZaloRecipientKind.ChuDauTu, o.DoiTuong));
        Assert.Contains("/Manage/GoiDichVu", sent[0].NoiDung);
    }

    [Fact]
    public async Task Suspended_tenants_disappear_from_public_directory()
    {
        var readOnly = await NewTenantAsync(setup: t => t.HetHan = DateTime.Today.AddDays(-30));
        var suspended = await NewTenantAsync(setup: t => t.HetHan = DateTime.Today.AddDays(-200));
        var dir = new StationDirectory(_dbf, new StationDirectoryCache(), TimeProvider.System);
        var all = await dir.AllAsync();
        await using var db = _dbf.Create();
        var byTenant = await db.Stations.ToDictionaryAsync(s => s.MaTram, s => s.TenantId);
        Assert.Contains(all, s => byTenant[s.MaTram] == readOnly);
        Assert.DoesNotContain(all, s => byTenant[s.MaTram] == suspended);
    }
}
