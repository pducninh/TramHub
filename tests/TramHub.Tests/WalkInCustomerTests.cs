using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.CarWash;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.CarWash;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Data.Reports;
using TramHub.Infrastructure.Data.Security;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Khách không có xe điện (mở tài khoản không cần phiếu sạc), thu tiền rửa xe tại quầy, hạn mức bật thử và chốt ca tiền mặt.</summary>
public class WalkInCustomerTests
{
    private const int Chu = 1, ChuKhac = 2, Tram = 10, Khoang = 9101, Khach = 100, Goi = 4;
    private const string Nv = "nv-1", NvHai = "nv-2";
    private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase("walkin-" + Guid.NewGuid())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
    private readonly SystemDbFactory _dbf;
    private readonly WalletService _wallet;
    private readonly CarWashService _wash;
    private readonly FakeZaloApi _api = new();
    private readonly ZaloSecretProtector _secrets = new(new EphemeralDataProtectionProvider());

    public WalkInCustomerTests()
    {
        _dbf = new SystemDbFactory(_options);
        using var db = _dbf.Create();
        db.Tenants.AddRange(new Tenant { Id = Chu, Ten = "Chủ", EnableCarWashIoT = true, EnablePos = true }, new Tenant { Id = ChuKhac, Ten = "Chủ khác" });
        db.Stations.Add(new Station { Id = Tram, TenantId = Chu, MaTram = "C.W1", TenTram = "Trạm" });
        db.Customers.Add(new Customer { Id = Khach, SoDienThoai = "0901234567" });
        db.CarWashBays.Add(new CarWashBay
        {
            Id = Khoang, TenantId = Chu, StationId = Tram, MaThietBi = "CW-W-01", TenKhoang = "Khoang 1",
            DeviceSecretHash = "x", DangHoatDong = true, LanCuoiOnline = DateTime.Now,
        });
        db.CarWashPackages.Add(new CarWashPackage { Id = Goi, TenantId = Chu, TenGoi = "Rửa nhanh", ThoiLuongGiay = 60, GiaTien = 30000, DangMo = true });
        db.CarWashSettings.Add(new CarWashSetting { TenantId = Chu, ChoPhepThanhToanHonHop = true, GiaTriMotDiemVnd = 1000 });
        db.ZaloOas.Add(new ZaloOa { Id = 1, TenantId = Chu, Ten = "OA", OaId = "111", AppId = "900", AccessTokenMaHoa = _secrets.Protect("tok") });
        db.SaveChanges();

        var opt = new CarWashOptions();
        _wallet = new WalletService(_dbf, TimeProvider.System);
        _wash = new CarWashService(_dbf, _wallet, new HttpPollingCarWashDispatcher(_dbf, TimeProvider.System, opt), opt, TimeProvider.System,
            NullLogger<CarWashService>.Instance, pollCache: new CarWashPollCache(TimeSpan.Zero));
    }

    private Task<CarWashStartResult> ThuTienAsync(string? sdt = null, bool diem = false, int? xacMinh = null, bool ck = false, string nv = Nv, string? ghiChu = null) =>
        _wash.StartPaidAtCounterAsync(Chu, Khoang, Goi, ck, sdt, diem, "Nhân viên A", khachDaXacMinhId: xacMinh, nguoiThuId: nv, ghiChuKhach: ghiChu);

    private async Task ChayXongAsync(CarWashStartResult r, bool ok = true)
    {
        Assert.True(r.Ok, r.Error);
        Assert.True((await _wash.HandleAckAsync(Khoang, r.MaLuot, ok: true, reason: null)).Allow);
        Assert.True(await _wash.HandleDoneAsync(Khoang, r.MaLuot, ok, ok ? null : "Hỏng bơm"));
    }

    // ------------------------------------------------------------ thu tiền tại quầy

    [Fact]
    public async Task Walk_in_without_account_can_wash_with_a_note()
    {
        await ChayXongAsync(await ThuTienAsync(ghiChu: "  51K-123.45 "));
        await using var db = _dbf.Create();
        var s = await db.CarWashSessions.SingleAsync();
        Assert.Null(s.CustomerId);
        Assert.Equal("51K-123.45", s.GhiChu);
        Assert.Equal((CarWashPaymentMethod.TienMat, 30000m, Nv), (s.HinhThucThanhToan, s.SoTien, s.NguoiThuId));
        Assert.Equal(1, await db.Customers.CountAsync());
    }

    [Fact]
    public async Task Points_at_the_counter_need_the_verified_customer()
    {
        await _wallet.EarnAsync(Khach, Chu, 10, SourceModule.Loyalty, "P1");
        foreach (var xacMinh in new int?[] { null, 999 })
        {
            var r = await ThuTienAsync("0901234567", diem: true, xacMinh: xacMinh);
            Assert.False(r.Ok);
            Assert.Contains("OTP", r.Error);
        }
        Assert.Equal(10, await _wallet.GetAvailableAsync(Khach, Chu));
        await ChayXongAsync(await ThuTienAsync("0901234567", diem: true, xacMinh: Khach));
        Assert.Equal(0, await _wallet.GetAvailableAsync(Khach, Chu));
    }

    [Fact]
    public async Task Typed_phone_opens_an_account_only_for_a_new_number()
    {
        await ChayXongAsync(await ThuTienAsync("0901234567"));
        await ChayXongAsync(await ThuTienAsync("0988777666"));
        await using var db = _dbf.Create();
        var moi = await db.Customers.SingleAsync(c => c.SoDienThoai == "0988777666");
        Assert.Equal(Chu, moi.TaoTaiTenantId);
        Assert.Equal([Khach, moi.Id], (await db.CarWashSessions.OrderBy(s => s.Id).ToListAsync()).Select(s => s.CustomerId!.Value));
        Assert.False((await ThuTienAsync("123")).Ok);
    }

    // ------------------------------------------------------------ bật thử

    [Fact]
    public async Task Test_run_is_short_and_limited_per_day_for_staff()
    {
        Assert.False((await _wash.StartManualAsync(Chu, Khoang, 3600, "Bật thử", "NV", gioiHanSoLan: true)).Ok);
        Assert.False((await _wash.StartManualAsync(Chu, Khoang, 31, "Bật thử", "Chủ")).Ok);
        for (var i = 0; i < CarWashTestRules.SoLanMoiNgay; i++)
            await ChayXongAsync(await _wash.StartManualAsync(Chu, Khoang, 30, "Bật thử", "NV", gioiHanSoLan: true));
        Assert.False((await _wash.StartManualAsync(Chu, Khoang, 30, "Bật thử", "NV", gioiHanSoLan: true)).Ok);
        await using (var db = _dbf.Create())
            Assert.Contains("bật thử", (await db.ZaloOutbounds.SingleAsync(o => o.DoiTuong == ZaloRecipientKind.ChuDauTu)).NoiDung); // báo đúng một lần
        await ChayXongAsync(await _wash.StartManualAsync(Chu, Khoang, 30, "Bật thử", "Chủ")); // chủ trạm không bị giới hạn số lần
    }

    // ------------------------------------------------------------ chốt ca

    private AppDbContext Db(int tenant = Chu) => new(_options, new FixedTenantContext(tenant));

    [Fact]
    public async Task Shift_counts_only_own_cash_and_never_twice()
    {
        await ChayXongAsync(await ThuTienAsync());
        await ChayXongAsync(await ThuTienAsync(ck: true));           // chuyển khoản: không giữ tiền mặt
        await ChayXongAsync(await ThuTienAsync(nv: NvHai));
        await ChayXongAsync(await ThuTienAsync(), ok: false);        // hỏng giữa chừng: để riêng
        await using (var db = _dbf.Create())
        {
            db.PosShops.AddRange(new PosShop { Id = 1, TenantId = Chu, StationId = Tram, Ten = "Của trạm", LaCuaChuTram = true },
                new PosShop { Id = 2, TenantId = Chu, StationId = Tram, Ten = "Chủ khác" });
            PosOrder Don(string so, int? quan, decimal tien, PosOrderStatus tt = PosOrderStatus.DaThanhToan) => new()
            {
                TenantId = Chu, StationId = Tram, SoHoaDon = so, ShopId = quan, TienMat = tien, TrangThai = tt, NguoiThuId = Nv, NguoiThu = "Nhân viên A", ThanhToanLuc = DateTime.Now,
            };
            db.PosOrders.AddRange(Don("A", null, 20000), Don("B", 1, 5000), Don("C", 2, 99000), Don("D", null, 70000, PosOrderStatus.DaHuy));
            await db.SaveChangesAsync();
        }

        await using var dbT = Db();
        var giu = Assert.Single(await CashShifts.HoldersAsync(dbT, Nv));
        Assert.Equal((55000m, 30000m, 4), (giu.PhaiNop, giu.DungGiuaChung, giu.Items.Count));
        Assert.Equal(2, (await CashShifts.HoldersAsync(dbT)).Count);

        // Số trên trang đã cũ, hoặc lệch mà không ghi lý do → từ chối, không đánh dấu khoản nào.
        Assert.False((await CashShifts.SubmitAsync(dbT, Nv, "A", 50000, 50000, null, null, DateTime.Now)).Ok);
        Assert.False((await CashShifts.SubmitAsync(dbT, Nv, "A", 55000, 50000, " ", null, DateTime.Now)).Ok);

        var nop = await CashShifts.SubmitAsync(dbT, Nv, "A", 55000, 50000, "Trả lại khách 5.000", null, DateTime.Now);
        Assert.True(nop.Ok, nop.Error);
        Assert.Equal((-5000m, 30000m, CashHandoverStatus.ChoNhan), (nop.Value!.ChenhLech, nop.Value.TienDungGiuaChung, nop.Value.TrangThai));
        Assert.Empty(await CashShifts.HoldersAsync(dbT, Nv));
        Assert.False((await CashShifts.SubmitAsync(dbT, Nv, "A", 55000, 55000, null, null, DateTime.Now)).Ok);
        Assert.Equal(30000m, Assert.Single(await CashShifts.HoldersAsync(dbT)).PhaiNop); // tiền của người khác còn nguyên

        Assert.False((await CashShifts.ConfirmAsync(dbT, nop.Value.Id, 40000, null, "Chủ", DateTime.Now)).Ok);
        Assert.True((await CashShifts.ConfirmAsync(dbT, nop.Value.Id, 50000, null, "Chủ", DateTime.Now)).Ok);
        Assert.False((await CashShifts.ConfirmAsync(dbT, nop.Value.Id, 50000, null, "Chủ", DateTime.Now)).Ok);
    }

    [Fact]
    public async Task Shift_is_isolated_by_tenant()
    {
        await ChayXongAsync(await ThuTienAsync());
        await using (var khac = Db(ChuKhac))
        {
            Assert.Empty(await CashShifts.HoldersAsync(khac));
            Assert.False((await CashShifts.SubmitAsync(khac, Nv, "A", 30000, 30000, null, null, DateTime.Now)).Ok);
        }
        long id;
        await using (var db = Db())
            id = (await CashShifts.SubmitAsync(db, Nv, "A", 30000, 30000, null, null, DateTime.Now)).Value!.Id;
        await using (var khac = Db(ChuKhac))
            Assert.False((await CashShifts.ConfirmAsync(khac, id, 30000, null, "X", DateTime.Now)).Ok);
    }

    // ------------------------------------------------------------ mở tài khoản

    [Fact]
    public async Task Signup_never_touches_an_existing_account_and_protects_it_from_other_tenants()
    {
        await using var db = _dbf.Create();
        var co = await CustomerSignup.CreateAsync(db, "0901 234 567", "Tên khác", Chu);
        Assert.True(co.DaCo);
        Assert.Null(co.Customer!.HoTen);
        Assert.Null(co.Customer.TaoTaiTenantId);

        var moi = await CustomerSignup.CreateAsync(db, "0977000111", " An ", Chu);
        Assert.Equal(("An", (int?)Chu, false), (moi.Customer!.HoTen, moi.Customer.TaoTaiTenantId, moi.DaCo));
        Assert.True(await StaffCustomerReset.UsedByOtherTenantAsync(db, moi.Customer.Id, ChuKhac));
        Assert.False(await StaffCustomerReset.UsedByOtherTenantAsync(db, moi.Customer.Id, Chu));
        Assert.NotNull((await CustomerSignup.CreateAsync(db, "12", null, Chu)).Loi);
    }

    [Theory]
    [InlineData("đăng ký", null)]
    [InlineData("DANG KY 0912.345.678", "0912345678")]
    [InlineData("tạo tài khoản", null)]
    public void Register_command(string text, string? phone)
    {
        var c = ZaloCommandParser.Parse(text);
        Assert.Equal((ZaloCommandKind.DangKy, phone), (c.Kind, c.Value));
    }

    [Fact]
    public void Other_sentences_are_not_register() => Assert.Equal(ZaloCommandKind.Khac, ZaloCommandParser.Parse("đăng ký xe ở đâu").Kind);

    private async Task NhanAsync(string text, string user = "u1")
    {
        await using var db = _dbf.Create();
        var ev = new { event_name = "user_send_text", sender = new { id = user }, recipient = new { id = "111" }, message = new { text, msg_id = Guid.NewGuid().ToString() } };
        var inbound = new ZaloInbound { ZaloOaId = 1, SuKien = "x", NoiDungJson = JsonSerializer.Serialize(ev), NhanLuc = DateTime.Now };
        db.ZaloInbounds.Add(inbound);
        await db.SaveChangesAsync();
        var zo = new ZaloOptions { PublicUrl = "https://evs.test", WorkerEnabled = false, GioYenLang = false };
        var storage = new StorageOptions { Root = Path.Combine(Path.GetTempPath(), "walkin") };
        var sender = new ZaloSender(_api, new ZaloTokenService(_api, _secrets, NullLogger<ZaloTokenService>.Instance), zo);
        await new ZaloConversationService(_dbf, sender, new FakeReader(), new ClaimService(_dbf, storage, NullLogger<ClaimService>.Instance),
            new DriverChargeService(_dbf, new FakeReader(), storage, NullLogger<DriverChargeService>.Instance), new RedemptionService(_dbf), zo, storage, NullLogger<ZaloConversationService>.Instance).ProcessAsync(db, inbound);
    }

    [Fact]
    public async Task Zalo_register_creates_and_links_after_consent()
    {
        await NhanAsync("đăng ký");
        Assert.Contains("SỐ ĐIỆN THOẠI", _api.LastText);
        await NhanAsync("0966555444");
        Assert.Contains("0966555444", _api.LastText);                 // hiện đủ số để soát
        Assert.Contains("/quyen-rieng-tu", _api.LastText);
        await using (var db = _dbf.Create()) Assert.False(await db.Customers.AnyAsync(c => c.SoDienThoai == "0966555444"));
        await NhanAsync("1");
        Assert.Contains("Đã mở tài khoản", _api.LastText);
        await using (var db = _dbf.Create())
        {
            var c = await db.Customers.SingleAsync(x => x.SoDienThoai == "0966555444");
            Assert.Equal(Chu, c.TaoTaiTenantId);
            Assert.Equal(c.Id, (await db.ZaloFollowers.SingleAsync()).CustomerId);
        }
        await NhanAsync("dang ky");
        Assert.Contains("đã liên kết", _api.LastText);
    }

    [Fact]
    public async Task Zalo_register_never_links_an_existing_number()
    {
        await NhanAsync("dang ky 0901234567");
        Assert.Contains("đã có tài khoản", _api.LastText);
        await NhanAsync("1");

        // Số vừa được nơi khác mở trong lúc khách chưa kịp đồng ý.
        await NhanAsync("dang ky 0966555444", "u2");
        await using (var db = _dbf.Create()) await CustomerSignup.CreateAsync(db, "0966555444", null, ChuKhac);
        await NhanAsync("1", "u2");
        Assert.Contains("đã có tài khoản", _api.LastText);
        await using (var db = _dbf.Create()) Assert.All(await db.ZaloFollowers.ToListAsync(), f => Assert.Null(f.CustomerId));
    }

    [Fact]
    public void Database_conflicts_are_recognised_even_when_wrapped()
    {
        Assert.True(DbConflicts.IsConflict(new InvalidOperationException("transient", new DbUpdateException("deadlock"))));
        Assert.True(DbConflicts.IsConflict(new DbUpdateException("trùng chỉ mục")));
        Assert.False(DbConflicts.IsConflict(new InvalidOperationException("lỗi mã")));
    }

    [Fact]
    public async Task Zalo_register_can_be_cancelled_and_limits_probing()
    {
        await NhanAsync("dang ky 0966555444");
        await NhanAsync("0");
        Assert.Contains("Đã thôi", _api.LastText);
        for (var i = 0; i < 5; i++) await NhanAsync("dang ky 090123456" + i);
        Assert.Contains("quá nhiều lần", _api.LastText);
    }
}
