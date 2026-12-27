using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.CarWash;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.CarWash;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Data.Reports;
using TramHub.Infrastructure.Data.Security;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Ví tiền khách nạp trước: không mất tiền khách khi máy hỏng, không nạp / trừ hai lần, tiền nạp không phải doanh thu.</summary>
public class MoneyWalletTests
{
    private const int Chu = 1, ChuKhac = 2, Khoang = 9301, Khach = 100, Goi = 4;
    private const string Nv = "nv-1", Tk = "9999888877";
    private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase("money-" + Guid.NewGuid())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
    private readonly SystemDbFactory _dbf;
    private readonly TestClock _clock = new();
    private readonly MoneyWallet _vi;
    private readonly CarWashService _wash;
    private readonly CarWashPaymentService _pay;

    public MoneyWalletTests()
    {
        _dbf = new SystemDbFactory(_options);
        using var db = _dbf.Create();
        db.Tenants.AddRange(new Tenant { Id = Chu, Ten = "Chủ", EnableCarWashIoT = true, ChoNapTien = true },
            new Tenant { Id = ChuKhac, Ten = "Chủ khác", EnableCarWashIoT = true });
        db.Stations.Add(new Station { Id = 10, TenantId = Chu, MaTram = "C.M1", TenTram = "Trạm" });
        db.Customers.Add(new Customer { Id = Khach, SoDienThoai = "0901234567" });
        db.CarWashBays.Add(new CarWashBay
        {
            Id = Khoang, TenantId = Chu, StationId = 10, MaThietBi = "CW-M-01", TenKhoang = "Khoang 1", DeviceSecretHash = "x", DangHoatDong = true,
            LanCuoiOnline = _clock.GetLocalNow().DateTime,
        });
        db.CarWashPackages.Add(new CarWashPackage { Id = Goi, TenantId = Chu, TenGoi = "Rửa nhanh", ThoiLuongGiay = 60, GiaTien = 30000, DangMo = true });
        db.CarWashSettings.Add(new CarWashSetting { TenantId = Chu, BankBin = "970422", BankAccountNo = Tk });
        db.SaveChanges();
        var opt = new CarWashOptions();
        _vi = new MoneyWallet(_dbf, _clock);
        _wash = new CarWashService(_dbf, new WalletService(_dbf, _clock), new HttpPollingCarWashDispatcher(_dbf, _clock, opt), opt, _clock,
            NullLogger<CarWashService>.Instance, pollCache: new CarWashPollCache(TimeSpan.Zero));
        _pay = new CarWashPaymentService(_dbf, _wash, _clock, NullLogger<CarWashPaymentService>.Instance);
    }

    private DateTime Now => _clock.GetLocalNow().DateTime;
    private Task<WalletResult> NapAsync(decimal tien, string ma = "NAP00000001", MoneyMethod m = MoneyMethod.TienMat, int chu = Chu) =>
        _vi.TopUpAsync(Khach, chu, tien, m, ma, Nv, "Nhân viên A");
    private async Task<(decimal SoDu, decimal KhaDung)> TienAsync(int chu = Chu)
    {
        await using var db = _dbf.Create();
        return (await MoneyWallet.BalanceAsync(db, Khach, chu), await MoneyWallet.AvailableAsync(db, Khach, chu, Now));
    }
    private Task<CarWashStartResult> RuaAsync() => _wash.StartByMoneyWalletAsync(Khach, Chu, Khoang, Goi);

    // ------------------------------------------------------------ nạp

    [Fact]
    public async Task Double_click_tops_up_once_and_limits_apply()
    {
        Assert.True((await NapAsync(100000)).Ok);
        Assert.True((await NapAsync(100000)).Duplicate);
        Assert.False((await NapAsync(200000)).Ok); // cùng mã, khác số tiền
        Assert.Equal(100000, (await TienAsync()).SoDu);
        foreach (var sai in new[] { 0m, -50000, 5000, 100500, 6_000_000 }) Assert.False((await NapAsync(sai, "NAPX" + sai)).Ok);
        Assert.False((await NapAsync(50000, "K", chu: ChuKhac)).Ok); // chủ trạm chưa bật
        Assert.Equal(0, (await TienAsync(ChuKhac)).SoDu);
    }

    [Fact]
    public void Off_by_default_and_blocked_when_subscription_lapsed()
    {
        Assert.False(new Tenant().ChoNapTien);
        var t = new Tenant { ChoNapTien = true, EnableCarWashIoT = true };
        Assert.True(MoneyWalletRules.ChoNap(t, Now));
        t.HetHan = Now.AddDays(-30);
        Assert.False(MoneyWalletRules.ChoNap(t, Now));
    }

    // ------------------------------------------------------------ trả tiền rửa xe

    [Fact]
    public async Task Money_is_held_then_charged_when_the_machine_runs()
    {
        await NapAsync(50000);
        var r = await RuaAsync();
        Assert.True(r.Ok, r.Error);
        Assert.Equal((50000m, 20000m), await TienAsync());
        Assert.True((await _wash.HandleAckAsync(Khoang, r.MaLuot, true, null)).Allow);
        Assert.True((await _wash.HandleAckAsync(Khoang, r.MaLuot, true, null)).Allow); // ACK lặp
        await _wash.HandleDoneAsync(Khoang, r.MaLuot, true, null);
        await _wash.HandleAckAsync(Khoang, r.MaLuot, true, null); // ACK muộn sau khi xong không được trả lại tiền
        await _wash.CleanupExpiredAsync();
        Assert.Equal((20000m, 20000m), await TienAsync());
        await using (var db = _dbf.Create())
        {
            var s = await db.CarWashSessions.SingleAsync();
            Assert.Equal((CarWashPaymentMethod.ViTien, 30000m, (long?)null), (s.HinhThucThanhToan, s.SoTien, s.LedgerId));
        }
        var thieu = await RuaAsync();
        Assert.False(thieu.Ok);
        Assert.Contains("20.000", thieu.Error);
    }

    [Theory]
    [InlineData("khong-phan-hoi")]
    [InlineData("loi-khi-bat")]
    [InlineData("hong-giua-chung")]
    [InlineData("dung-khan-cap")]
    [InlineData("dung-truoc-khi-chay")]
    public async Task Customer_gets_the_money_back_when_the_wash_does_not_finish(string kieu)
    {
        await NapAsync(50000);
        var r = await RuaAsync();
        Assert.True(r.Ok, r.Error);
        if (kieu == "loi-khi-bat") await _wash.HandleAckAsync(Khoang, r.MaLuot, false, "Hỏng relay");
        else if (kieu == "dung-truoc-khi-chay") await _wash.RequestEmergencyStopAsync(Chu, Khoang, "NV");
        else if (kieu != "khong-phan-hoi")
        {
            await _wash.HandleAckAsync(Khoang, r.MaLuot, true, null);
            if (kieu == "dung-khan-cap") await _wash.RequestEmergencyStopAsync(Chu, Khoang, "NV");
            await _wash.HandleDoneAsync(Khoang, r.MaLuot, kieu == "dung-khan-cap", "Hỏng bơm");
        }
        _clock.Advance(TimeSpan.FromSeconds(30));
        await _wash.CleanupExpiredAsync();
        await _wash.CleanupExpiredAsync();
        await _wash.HandleAckAsync(Khoang, r.MaLuot, true, null); // ACK muộn
        Assert.Equal((50000m, 50000m), await TienAsync());
    }

    [Fact]
    public async Task Sweep_returns_money_left_behind_after_a_crash()
    {
        await NapAsync(50000);
        var r = await RuaAsync();
        await _wash.HandleAckAsync(Khoang, r.MaLuot, true, null);
        await using (var db = _dbf.Create())
        {
            (await db.CarWashSessions.SingleAsync()).TrangThai = CarWashSessionStatus.ThatBai; // máy chủ tắt trước khi trả lại tiền
            await db.SaveChangesAsync();
        }
        await _wash.CleanupExpiredAsync();
        Assert.Equal(50000, (await TienAsync()).SoDu);
    }

    [Fact]
    public async Task Wallet_belongs_to_one_station_owner()
    {
        await NapAsync(50000);
        Assert.False((await _vi.HoldAsync(Khach, ChuKhac, 30000, "CW-X", TimeSpan.FromSeconds(8), null)).Ok);
        Assert.False((await _vi.WithdrawAsync(Khach, ChuKhac, 1000, MoneyMethod.TienMat, "W1", "x", "C")).Ok);
    }

    // ------------------------------------------------------------ trả lại, hủy nạp, chốt ca, xóa tài khoản

    [Fact]
    public async Task Withdraw_needs_reason_and_balance()
    {
        await NapAsync(50000);
        Assert.False((await _vi.WithdrawAsync(Khach, Chu, 60000, MoneyMethod.TienMat, "W1", "Khách nghỉ dùng", "Chủ")).Ok);
        Assert.False((await _vi.WithdrawAsync(Khach, Chu, 50000, MoneyMethod.TienMat, "W1", " ", "Chủ")).Ok);
        Assert.True((await _vi.WithdrawAsync(Khach, Chu, 50000, MoneyMethod.TienMat, "W1", "Khách nghỉ dùng", "Chủ")).Ok);
        Assert.True((await _vi.WithdrawAsync(Khach, Chu, 50000, MoneyMethod.TienMat, "W1", "Khách nghỉ dùng", "Chủ")).Duplicate);
        Assert.Equal(0, (await TienAsync()).SoDu);
    }

    [Fact]
    public async Task Cash_top_up_joins_the_shift_and_a_voided_one_does_not()
    {
        var nham = await NapAsync(500000, "A");
        await NapAsync(50000, "B");
        await NapAsync(20000, "C", MoneyMethod.ChuyenKhoan);
        Assert.True((await _vi.VoidTopUpAsync(Chu, nham.Id!.Value, "Chủ")).Ok);
        Assert.True((await _vi.VoidTopUpAsync(Chu, nham.Id!.Value, "Chủ")).Duplicate);
        Assert.Equal(70000, (await TienAsync()).SoDu);

        await using var db = new AppDbContext(_options, new FixedTenantContext(Chu));
        Assert.Equal(50000, Assert.Single(await CashShifts.HoldersAsync(db, Nv)).PhaiNop);
        Assert.True((await CashShifts.SubmitAsync(db, Nv, "A", 50000, 50000, null, null, Now)).Ok);
        Assert.Empty(await CashShifts.HoldersAsync(db, Nv));
        var b = await db.MoneyLedgers.SingleAsync(l => l.ReferenceId == "B");
        Assert.False((await _vi.VoidTopUpAsync(Chu, b.Id, "Chủ")).Ok); // đã chốt ca
    }

    [Fact]
    public async Task Account_with_money_cannot_be_erased()
    {
        await NapAsync(50000);
        await using var db = _dbf.Create();
        Assert.Equal(50000, await CustomerErasure.MoneyLeftAsync(db, Khach));
        await Assert.ThrowsAsync<InvalidOperationException>(() => CustomerErasure.EraseAsync(db, new StorageOptions { Root = Path.GetTempPath() }, Khach, Now));
        Assert.True(await StaffCustomerReset.UsedByOtherTenantAsync(db, Khach, ChuKhac));
    }

    // ------------------------------------------------------------ chuyển khoản qua SePay

    private Task<CarWashPaymentResult?> TienVeAsync(string ma, decimal tien, string noiDung) => _pay.ProcessAsync(Chu, new BankTxInput("SePay", ma, true, tien, noiDung, Tk, null, Now));

    [Fact]
    public async Task Bank_transfer_credits_the_real_amount_once()
    {
        var yc = (await _vi.RequestTopUpAsync(Khach, Chu, 100000)).Value!;
        Assert.Equal(yc.Ma, (await _vi.RequestTopUpAsync(Khach, Chu, 100000)).Value!.Ma);
        var moi = (await _vi.RequestTopUpAsync(Khach, Chu, 200000)).Value!; // mã cũ bị thay
        Assert.Equal(CarWashPaymentResult.NapVi, await TienVeAsync("1", 90000, "NGUYEN VAN A " + yc.Ma.Insert(3, " ").ToLowerInvariant())); // chuyển theo mã đã hủy, sai số
        Assert.Null(await TienVeAsync("1", 90000, yc.Ma)); // SePay gửi lặp
        Assert.Equal(90000, (await TienAsync()).SoDu);
        await TienVeAsync("2", 50000, yc.Ma); // khách dùng lại mã cũ
        Assert.Equal(140000, (await TienAsync()).SoDu);

        // Chủ trạm xác nhận tay trước, ngân hàng báo sau: không cộng hai lần.
        Assert.True((await _vi.TopUpAsync(Khach, Chu, 200000, MoneyMethod.ChuyenKhoan, moi.Ma, "chu", "Chủ")).Ok);
        Assert.Equal(CarWashPaymentResult.NapVi, await TienVeAsync("3", 200000, moi.Ma));
        Assert.Equal(340000, (await TienAsync()).SoDu);

        await using var db = _dbf.Create();
        Assert.All(await db.CarWashPayments.ToListAsync(), p => Assert.DoesNotContain("NGUYEN", p.NoiDung!)); // không giữ tên người chuyển
        Assert.Equal(2, await db.ZaloOutbounds.CountAsync(o => o.Loai == ZaloKinds.ViTien));
    }

    [Theory]
    [InlineData("NAP12AB34CD", "NAP12AB34CD")]
    [InlineData("ck nap 12ab34cd ft123", "NAP12AB34CD")]
    [InlineData("nap tien dien thoai", null)]
    [InlineData("RUA XE CW-261227-12AB34CD", null)]
    public void Top_up_code(string noiDung, string? ma) => Assert.Equal(ma, MoneyWalletRules.ExtractCode(noiDung));
}
