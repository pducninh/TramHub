using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.CarWash;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Iot;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.CarWash;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Tự nhận tiền rửa xe qua SePay: khớp lượt, chặn lặp, không làm mất tiền khách khi máy chưa chạy được.</summary>
public class CarWashPaymentTests
{
    private const int TenantA = 1, TenantB = 2, Bay = 1, Pkg = 1, Khach = 100;
    private const string Tk = "9999888877";

    private readonly SystemDbFactory _dbf;
    private readonly TestClock _clock = new();
    private readonly WalletService _wallet;
    private readonly CarWashService _wash;
    private readonly CarWashPaymentService _pay;
    private int _txId = 1000;

    public CarWashPaymentTests()
    {
        _dbf = new SystemDbFactory(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("cwpay-" + Guid.NewGuid())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);
        using var db = _dbf.Create();
        db.Tenants.AddRange(
            new Tenant { Id = TenantA, Ten = "A", Slug = "a", EnableLoyalty = true, EnableCarWashIoT = true },
            new Tenant { Id = TenantB, Ten = "B", Slug = "b", EnableLoyalty = true, EnableCarWashIoT = true });
        db.Stations.Add(new Station { Id = 10, TenantId = TenantA, MaTram = "C.T1", TenTram = "Trạm A" });
        db.Customers.Add(new Customer { Id = Khach, SoDienThoai = "0901234567" });
        db.CarWashBays.Add(new CarWashBay
        {
            Id = Bay, TenantId = TenantA, StationId = 10, MaThietBi = "CW-A-01", TenKhoang = "Khoang 1", DeviceSecretHash = "x", DangHoatDong = true,
        });
        db.CarWashPackages.Add(new CarWashPackage { Id = Pkg, TenantId = TenantA, TenGoi = "Rửa nhanh", ThoiLuongGiay = 180, GiaTien = 30000, DangMo = true });
        foreach (var t in new[] { TenantA, TenantB })
            db.CarWashSettings.Add(new CarWashSetting
            {
                TenantId = t, BankBin = "970422", BankAccountNo = Tk, ChoPhepThanhToanHonHop = true, GiaTriMotDiemVnd = 1000,
                SePayKhoaHash = CarWashRules.HashDeviceSecret("khoa-" + t),
            });
        db.SaveChanges();

        var opt = new CarWashOptions();
        _wallet = new WalletService(_dbf, _clock);
        _wash = new CarWashService(_dbf, _wallet, new HttpPollingCarWashDispatcher(_dbf, _clock, opt), opt, _clock, NullLogger<CarWashService>.Instance);
        _pay = new CarWashPaymentService(_dbf, _wash, _clock, NullLogger<CarWashPaymentService>.Instance);
    }

    private Task<IotPollResponse> PollAsync() => _wash.HandlePollAsync(Bay, "CW-A-01", null, "1.3.0");

    private async Task<string> RequestAsync(int? customerId = null, bool diem = false)
    {
        var r = await _wash.CreatePaymentRequestAsync(customerId, TenantA, Bay, Pkg, diem, null, true);
        Assert.True(r.Ok, r.Error);
        return r.MaLuot!;
    }

    private BankTxInput Tx(string noiDung, decimal tien, string tk = Tk, string? phu = null, string? id = null, bool vao = true) =>
        new("SePay", id ?? (++_txId).ToString(), vao, tien, noiDung, tk, null, _clock.GetLocalNow().DateTime, phu);

    private async Task<CarWashSession> SessionAsync(string ma)
    {
        await using var db = _dbf.Create();
        return await db.CarWashSessions.AsNoTracking().SingleAsync(s => s.MaLuot == ma);
    }

    private async Task<int> ZaloAsync()
    {
        await using var db = _dbf.Create();
        return await db.ZaloOutbounds.CountAsync(z => z.Loai == ZaloKinds.TienRuaXe && z.TenantId == TenantA);
    }

    [Theory]
    [InlineData("RUA XE CW-261216-A3F9C21B", "CW-261216-A3F9C21B")]
    [InlineData("MBVCB.123.RUA XE CW261216A3F9C21B.CT tu 0123", "CW-261216-A3F9C21B")]
    [InlineData("rua xecw 261216 a3f9c21b", "CW-261216-A3F9C21B")]
    [InlineData("TH000123", null)]
    [InlineData("CW-261216-A3F9", null)]
    [InlineData(null, null)]
    public void Session_code_survives_bank_formatting(string? noiDung, string? ma) =>
        Assert.Equal(ma, CarWashPaymentRules.ExtractSessionCode(noiDung));

    [Fact]
    public async Task Key_is_checked_per_tenant()
    {
        Assert.True(await _pay.AuthenticateAsync(TenantA, "khoa-1"));
        Assert.False(await _pay.AuthenticateAsync(TenantB, "khoa-1"));
        Assert.False(await _pay.AuthenticateAsync(TenantA, null));
        Assert.False(await _pay.AuthenticateAsync(99, "khoa-1"));
    }

    [Fact]
    public async Task Paid_transfer_starts_machine_once()
    {
        await PollAsync();
        var ma = await RequestAsync();
        var tx = Tx("RUA XE " + ma.Replace("-", ""), 30000, id: "7");

        Assert.Equal(CarWashPaymentResult.DaKhop, await _pay.ProcessAsync(TenantA, tx));
        var poll = await PollAsync();
        Assert.Equal(IotPollCommandKind.Start, poll.Kind);
        Assert.Equal(ma, poll.SessionCode);
        Assert.True((await _wash.HandleAckAsync(Bay, ma, true, null)).Allow);

        // SePay gửi lặp: không ghi thêm, không báo chủ trạm.
        Assert.Null(await _pay.ProcessAsync(TenantA, tx));
        // Khách chuyển thêm lần nữa: cần hoàn tiền.
        Assert.Equal(CarWashPaymentResult.LuotKhongCho, await _pay.ProcessAsync(TenantA, Tx(ma, 30000)));
        Assert.Equal(1, await ZaloAsync());
    }

    [Fact]
    public async Task Wrong_money_account_or_tenant_never_starts_machine()
    {
        await PollAsync();
        var ma = await RequestAsync();

        Assert.Equal(CarWashPaymentResult.ThieuTien, await _pay.ProcessAsync(TenantA, Tx(ma, 29000)));
        Assert.Equal(CarWashPaymentResult.KhacTaiKhoan, await _pay.ProcessAsync(TenantA, Tx(ma, 30000, tk: "111")));
        Assert.Equal(CarWashPaymentResult.KhongCoMa, await _pay.ProcessAsync(TenantA, Tx("tien nha", 30000)));
        Assert.Null(await _pay.ProcessAsync(TenantA, Tx(ma, 30000, vao: false)));
        // Chủ B không kích hoạt được lượt của chủ A.
        Assert.Equal(CarWashPaymentResult.KhongThayLuot, await _pay.ProcessAsync(TenantB, Tx(ma, 30000)));

        Assert.Equal(IotPollCommandKind.Idle, (await PollAsync()).Kind);
        var s = await SessionAsync(ma);
        Assert.Null(s.NhanTienLuc);
        Assert.Contains("còn thiếu", s.LyDoLoi);
    }

    [Fact]
    public async Task Virtual_account_number_is_accepted()
    {
        await PollAsync();
        var ma = await RequestAsync();
        Assert.Equal(CarWashPaymentResult.DaKhop, await _pay.ProcessAsync(TenantA, Tx(ma, 30000, tk: "111", phu: Tk)));
    }

    [Fact]
    public async Task Paid_while_bay_offline_is_kept_and_customer_can_start_later()
    {
        await PollAsync();
        var ma = await RequestAsync();
        _clock.Advance(TimeSpan.FromMinutes(1)); // mất mạng

        Assert.Equal(CarWashPaymentResult.DaKhop, await _pay.ProcessAsync(TenantA, Tx(ma, 30000)));
        var st = await _wash.GetCustomerSessionStatusAsync(TenantA, null, ma);
        Assert.True(st!.CoTheBatMay);
        Assert.Contains("ngoại tuyến", st.LyDoLoi);

        // Quá 15 phút vẫn không bị hủy vì đã trả tiền.
        _clock.Advance(TimeSpan.FromMinutes(20));
        await _wash.CleanupExpiredAsync();
        await PollAsync();
        Assert.False((await _wash.StartPaidByCustomerAsync(TenantB, null, ma)).Ok);
        Assert.True((await _wash.StartPaidByCustomerAsync(TenantA, null, ma)).Ok);
        Assert.Equal(IotPollCommandKind.Start, (await PollAsync()).Kind);
    }

    [Fact]
    public async Task Machine_not_answering_allows_retry_and_points_are_charged_once()
    {
        await _wallet.EarnAsync(Khach, TenantA, 10, SourceModule.Loyalty, "P1");
        await PollAsync();
        var ma = await RequestAsync(Khach, diem: true);
        Assert.Equal(CarWashPaymentResult.DaKhop, await _pay.ProcessAsync(TenantA, Tx(ma, 20000)));

        // Máy không ACK trong 8 giây → lượt quá hạn, điểm trả lại, tiền vẫn còn.
        _clock.Advance(TimeSpan.FromSeconds(10));
        await _wash.CleanupExpiredAsync();
        Assert.Equal(CarWashSessionStatus.QuaHan, (await SessionAsync(ma)).TrangThai);
        Assert.Equal(10, await _wallet.GetAvailableAsync(Khach, TenantA));
        var st = await _wash.GetCustomerSessionStatusAsync(TenantA, Khach, ma);
        Assert.True(st!.CoTheBatMay);
        Assert.False(st.DaKetThuc);

        Assert.False((await _wash.StartPaidByCustomerAsync(TenantA, null, ma)).Ok); // người khác
        var again = await _wash.StartPaidByCustomerAsync(TenantA, Khach, ma);
        Assert.True(again.Ok, again.Error);
        Assert.True((await _wash.HandleAckAsync(Bay, ma, true, null)).Allow);
        Assert.Equal(0, await _wallet.GetAvailableAsync(Khach, TenantA));

        await _wash.HandleDoneAsync(Bay, ma, true, null);
        Assert.False((await _wash.StartPaidByCustomerAsync(TenantA, Khach, ma)).Ok); // rửa xong không bật lại được
    }

    [Fact]
    public async Task Money_after_request_expired_goes_to_owner()
    {
        await PollAsync();
        var ma = await RequestAsync();
        _clock.Advance(TimeSpan.FromMinutes(16));
        await _wash.CleanupExpiredAsync();
        await PollAsync();

        Assert.Equal(CarWashPaymentResult.LuotKhongCho, await _pay.ProcessAsync(TenantA, Tx(ma, 30000)));
        Assert.Equal(IotPollCommandKind.Idle, (await PollAsync()).Kind);
        Assert.Equal(1, await ZaloAsync());
        await using var db = _dbf.Create();
        Assert.True(CarWashPaymentRules.CanXuLy(await db.CarWashPayments.Include(p => p.Session).SingleAsync()));
    }

    [Fact]
    public async Task Auto_payment_is_promised_only_after_sepay_has_called()
    {
        await PollAsync();
        var ma = await RequestAsync();
        Assert.False((await _wash.GetCustomerSessionStatusAsync(TenantA, null, ma))!.TuNhanTien);
        using var doc = JsonDocument.Parse("""{"id":0,"accountNumber":"1017588888","subAccount":"","code":null,"content":"test","transferType":"in","transferAmount":5000,"transactionDate":"2026-12-16 10:00:00"}""");
        Assert.Equal(CarWashPaymentResult.KhacTaiKhoan, await _pay.ProcessAsync(TenantA, CarWashPaymentService.Parse(doc.RootElement)!));
        Assert.True((await _wash.GetCustomerSessionStatusAsync(TenantA, null, ma))!.TuNhanTien);
    }

    [Fact]
    public async Task Unrelated_transfers_are_deleted_after_30_days()
    {
        await _pay.ProcessAsync(TenantA, Tx("tien nha", 5000));
        _clock.Advance(TimeSpan.FromDays(31));
        await _pay.ProcessAsync(TenantA, Tx("tien dien", 6000));
        await using var db = _dbf.Create();
        Assert.Equal(6000, (await db.CarWashPayments.SingleAsync()).SoTien);
    }
}
