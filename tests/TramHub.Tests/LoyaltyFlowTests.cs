using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Luồng đầy đủ: khách gửi phiếu → nhập Excel đối soát → cộng điểm → đổi quà → nhân viên xác nhận mã.</summary>
public class LoyaltyFlowTests : IDisposable
{
    private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
        .Options;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "evs-test-" + Guid.NewGuid().ToString("N"));
    private readonly StorageOptions _storage;
    private readonly SystemDbFactory _dbf;
    private readonly DateTime _start = TestIds.Sec(DateTime.Now.AddHours(-3));
    private readonly string _id;

    public LoyaltyFlowTests()
    {
        _storage = new StorageOptions { Root = _root };
        Directory.CreateDirectory(_storage.TempDir);
        _dbf = new SystemDbFactory(_options);
        _id = TestIds.For(_start);

        using var db = Db(new FixedTenantContext(null, isSuperAdmin: true));
        db.Tenants.AddRange(new Tenant { Id = 1, Ten = "Chủ A" }, new Tenant { Id = 2, Ten = "Chủ B" });
        db.Stations.AddRange(
            new Station { Id = 10, TenantId = 1, MaTram = "C.LDO12762", TenTram = "Trạm sạc Lê Duẩn", DonGiaKwh = 3858m },
            new Station { Id = 20, TenantId = 2, MaTram = "C.HCM00001", TenTram = "Trạm sạc Nguyễn Văn Linh" });
        db.Rewards.AddRange(
            new Reward { Id = 100, TenantId = 1, Ten = "Rửa xe", SoDiem = 40, SoLuongCon = 5 },
            new Reward { Id = 200, TenantId = 2, Ten = "Cà phê B", SoDiem = 10 });
        db.SaveChanges();
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* bỏ qua */ }
    }

    private AppDbContext Db(ITenantContext ctx) => new(_options, ctx);
    private static ITenantContext Of(int t) => new FixedTenantContext(t, userId: "nv" + t, userName: "Nhân viên " + t);

    private ClaimService Claims() => new(_dbf, _storage, NullLogger<ClaimService>.Instance);

    private string TempImage()
    {
        var p = Path.Combine(_storage.TempDir, Guid.NewGuid().ToString("N") + ".jpg");
        File.WriteAllBytes(p, new byte[] { 0xFF, 0xD8, 0xFF, 1, 2, 3 });
        return p;
    }

    private ClaimSubmission Submission(string phone = "0912345678", decimal kwh = 47.71m, string? id = null, int? linkStation = null,
        string diaChi = "Trạm sạc Lê Duẩn, 123 Lê Duẩn, Đà Nẵng") => new()
    {
        Phone = phone,
        HoTen = "Nguyễn Văn An",
        Receipt = new ReceiptData
        {
            LaPhieuSac = true, MaPhien = id ?? _id, BatDau = _start.AddSeconds(-_start.Second), Kwh = kwh,
            TongTien = Math.Round(kwh * 3858m), DiaChi = diaChi,
        },
        StationIdFromLink = linkStation,
        TempImagePath = TempImage(),
        ImageSha256 = Guid.NewGuid().ToString("N"),
    };

    private async Task ImportAsync(int tenant, string station, decimal kwh, string? id = null)
    {
        var parsed = new SessionParseResult();
        parsed.Rows.Add(new SessionRow { RowNumber = 2, MaPhien = id ?? _id, MaTram = station, BatDau = _start, Kwh = kwh, Model = "SC_60kW" });
        await using var db = Db(Of(tenant));
        await new SessionImportService(db, Of(tenant)).ImportRowsAsync(parsed, "phien.xlsx", "sha");
    }

    private async Task<int> BalanceAsync(int customerId, int tenant)
    {
        await using var db = _dbf.Create();
        return await WalletLedger.AvailableAsync(db, customerId, tenant);
    }

    [Theory]
    [InlineData(false, true)]  // chủ đầu tư tắt module tích điểm
    [InlineData(true, false)]  // chủ đầu tư bị tạm ngưng
    public async Task Claims_are_refused_when_loyalty_is_off_or_tenant_suspended(bool loyalty, bool active)
    {
        await using (var db = Db(new FixedTenantContext(null, isSuperAdmin: true)))
        {
            var t = await db.Tenants.SingleAsync(x => x.Id == 1);
            t.EnableLoyalty = loyalty;
            t.DangHoatDong = active;
            await db.SaveChangesAsync();
        }
        var auto = await Claims().SubmitAsync(Submission());
        Assert.True(auto.Decision.BiTuChoi);
        var linked = await Claims().SubmitAsync(Submission(linkStation: 10));
        Assert.True(linked.Decision.BiTuChoi);
        Assert.Contains(linked.Decision.LyDoTuChoi, x => x.Contains("không còn tham gia"));
        await using var check = _dbf.Create();
        Assert.False(await check.PointClaims.AnyAsync());
    }

    [Fact]
    public async Task New_customer_claim_waits_then_excel_import_credits_points()
    {
        var r = await Claims().SubmitAsync(Submission());
        Assert.Equal(ClaimStatus.ChoDoiSoat, r.Decision.Status);
        Assert.True(r.KhachMoi);
        Assert.Equal(47, r.Decision.DiemDuKien);
        Assert.Equal(0, r.SoDuVi);
        Assert.True(File.Exists(_storage.Resolve(r.Claim!.AnhPath)));        // ảnh đã chuyển khỏi thư mục tạm
        Assert.StartsWith(Path.Combine("receipts", "1"), r.Claim.AnhPath);

        await ImportAsync(1, "C.LDO12762", 47.73m);

        await using var db = _dbf.Create();
        var claim = await db.PointClaims.SingleAsync();
        Assert.Equal(ClaimStatus.DaXacNhan, claim.TrangThai);
        Assert.Equal(47, claim.DiemCong);
        Assert.NotNull(claim.SessionId);
        Assert.Equal(47, await BalanceAsync(claim.CustomerId, 1));
        Assert.Equal(0, await BalanceAsync(claim.CustomerId, 2)); // ví theo chủ đầu tư
    }

    [Fact]
    public async Task Claim_after_import_is_credited_immediately_and_cannot_be_sent_twice()
    {
        await ImportAsync(1, "C.LDO12762", 47.71m);
        var first = await Claims().SubmitAsync(Submission());
        Assert.Equal(ClaimStatus.DaXacNhan, first.Decision.Status);
        Assert.Equal(47, first.SoDuVi);

        var again = Submission(phone: "0987654321");
        var second = await Claims().SubmitAsync(again);
        Assert.True(second.Decision.BiTuChoi);
        Assert.False(File.Exists(again.TempImagePath)); // ảnh phiếu bị từ chối được xóa
        await using var db = _dbf.Create();
        Assert.Equal(1, await db.Customers.CountAsync()); // phiếu bị từ chối không tạo khách
    }

    [Fact]
    public async Task Kwh_mismatch_with_excel_goes_to_review_without_points()
    {
        await Claims().SubmitAsync(Submission(kwh: 60m));
        await ImportAsync(1, "C.LDO12762", 47.71m);

        await using var db = _dbf.Create();
        var claim = await db.PointClaims.SingleAsync();
        Assert.Equal(ClaimStatus.CanXemLai, claim.TrangThai);
        Assert.Contains("kWh", claim.GhiChu);
        Assert.Empty(await db.PointLedgers.ToListAsync());
    }

    [Fact]
    public async Task Station_link_must_match_address_on_image()
    {
        var r = await Claims().SubmitAsync(Submission(linkStation: 20));
        Assert.True(r.Decision.BiTuChoi);
        Assert.Contains(r.Decision.LyDoTuChoi, l => l.Contains("Nguyễn Văn Linh"));
    }

    [Fact]
    public async Task Unknown_address_is_rejected()
    {
        var r = await Claims().SubmitAsync(Submission(diaChi: "Trạm sạc Hùng Vương, Huế"));
        Assert.True(r.Decision.BiTuChoi);
    }

    [Fact]
    public async Task Claim_not_found_in_newer_excel_is_marked()
    {
        await Claims().SubmitAsync(Submission());
        // Excel đã có phiên sau thời điểm phiếu hơn 1 ngày nhưng không có phiên của khách.
        var later = _start.AddDays(2);
        var parsed = new SessionParseResult();
        parsed.Rows.Add(new SessionRow { RowNumber = 2, MaPhien = TestIds.For(later, "fedcba9876543210"), MaTram = "C.LDO12762", BatDau = later, Kwh = 10m });
        await using (var a = Db(Of(1)))
            await new SessionImportService(a, Of(1)).ImportRowsAsync(parsed, "f.xlsx", "s");

        await using var db = _dbf.Create();
        Assert.Equal(ClaimStatus.KhongTimThay, (await db.PointClaims.SingleAsync()).TrangThai);
    }

    private async Task<int> ActivatedCustomerWithPointsAsync()
    {
        await ImportAsync(1, "C.LDO12762", 47.71m);
        var r = await Claims().SubmitAsync(Submission());
        var accounts = new CustomerAccountService(_dbf);
        string token;
        await using (var db = _dbf.Create())
        {
            var c = await db.Customers.SingleAsync();
            token = CustomerAccountService.IssueActivation(c);
            await db.SaveChangesAsync();
        }
        Assert.True((await accounts.ActivateAsync(token, "matkhau1")).Ok);
        return r.Customer!.Id;
    }

    [Fact]
    public async Task Activation_and_login()
    {
        var id = await ActivatedCustomerWithPointsAsync();
        var accounts = new CustomerAccountService(_dbf);
        Assert.True((await accounts.LoginAsync("0912345678", "matkhau1")).Ok);
        Assert.False((await accounts.LoginAsync("0912345678", "sai12345")).Ok);
        Assert.Null(await accounts.FindByActivationAsync("token-cu"));

        for (var i = 0; i < 5; i++) await accounts.LoginAsync("0912345678", "sai12345");
        var locked = await accounts.LoginAsync("0912345678", "matkhau1");
        Assert.Contains("10 phút", locked.Error);

        await using var db = _dbf.Create();
        var wallets = await LoyaltyWallets.ListAsync(db, id);
        Assert.Equal(47, Assert.Single(wallets).SoDu);
    }

    [Fact]
    public async Task Weak_password_and_reused_token_are_refused()
    {
        await ImportAsync(1, "C.LDO12762", 47.71m);
        await Claims().SubmitAsync(Submission());
        var accounts = new CustomerAccountService(_dbf);
        string token;
        await using (var db = _dbf.Create())
        {
            token = CustomerAccountService.IssueActivation(await db.Customers.SingleAsync());
            await db.SaveChangesAsync();
        }
        Assert.False((await accounts.ActivateAsync(token, "abcdefgh")).Ok); // thiếu chữ số
        Assert.False((await accounts.ActivateAsync(token, "abc1234")).Ok); // dưới 8 ký tự
        Assert.True((await accounts.ActivateAsync(token, "abc12345")).Ok);
        Assert.False((await accounts.ActivateAsync(token, "xyz78901")).Ok); // mã dùng 1 lần
    }

    [Fact]
    public async Task Unactivated_customer_cannot_redeem()
    {
        await ImportAsync(1, "C.LDO12762", 47.71m);
        var r = await Claims().SubmitAsync(Submission());
        var res = await new RedemptionService(_dbf).RedeemAsync(r.Customer!.Id, 100);
        Assert.False(res.Ok);
    }

    [Fact]
    public async Task Redeem_use_once_and_tenant_isolation()
    {
        var cid = await ActivatedCustomerWithPointsAsync();
        var svc = new RedemptionService(_dbf);

        // Điểm của chủ A không đổi được quà của chủ B.
        var other = await svc.RedeemAsync(cid, 200);
        Assert.False(other.Ok);
        Assert.Contains("cần 10 điểm", other.Error);

        var ok = await svc.RedeemAsync(cid, 100);
        Assert.True(ok.Ok);
        Assert.Equal(7, await BalanceAsync(cid, 1));
        var second = await svc.RedeemAsync(cid, 100);
        Assert.False(second.Ok); // còn 7 điểm < 40
        await using (var db = _dbf.Create())
            Assert.Equal(4, (await db.Rewards.FindAsync(100))!.SoLuongCon);

        // Nhân viên chủ B không thấy mã của chủ A.
        await using (var b = Db(Of(2)))
            Assert.False((await RedemptionService.UseAsync(b, ok.Value!.Id, 20, "nv2", "NV B")).Ok);

        await using (var a = Db(Of(1)))
        {
            var used = await RedemptionService.UseAsync(a, ok.Value!.Id, 10, "nv1", "NV A");
            Assert.True(used.Ok);
        }
        await using (var a = Db(Of(1)))
        {
            var twice = await RedemptionService.UseAsync(a, ok.Value!.Id, 10, "nv1", "NV A");
            Assert.False(twice.Ok);
            Assert.Contains("đã được dùng", twice.Error);
        }
        // Mã đã dùng thì khách không hủy để lấy lại điểm.
        Assert.False((await svc.CancelAsync(cid, ok.Value!.Id)).Ok);
    }

    [Fact]
    public async Task Cancel_and_expiry_refund_points()
    {
        var cid = await ActivatedCustomerWithPointsAsync();
        var svc = new RedemptionService(_dbf);

        var a = await svc.RedeemAsync(cid, 100);
        Assert.True((await svc.CancelAsync(cid, a.Value!.Id)).Ok);
        Assert.Equal(47, await BalanceAsync(cid, 1));

        var b = await svc.RedeemAsync(cid, 100);
        await using (var db = _dbf.Create())
        {
            var red = await db.Redemptions.FindAsync(b.Value!.Id);
            red!.HetHan = DateTime.Now.AddMinutes(-1);
            await db.SaveChangesAsync();
            Assert.Equal(1, await RedemptionService.ExpireOverdueAsync(db, cid));
        }
        Assert.Equal(47, await BalanceAsync(cid, 1));
        await using (var t = Db(Of(1)))
        {
            var use = await RedemptionService.UseAsync(t, b.Value!.Id, 10, "nv1", "NV A");
            Assert.Contains("hết hạn", use.Error);
        }
    }
}
