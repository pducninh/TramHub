using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Fleet;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Data.Security;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared;

namespace TramHub.Tests;

public class DriverChargeRulesTests
{
    private static readonly DateTime Gui = new(2026, 12, 20, 10, 0, 0);
    private static readonly DateTime ExcelDen = Gui.AddHours(2);
    private static readonly HashSet<string> KhongAi = [];
    private static readonly HashSet<long> KhongNhan = [];

    private static DriverSession S(long id, decimal kwh, int dungTruocPhut = 5, int rutTruocPhut = 3, bool thieu = false) =>
        new(id, "p" + id, Gui.AddHours(-3), Gui.AddMinutes(-dungTruocPhut), Gui.AddMinutes(-rutTruocPhut), kwh, thieu);

    [Fact]
    public void Exactly_one_matching_session_is_taken()
    {
        var m = DriverChargeRules.Match(Gui, 35.9m, null, false, [S(1, 35.98m), S(2, 18.3m)], ExcelDen, KhongAi, KhongNhan);
        Assert.Equal((DriverChargeStatus.ChoCongDiem, 1L), (m.Status, m.Session!.Id));
    }

    [Fact]
    public void Ambiguous_or_uncertain_goes_to_staff()
    {
        Assert.Equal(DriverChargeStatus.CanChon, DriverChargeRules.Match(Gui, 36m, null, false, [S(1, 35.98m), S(2, 36.1m)], ExcelDen, KhongAi, KhongNhan).Status);
        Assert.Equal(DriverChargeStatus.CanChon, DriverChargeRules.Match(Gui, 34.5m, null, false, [S(1, 35.98m)], ExcelDen, KhongAi, KhongNhan).Status);
        Assert.Equal(DriverChargeStatus.CanChon, DriverChargeRules.Match(Gui, 35.98m, null, true, [S(1, 35.98m)], ExcelDen, KhongAi, KhongNhan).Status);
        Assert.Equal(DriverChargeStatus.CanChon, DriverChargeRules.Match(Gui, 35.98m, null, false, [S(1, 0, thieu: true)], ExcelDen, KhongAi, KhongNhan).Status);
        Assert.Equal(DriverChargeStatus.CanChon, DriverChargeRules.Match(Gui, 35.98m, null, false, [S(1, 35.98m)], ExcelDen, KhongAi, new HashSet<long> { 1 }).Status);
    }

    [Fact]
    public void Waits_while_excel_is_older_than_the_photo()
    {
        Assert.Equal(DriverChargeStatus.ChoDoiSoat, DriverChargeRules.Match(Gui, 35.98m, null, false, [S(1, 35.98m)], Gui.AddMinutes(-1), KhongAi, KhongNhan).Status);
        Assert.Equal(DriverChargeStatus.ChoDoiSoat, DriverChargeRules.Match(Gui, 35.98m, null, false, [], ExcelDen, KhongAi, KhongNhan).Status);
        Assert.Equal(DriverChargeStatus.KhongThay, DriverChargeRules.Match(Gui, 35.98m, null, false, [], Gui.AddDays(2), KhongAi, KhongNhan).Status);
    }

    [Fact]
    public void App_receipt_wins() =>
        Assert.Equal(DriverChargeStatus.NhuongUngDung, DriverChargeRules.Match(Gui, 35.98m, null, false, [S(1, 35.98m)], ExcelDen, new HashSet<string> { "p1" }, KhongNhan).Status);

    [Theory]
    [InlineData(29, 29, true)]     // 29 phút sau khi rút
    [InlineData(31, 31, false)]    // quá 30 phút
    [InlineData(120, 10, true)]    // sạc xong từ lâu nhưng mới rút sạc
    [InlineData(-9, -9, true)]     // đồng hồ lệch
    [InlineData(-11, -20, false)]  // còn đang sạc
    public void Photo_must_be_taken_around_the_end(int dung, int rut, bool ok) =>
        Assert.Equal(ok, DriverChargeRules.InWindow(Gui, S(1, 30, dung, rut)));

    [Theory]
    [InlineData("18.422", 18.422)]
    [InlineData("18,422 kWh", 18.422)]
    [InlineData("35,98", 35.98)]
    [InlineData("7", 7.0)]
    public void Charger_separator_is_always_decimal(string s, double kwh) => Assert.Equal((decimal)kwh, ChargerScreenPrompt.ParseKwh(s));

    [Fact]
    public void Charging_minutes_separate_sessions_with_the_same_kwh()
    {
        DriverSession P(long id, int phut) => new(id, "p" + id, Gui.AddMinutes(-5 - phut), Gui.AddMinutes(-5), Gui.AddMinutes(-3), 18.42m, false);
        DriverMatch M(int? phut, params DriverSession[] s) => DriverChargeRules.Match(Gui, 18.422m, phut, false, s, ExcelDen, KhongAi, KhongNhan);
        Assert.Equal((DriverChargeStatus.ChoCongDiem, 2L), (M(34, P(1, 60), P(2, 35)).Status, M(34, P(1, 60), P(2, 35)).Session!.Id));
        Assert.Equal(DriverChargeStatus.CanChon, M(34, P(1, 33), P(2, 35)).Status);
        Assert.Equal(DriverChargeStatus.CanChon, M(null, P(1, 60), P(2, 35)).Status);
        Assert.Equal(DriverChargeStatus.ChoCongDiem, M(34, P(1, 60)).Status);   // chỉ một phiên thì thời gian không cản
    }

    private static readonly DateTime Cam = Gui.AddDays(-2);
    private static DriverSession L(long id, decimal kwh, int lechPhut = 0, bool thieu = false) =>
        new(id, "p" + id, Cam.AddMinutes(lechPhut), Cam.AddMinutes(40), Cam.AddMinutes(45), kwh, thieu);
    private static DriverMatch History(decimal kwh, DateTime? den, DriverSession[] s, string? ma = null, IReadOnlySet<string>? daTich = null, bool kiemTra = false) =>
        DriverChargeRules.Match(Gui, kwh, 40, kiemTra, s, den, daTich ?? KhongAi, KhongNhan, Cam, ma);

    [Fact]
    public void History_photo_is_matched_by_plug_in_time_not_by_sending_time()
    {
        // Gửi sau 2 ngày vẫn khớp, kể cả khi Excel cũ hơn lúc gửi.
        var m = History(18.42m, Cam.AddHours(3), [L(1, 18.42m, 1), L(2, 18.42m, 9), L(3, 30m)]);
        Assert.Equal((DriverChargeStatus.ChoCongDiem, 1L), (m.Status, m.Session!.Id));

        Assert.Equal(DriverChargeStatus.CanChon, History(18.42m, ExcelDen, [L(1, 18.42m), L(2, 18.5m, 1)]).Status);      // hai lượt giống hệt
        Assert.Equal(DriverChargeStatus.CanChon, History(18.42m, ExcelDen, [L(1, 18.42m, 10)]).Status);                  // lệch giờ
        Assert.Equal(DriverChargeStatus.CanChon, History(18.42m, ExcelDen, [L(1, 20m)]).Status);                         // lệch kWh
        Assert.Equal(DriverChargeStatus.CanChon, History(18.42m, ExcelDen, [L(1, 0, thieu: true)]).Status);
        Assert.Equal(DriverChargeStatus.CanChon, History(18.42m, ExcelDen, [L(1, 18.42m)], kiemTra: true).Status);
        Assert.Equal(DriverChargeStatus.ChoDoiSoat, History(18.42m, Cam.AddHours(3), [L(1, 20m)]).Status);               // Excel chưa đủ mới: chưa kết luận
        Assert.Equal(DriverChargeStatus.ChoDoiSoat, History(18.42m, null, []).Status);
        Assert.Equal(DriverChargeStatus.KhongThay, History(18.42m, Gui.AddDays(2), [L(1, 18.42m, 31)]).Status);
        Assert.Equal(DriverChargeStatus.NhuongUngDung, History(18.42m, ExcelDen, [L(1, 18.42m)], daTich: new HashSet<string> { "p1" }).Status);
    }

    [Fact]
    public void Service_code_on_history_photo_must_agree_with_the_session()
    {
        Assert.Equal(DriverChargeStatus.ChoCongDiem, History(18.42m, ExcelDen, [L(1, 18.42m)], "p1").Status);
        Assert.Equal(DriverChargeStatus.CanChon, History(18.42m, ExcelDen, [L(1, 18.42m)], "p9").Status);
        var p = new DriverCharge { AnhMaPhien = "p1" };
        Assert.Equal(Cam, DriverChargeRules.CongDiemTu(p, "p1", Cam));
        Assert.True(DriverChargeRules.CongDiemTu(p, "p2", Cam) > Cam.AddDays(ClaimRules.HanGuiNgay));
    }

    [Fact]
    public void History_photo_problems_are_told_at_once()
    {
        ChargerScreen A(DateTime? cam, decimal? kwh = 18m, bool dangSac = false) => new(true, dangSac, kwh, null) { LaLichSu = true, BatDau = cam };
        Assert.Null(DriverChargeRules.CheckHistory(A(Cam), Gui));
        Assert.Contains("chưa rõ", DriverChargeRules.CheckHistory(A(null), Gui));
        Assert.Contains("chưa rõ", DriverChargeRules.CheckHistory(A(Cam, null), Gui));
        Assert.Contains("chưa xong", DriverChargeRules.CheckHistory(A(Cam, dangSac: true), Gui));
        Assert.Contains("quá 7 ngày", DriverChargeRules.CheckHistory(A(Gui.AddDays(-8)), Gui));
        Assert.Contains("không hợp lệ", DriverChargeRules.CheckHistory(A(Gui.AddHours(1)), Gui));
    }

    [Fact]
    public void Screen_json_is_parsed_strictly()
    {
        // Trụ VinFast thật: "Hoàn thành sạc", 100%, 18.422kWh, 0h34min.
        Assert.Equal(new ChargerScreen(true, false, 18.422m, 34),
            ChargerScreenPrompt.Parse("```json\n{\"la_man_hinh_sac\":true,\"da_xong\":true,\"so_kwh\":18.422,\"so_phut\":34}\n```"));
        Assert.Equal(18.422m, ChargerScreenPrompt.Parse("{\"la_man_hinh_sac\":true,\"so_kwh\":\"18.422kWh\"}")!.Kwh);
        Assert.Null(ChargerScreenPrompt.Parse("{\"la_man_hinh_sac\":true,\"so_kwh\":18422}")!.Kwh);   // số vô lý = chưa đọc được
        Assert.True(ChargerScreenPrompt.Parse("{\"la_man_hinh_sac\":true,\"da_xong\":false,\"so_kwh\":5}")!.DangSac);
        Assert.Equal(new ChargerScreen(false, false, null, null), ChargerScreenPrompt.Parse("{\"la_man_hinh_sac\":false,\"da_xong\":null,\"so_kwh\":null,\"so_phut\":null}"));
        Assert.Null(ChargerScreenPrompt.Parse("{}"));

        // Lịch sử sạc mục "Sạc xe - GSM": không có mã dịch vụ, số điện ghi đơn vị KW, sạc qua nửa đêm.
        var ls = ChargerScreenPrompt.Parse("{\"la_man_hinh_sac\":false,\"la_lich_su_sac\":true,\"da_xong\":true,\"so_kwh\":\"60 KW\",\"so_phut\":null," +
            "\"ngay\":\"12/10/2026\",\"gio_cam\":\"23:40\",\"gio_rut\":\"00:20\",\"dia_chi\":\"Tran Khat Chan Station\",\"ma_dich_vu\":null}")!;
        Assert.Equal((true, true, 60m, 40, new DateTime(2026, 10, 12, 23, 40, 0), (string?)null), (ls.LaManHinh, ls.LaLichSu, ls.Kwh!.Value, ls.Phut!.Value, ls.BatDau!.Value, ls.MaPhien));
        Assert.Null(ChargerScreenPrompt.Parse("xin lỗi"));
    }
}

/// <summary>Tài xế không có ứng dụng VinFast: gửi ảnh trụ → dò phiên trong Excel → chờ 7 ngày → cộng điểm.</summary>
public class DriverChargeFlowTests : IDisposable
{
    private const string TaiXe = "0912345678";
    private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
        .Options;
    private readonly StorageOptions _storage = new() { Root = Path.Combine(Path.GetTempPath(), "evs-taixe-" + Guid.NewGuid().ToString("N")) };
    private readonly SystemDbFactory _dbf;
    private readonly FakeReader _reader = new() { Screen = Man(35.9m) };
    private readonly FakeZaloApi _api = new();
    private readonly ZaloSecretProtector _secrets = new(new EphemeralDataProtectionProvider());
    private readonly DateTime _start = TestIds.Sec(DateTime.Now.AddHours(-1));
    private byte _seed;

    public DriverChargeFlowTests()
    {
        Directory.CreateDirectory(_storage.TempDir);
        _dbf = new SystemDbFactory(_options);
        using var db = _dbf.Create();
        db.Tenants.AddRange(new Tenant { Id = 1, Ten = "Chủ A" }, new Tenant { Id = 2, Ten = "Chủ B" });
        db.Stations.AddRange(
            new Station { Id = 10, TenantId = 1, MaTram = "C.A1", TenTram = "Trạm Một" },
            new Station { Id = 11, TenantId = 1, MaTram = "C.A2", TenTram = "Trạm Hai", TenNhanDien = "Trạm Hai Long Biên" },
            new Station { Id = 20, TenantId = 2, MaTram = "C.B1", TenTram = "Trạm Chủ B" });
        db.FleetCompanies.Add(new FleetCompany
        {
            Id = 1, TenantId = 1, Ten = "Xe dịch vụ", HeSoDiem = 1.5m, ChoGuiAnhTru = true,
            Drivers = [new FleetDriver { TenantId = 1, SoDienThoai = TaiXe, HoTen = "Tài xế A" }],
        });
        db.ZaloOas.Add(new ZaloOa { Id = 1, Ten = "TramHub", OaId = "111", AppId = "900", AccessTokenMaHoa = _secrets.Protect("tok") });
        db.SaveChanges();
    }

    public void Dispose()
    {
        try { Directory.Delete(_storage.Root, true); } catch { /* bỏ qua */ }
    }

    private static ScreenReadResult Man(decimal? kwh, bool laManHinh = true, bool dangSac = false) => new(new ChargerScreen(laManHinh, dangSac, kwh, 34), "Test", "m");
    private DriverChargeService Service() => new(_dbf, _reader, _storage, NullLogger<DriverChargeService>.Instance);
    private byte[] NewImage() => [0xFF, 0xD8, 0xFF, ++_seed, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13];

    private Task<DriverChargeResult> SendAsync(string phone = TaiXe, int tram = 10, byte[]? image = null) =>
        Service().SubmitAsync(new DriverChargeSubmission { Phone = phone, StationId = tram, Image = image ?? NewImage() });

    /// <summary>Nhập Excel có phiên của tài xế (vừa sạc xong) và một phiên bắt đầu sau lúc gửi ảnh.</summary>
    private async Task ImportAsync(decimal kwh = 35.98m)
    {
        var parsed = new SessionParseResult();
        parsed.Rows.Add(new SessionRow { RowNumber = 2, MaPhien = TestIds.For(_start), MaTram = "C.A1", BatDau = _start, Dung = DateTime.Now.AddMinutes(-2), KetThuc = DateTime.Now.AddMinutes(-1), Kwh = kwh });
        var sau = TestIds.Sec(DateTime.Now.AddMinutes(5));
        parsed.Rows.Add(new SessionRow { RowNumber = 3, MaPhien = TestIds.For(sau, "aaaaaaaaaaaaaaaa"), MaTram = "C.A1", BatDau = sau, Kwh = 10 });
        var ctx = new FixedTenantContext(1, userId: "u", userName: "Chủ");
        await using var db = new AppDbContext(_options, ctx);
        await new SessionImportService(db, ctx).ImportRowsAsync(parsed, "phien.xlsx", "sha");
    }

    private Task<int> SettleAsync(double ngay) => DriverChargeReconciler.SettleAsync(_dbf, DateTime.Now.AddDays(ngay), NullLogger.Instance);

    private async Task<DriverCharge> PhieuAsync()
    {
        await using var db = _dbf.Create();
        return await db.DriverCharges.SingleAsync();
    }

    [Fact]
    public async Task Points_are_credited_once_after_seven_days_with_excel_kwh()
    {
        Assert.Null((await SendAsync()).Loi);
        await ImportAsync();
        Assert.Equal(DriverChargeStatus.ChoCongDiem, (await PhieuAsync()).TrangThai);

        Assert.Equal(0, await SettleAsync(6));
        await using (var db = _dbf.Create()) Assert.Empty(await db.PointLedgers.ToListAsync());

        Assert.Equal(1, await SettleAsync(7.1));
        Assert.Equal(0, await SettleAsync(8));
        await using (var db = _dbf.Create())
        {
            var claim = await db.PointClaims.SingleAsync();
            Assert.Equal((ClaimStatus.DaXacNhan, TestIds.For(_start)), (claim.TrangThai, claim.MaPhien));
            var but = await db.PointLedgers.SingleAsync();
            Assert.Equal(PointRules.Calculate(35.98m, _start, null, null, 10, 1.5m), but.SoDiem);   // kWh Excel, hệ số doanh nghiệp
            Assert.Equal(claim.MaPhien, but.ReferenceId);
        }
    }

    [Fact]
    public async Task App_receipt_sent_during_the_wait_gets_the_points()
    {
        await SendAsync();
        await ImportAsync();
        var anh = Path.Combine(_storage.TempDir, "app.jpg");
        await File.WriteAllBytesAsync(anh, [0xFF, 0xD8, 0xFF, 1]);
        var app = await new ClaimService(_dbf, _storage, NullLogger<ClaimService>.Instance).SubmitAsync(new ClaimSubmission
        {
            Phone = "0987654321", TempImagePath = anh, ImageSha256 = "khac",
            Receipt = new ReceiptData { LaPhieuSac = true, MaPhien = TestIds.For(_start), BatDau = _start, Kwh = 35.98m },
        });
        Assert.Equal(ClaimStatus.DaXacNhan, app.Decision.Status);

        Assert.Equal(0, await SettleAsync(7.1));
        var p = await PhieuAsync();
        Assert.Equal(DriverChargeStatus.NhuongUngDung, p.TrangThai);
        await using var db = _dbf.Create();
        Assert.Equal(app.Customer!.Id, (await db.PointLedgers.SingleAsync()).CustomerId);
    }

    [Fact]
    public async Task Only_registered_drivers_of_that_owner_are_accepted()
    {
        Assert.NotNull((await SendAsync(phone: "0987654321")).Loi);
        Assert.NotNull((await SendAsync(tram: 20)).Loi);
        await using (var db = _dbf.Create())
        {
            (await db.FleetCompanies.SingleAsync()).ChoGuiAnhTru = false;
            await db.SaveChangesAsync();
        }
        Assert.NotNull((await SendAsync()).Loi);
        await using (var db = _dbf.Create())
        {
            Assert.False(await db.DriverCharges.AnyAsync());
            Assert.False(await db.Customers.AnyAsync());   // bị từ chối thì không tạo tài khoản
        }
    }

    [Fact]
    public async Task Repeated_photo_and_daily_limit_are_blocked()
    {
        var anh = NewImage();
        Assert.Null((await SendAsync(image: anh)).Loi);
        Assert.Contains("đã được gửi", (await SendAsync(image: anh)).Loi);
        for (var i = 1; i < DriverChargeRules.ToiDaMoiNgay; i++) Assert.Null((await SendAsync()).Loi);
        Assert.Contains("Hôm nay", (await SendAsync()).Loi);
    }

    [Fact]
    public async Task Unreadable_number_is_kept_for_staff()
    {
        _reader.Screen = Man(null);
        var p = (await SendAsync()).Phieu!;
        Assert.Equal((true, 0m, 34), (p.CanKiemTra, p.Kwh, p.PhutSac));
        await ImportAsync();
        Assert.Equal(DriverChargeStatus.CanChon, (await PhieuAsync()).TrangThai);
    }

    [Fact]
    public async Task Wrong_photo_or_still_charging_is_refused_but_ai_outage_is_not()
    {
        _reader.Screen = Man(null, laManHinh: false);
        Assert.Contains("không phải màn hình trụ", (await SendAsync()).Loi);
        _reader.Screen = Man(12m, dangSac: true);
        Assert.Contains("còn đang sạc", (await SendAsync()).Loi);
        _reader.Screen = null;
        Assert.True((await SendAsync()).Phieu!.CanKiemTra);
    }

    [Fact]
    public async Task Driver_removed_from_list_during_the_wait_is_not_credited()
    {
        await SendAsync();
        await ImportAsync();
        await using (var db = _dbf.Create())
        {
            db.FleetDrivers.RemoveRange(db.FleetDrivers);
            await db.SaveChangesAsync();
        }
        Assert.Equal(0, await SettleAsync(7.1));
        Assert.Equal(DriverChargeStatus.TuChoi, (await PhieuAsync()).TrangThai);
    }

    [Fact]
    public async Task Erased_customer_loses_photo_and_pending_points()
    {
        var p = (await SendAsync()).Phieu!;
        await ImportAsync();
        await using (var db = _dbf.Create())
            Assert.Single(await CustomerErasure.EraseAsync(db, _storage, p.CustomerId, DateTime.Now));
        var sau = await PhieuAsync();
        Assert.Equal((DriverChargeStatus.TuChoi, "", (long?)null), (sau.TrangThai, sau.AnhPath, sau.SessionId));
        Assert.Equal(0, await SettleAsync(7.1));
    }

    // ------------------------------------------------------------ Lịch sử sạc (mục Sạc xe - GSM)

    private ScreenReadResult LichSu(string? diaChi = null, string? ma = null, int ngayTruoc = 0) =>
        new(new ChargerScreen(true, false, 35.98m, 50) { LaLichSu = true, BatDau = _start.AddSeconds(-_start.Second).AddDays(-ngayTruoc), DiaChi = diaChi, MaPhien = ma }, "Test", "m");

    [Fact]
    public async Task History_photo_without_code_is_credited_after_seven_days()
    {
        _reader.Screen = LichSu();
        Assert.Null((await SendAsync()).Loi);
        await ImportAsync();
        Assert.Equal(DriverChargeStatus.ChoCongDiem, (await PhieuAsync()).TrangThai);
        Assert.Equal(0, await SettleAsync(6));
        Assert.Equal(1, await SettleAsync(7.1));
        await using var db = _dbf.Create();
        Assert.Equal(_start.AddSeconds(-_start.Second), (await db.PointClaims.SingleAsync()).AnhBatDau);
    }

    [Fact]
    public async Task History_photo_with_code_is_credited_once_excel_arrives()
    {
        _reader.Screen = LichSu(ma: TestIds.For(_start));
        await SendAsync();
        Assert.Equal(0, await SettleAsync(0));
        await ImportAsync();
        Assert.Equal(1, await SettleAsync(0));
        Assert.Equal(0, await SettleAsync(8));
        Assert.Contains("đã được tích điểm", (await SendAsync()).Loi);
        await using var db = _dbf.Create();
        Assert.Single(await db.PointLedgers.ToListAsync());
    }

    [Fact]
    public async Task Station_written_on_history_photo_wins_over_the_scanned_code()
    {
        _reader.Screen = LichSu("Trạm Hai Long Biên, Số 25");
        var kq = await SendAsync(tram: 10);
        Assert.Equal((11, "Trạm Hai"), (kq.Phieu!.StationId, kq.TenTram));
        _reader.Screen = LichSu("Trạm Chủ B, Số 9 Hà Nội");
        Assert.Contains("trạm khác", (await SendAsync(tram: 10)).Loi);
        _reader.Screen = LichSu(ngayTruoc: 8);
        Assert.Contains("quá 7 ngày", (await SendAsync()).Loi);
    }

    [Fact]
    public async Task Same_charge_sent_twice_by_the_driver_is_credited_once()
    {
        await SendAsync();
        _reader.Screen = LichSu();
        await SendAsync();
        await ImportAsync();
        await using (var db = _dbf.Create())
        {
            var ds = await db.DriverCharges.OrderBy(x => x.Id).ToListAsync();
            Assert.Equal([DriverChargeStatus.ChoCongDiem, DriverChargeStatus.TuChoi], ds.Select(x => x.TrangThai));
            Assert.Contains("đã gửi ảnh", ds[1].GhiChu);
        }
        Assert.Equal(1, await SettleAsync(7.1));
    }

    // ------------------------------------------------------------ Zalo

    private async Task ZaloAsync(object ev)
    {
        await using var db = _dbf.Create();
        var inbound = new ZaloInbound { ZaloOaId = 1, SuKien = "x", NoiDungJson = JsonSerializer.Serialize(ev), NhanLuc = DateTime.Now };
        db.ZaloInbounds.Add(inbound);
        await db.SaveChangesAsync();
        var zo = new ZaloOptions { PublicUrl = "https://evs.test", WorkerEnabled = false, GioYenLang = false };
        var sender = new ZaloSender(_api, new ZaloTokenService(_api, _secrets, NullLogger<ZaloTokenService>.Instance), zo);
        await new ZaloConversationService(_dbf, sender, _reader, new ClaimService(_dbf, _storage, NullLogger<ClaimService>.Instance), Service(),
            new RedemptionService(_dbf), zo, _storage, NullLogger<ZaloConversationService>.Instance).ProcessAsync(db, inbound);
    }

    private Task TextAsync(string text) => ZaloAsync(new
    {
        event_name = "user_send_text", sender = new { id = "u1" }, recipient = new { id = "111" }, message = new { text, msg_id = Guid.NewGuid().ToString() },
    });

    private Task ImageAsync(ReceiptData? doc = null)
    {
        _reader.Result = new AiReadResult { Success = true, Provider = "Test", Model = "m", Data = doc ?? new ReceiptData { LaPhieuSac = false } };
        _api.Image = NewImage();
        return ZaloAsync(new
        {
            event_name = "user_send_image", sender = new { id = "u1" }, recipient = new { id = "111" },
            message = new { msg_id = Guid.NewGuid().ToString(), attachments = new[] { new { type = "image", payload = new { url = "https://f1.zdn.vn/a.jpg" } } } },
        });
    }

    [Fact]
    public async Task Zalo_driver_sends_photo_and_picks_station()
    {
        await ImageAsync();
        Assert.Contains("nhắn số điện thoại", _api.LastText);
        await TextAsync(TaiXe);
        await ImageAsync();
        Assert.Contains("Bạn vừa sạc ở trạm nào", _api.LastText);
        Assert.DoesNotContain("Chủ B", _api.LastText);
        await TextAsync("1");
        Assert.Contains("Đã nhận ảnh màn hình trụ", _api.LastText);
        var p = await PhieuAsync();
        Assert.Equal((11, 35.9m, false), (p.StationId, p.Kwh, p.CanKiemTra));   // xếp theo tên: "Trạm Hai" đứng trước
        Assert.Empty(Directory.GetFiles(_storage.TempDir));
        await using var db = _dbf.Create();
        Assert.Null((await db.ZaloFollowers.SingleAsync()).CustomerId);          // SĐT tự gõ không được liên kết ví
    }

    [Fact]
    public async Task Zalo_history_photo_without_code_goes_to_the_station_on_the_photo()
    {
        const string diaChi = "Trạm Hai Long Biên, Số 25";
        var doc = new ReceiptData { LaPhieuSac = true, BatDau = _start, Kwh = 35.98m, DiaChi = diaChi };
        _reader.Screen = LichSu(diaChi);
        await ImageAsync(doc);
        Assert.Contains("Tài xế Xanh SM", _api.LastText);   // chưa biết số điện thoại → nhắc nhắn số
        await TextAsync(TaiXe);
        await ImageAsync(doc);
        Assert.Contains("Đã nhận ảnh lịch sử sạc tại Trạm Hai", _api.LastText);   // không phải hỏi trạm, không đòi mã
        Assert.Equal(11, (await PhieuAsync()).StationId);
    }

    [Fact]
    public async Task Zalo_ordinary_customer_still_gets_the_app_guide()
    {
        await TextAsync("0987654321");
        await ImageAsync();
        Assert.Contains("Ảnh không phải màn hình chi tiết phiên sạc", _api.LastText);
        await using var db = _dbf.Create();
        Assert.False(await db.DriverCharges.AnyAsync());
    }
}
