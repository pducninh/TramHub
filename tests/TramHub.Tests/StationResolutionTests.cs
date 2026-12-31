using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared;

namespace TramHub.Tests;

/// <summary>Tìm trạm của phiếu: Excel trước → tên trên ảnh → khách chọn khi trùng tên; nhập Excel tự chuyển trạm nhận nhầm.</summary>
public class StationResolutionTests : IDisposable
{
    private const string TenChung = "HỘ KINH DOANH VŨ THỊ HỒNG THANH";
    private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
        .Options;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "evs-tram-" + Guid.NewGuid().ToString("N"));
    private readonly StorageOptions _storage;
    private readonly SystemDbFactory _dbf;
    private readonly DateTime _start = TestIds.Sec(DateTime.Now.AddHours(-3));
    private readonly FakeZaloApi _api = new();
    private readonly FakeReader _reader = new();
    private readonly ZaloSecretProtector _secrets = new(new EphemeralDataProtectionProvider());

    public StationResolutionTests()
    {
        _storage = new StorageOptions { Root = _root };
        Directory.CreateDirectory(_storage.TempDir);
        _dbf = new SystemDbFactory(_options);
        using var db = _dbf.Create();
        db.Tenants.AddRange(new Tenant { Id = 1, Ten = "Chủ A" }, new Tenant { Id = 2, Ten = "Chủ B" });
        db.Stations.AddRange(
            new Station { Id = 10, TenantId = 1, MaTram = "C.A1", TenTram = "Trạm Kiến Đức 1", TenNhanDien = TenChung, DiaChi = "Thôn 5" },
            new Station { Id = 11, TenantId = 1, MaTram = "C.A2", TenTram = "Trạm Kiến Đức 2", TenNhanDien = TenChung },
            new Station { Id = 12, TenantId = 1, MaTram = "C.A3", TenTram = "Trạm sạc Lê Duẩn" },
            new Station { Id = 20, TenantId = 2, MaTram = "C.B1", TenTram = "Trạm sạc Nguyễn Văn Linh" });
        db.ZaloOas.Add(new ZaloOa { Id = 1, Ten = "TramHub", OaId = "111", AppId = "900", AccessTokenMaHoa = _secrets.Protect("tok") });
        db.SaveChanges();
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* bỏ qua */ }
    }

    private ClaimService Claims() => new(_dbf, _storage, NullLogger<ClaimService>.Instance);

    private ReceiptData Receipt(string? diaChi) => new()
    {
        LaPhieuSac = true, MaPhien = TestIds.For(_start), BatDau = _start.AddSeconds(-_start.Second), Kwh = 47.71m, DiaChi = diaChi,
    };

    private Task<ClaimResult> SubmitAsync(string? diaChi, int? chon = null, int? link = null, int? scope = null)
    {
        var p = Path.Combine(_storage.TempDir, Guid.NewGuid().ToString("N") + ".jpg");
        File.WriteAllBytes(p, [0xFF, 0xD8, 0xFF, 1]);
        return Claims().SubmitAsync(new ClaimSubmission
        {
            Phone = "0912345678", Receipt = Receipt(diaChi), TramKhachChon = chon, StationIdFromLink = link, TenantScope = scope,
            TempImagePath = p, ImageSha256 = Guid.NewGuid().ToString("N"),
        });
    }

    private async Task ImportAsync(string maTram, int tenant = 1)
    {
        var parsed = new SessionParseResult();
        parsed.Rows.Add(new SessionRow { RowNumber = 2, MaPhien = TestIds.For(_start), MaTram = maTram, BatDau = _start, Kwh = 47.71m });
        var ctx = new FixedTenantContext(tenant, userId: "u", userName: "Chủ");
        await using var db = new AppDbContext(_options, ctx);
        await new SessionImportService(db, ctx).ImportRowsAsync(parsed, "phien.xlsx", "sha");
    }

    private async Task<PointClaim> ClaimAsync()
    {
        await using var db = _dbf.Create();
        return await db.PointClaims.SingleAsync();
    }

    [Theory]
    [InlineData(TenChung)]              // trùng tên 2 trạm
    [InlineData("Tên chưa khai báo ở trạm nào")]
    [InlineData(null)]
    public async Task Excel_session_decides_the_station(string? diaChi)
    {
        await ImportAsync("C.A2");
        var r = await SubmitAsync(diaChi);
        Assert.Equal(ClaimStatus.DaXacNhan, r.Decision.Status);
        Assert.Equal(11, r.Claim!.StationId);
    }

    [Fact]
    public async Task Excel_station_wins_over_customer_choice_and_qr()
    {
        await ImportAsync("C.A2");
        var r = await SubmitAsync(TenChung, chon: 10, link: 10);
        Assert.Equal(11, r.Claim!.StationId);
    }

    [Fact]
    public async Task Image_showing_another_station_than_excel_needs_review()
    {
        await ImportAsync("C.A2");
        var r = await SubmitAsync("Trạm sạc Lê Duẩn, Đà Nẵng");
        Assert.Equal(ClaimStatus.CanXemLai, r.Decision.Status);
        Assert.Null(r.Claim!.DiemCong);
        await using var db = _dbf.Create();
        Assert.Empty(await db.PointLedgers.ToListAsync());
    }

    [Fact]
    public async Task Excel_session_outside_program_scope_is_refused()
    {
        await ImportAsync("C.B1", tenant: 2);
        var r = await SubmitAsync(TenChung, chon: 10, scope: 1);
        Assert.True(r.Decision.BiTuChoi);
    }

    [Fact]
    public async Task Same_name_asks_customer_and_only_accepts_listed_stations()
    {
        var found = await Claims().ResolveStationAsync(Receipt(TenChung), null, null, null);
        Assert.Null(found.Station);
        Assert.Equal([10, 11], found.CanChon.Select(x => x.Id));

        Assert.True((await SubmitAsync(TenChung)).Decision.BiTuChoi);
        Assert.True((await SubmitAsync(TenChung, chon: 12)).Decision.BiTuChoi);   // trạm không trùng tên
        Assert.True((await SubmitAsync(TenChung, chon: 20)).Decision.BiTuChoi);   // trạm chủ khác

        var ok = await SubmitAsync(TenChung, chon: 11);
        Assert.Equal(ClaimStatus.ChoDoiSoat, ok.Decision.Status);
        Assert.Equal(11, ok.Claim!.StationId);
    }

    [Fact]
    public async Task Import_moves_claim_to_the_right_station_and_credits()
    {
        await SubmitAsync(TenChung, chon: 10);
        await ImportAsync("C.A2");
        var c = await ClaimAsync();
        Assert.Equal(11, c.StationId);
        Assert.Equal(ClaimStatus.DaXacNhan, c.TrangThai);
        Assert.Equal(47, c.DiemCong);
        Assert.Contains("tự chuyển", c.GhiChu);
    }

    [Fact]
    public async Task Import_moves_but_does_not_credit_when_image_shows_another_station()
    {
        await SubmitAsync("Trạm sạc Lê Duẩn");
        await ImportAsync("C.A2");
        var c = await ClaimAsync();
        Assert.Equal(11, c.StationId);
        Assert.Equal(ClaimStatus.CanXemLai, c.TrangThai);
        Assert.Null(c.DiemCong);
    }

    // ------------------------------------------------------------ không nhận ra trạm

    [Theory]
    [InlineData("HỘ KINH DOANH CHƯA KHAI TÊN, Thôn 5", "không khớp tên trạm nào")]
    [InlineData(null, "Không đọc được địa chỉ")]
    public async Task Unrecognized_station_lets_customer_pick_and_goes_to_review(string? diaChi, string lyDo)
    {
        var found = await Claims().ResolveStationAsync(Receipt(diaChi), null, 1, null);
        Assert.True(found.KhongNhanRaTram);
        Assert.Equal([10, 11, 12], found.CanChon.Select(x => x.Id).Order());

        Assert.True((await SubmitAsync(diaChi, scope: 1)).Decision.BiTuChoi);
        Assert.True((await SubmitAsync(diaChi, chon: 20, scope: 1)).Decision.BiTuChoi);   // trạm chủ khác

        var ok = await SubmitAsync(diaChi, chon: 12, scope: 1);
        Assert.Equal(ClaimStatus.CanXemLai, ok.Decision.Status);
        Assert.Equal(12, ok.Claim!.StationId);
        Assert.Contains(lyDo, ok.Claim.GhiChu);

        await ImportAsync("C.A3");                      // Excel về cũng không tự cộng, chờ nhân viên
        Assert.Equal(ClaimStatus.CanXemLai, (await ClaimAsync()).TrangThai);
    }

    [Fact]
    public async Task Unrecognized_address_with_qr_is_reviewed_but_other_station_is_refused()
    {
        Assert.True((await SubmitAsync("Trạm sạc Lê Duẩn", link: 10)).Decision.BiTuChoi);
        var ok = await SubmitAsync("HỘ KINH DOANH CHƯA KHAI TÊN", link: 10);
        Assert.Equal(ClaimStatus.CanXemLai, ok.Decision.Status);
        Assert.Equal(10, ok.Claim!.StationId);
    }

    [Fact]
    public async Task Address_of_another_tenants_station_is_refused_not_offered()
    {
        var found = await Claims().ResolveStationAsync(Receipt("Trạm sạc Nguyễn Văn Linh"), null, 1, 10);
        Assert.Null(found.Station);
        Assert.Empty(found.CanChon);
        Assert.True((await SubmitAsync("Trạm sạc Nguyễn Văn Linh", link: 10, scope: 1)).Decision.BiTuChoi);
    }

    [Fact]
    public async Task Shared_channel_lists_only_public_stations_and_only_when_short()
    {
        await using (var db = _dbf.Create())
        {
            (await db.Stations.SingleAsync(x => x.Id == 12)).HienThiCongKhai = false;
            await db.SaveChangesAsync();
        }
        var found = await Claims().ResolveStationAsync(Receipt(null), null, null, null);
        Assert.Equal([10, 11, 20], found.CanChon.Select(x => x.Id).Order());

        await using (var db = _dbf.Create())
        {
            for (var i = 0; i < StationResolution.SoTramToiDaKenhChung; i++)
                db.Stations.Add(new Station { Id = 100 + i, TenantId = 2, MaTram = "C.X" + i, TenTram = "Trạm số " + i });
            await db.SaveChangesAsync();
        }
        found = await Claims().ResolveStationAsync(Receipt(null), null, null, 10);
        Assert.Empty(found.CanChon);
        Assert.Null(found.Station);
        Assert.Contains("quét mã QR", found.Problem);
    }

    // ------------------------------------------------------------ tải ảnh Zalo

    private sealed class StubHandler(params Func<HttpResponseMessage>[] replies) : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(replies[Math.Min(Calls++, replies.Length - 1)]());
    }

    private static HttpResponseMessage Reply(int code, int size = 4) =>
        new((System.Net.HttpStatusCode)code) { Content = new ByteArrayContent(new byte[size]) };

    private static ZaloApiClient Api(StubHandler h) =>
        new(new HttpClient(h), NullLogger<ZaloApiClient>.Instance) { DownloadRetryDelays = [TimeSpan.Zero, TimeSpan.Zero] };

    [Fact]
    public async Task Download_retries_transient_errors()
    {
        var h = new StubHandler(() => Reply(503), () => throw new HttpRequestException("đứt mạng"), () => Reply(200));
        Assert.Equal(4, (await Api(h).DownloadAsync("https://f1.zdn.vn/a.jpg", 100, default))!.Length);
        Assert.Equal(3, h.Calls);
    }

    [Fact]
    public async Task Download_gives_up_after_retries_and_never_retries_too_large()
    {
        var loi = new StubHandler(() => Reply(404));
        Assert.Null(await Api(loi).DownloadAsync("https://f1.zdn.vn/a.jpg", 100, default));
        Assert.Equal(3, loi.Calls);
        var to = new StubHandler(() => Reply(200, 101));
        Assert.Null(await Api(to).DownloadAsync("https://f1.zdn.vn/a.jpg", 100, default));
        Assert.Equal(1, to.Calls);
    }

    // ------------------------------------------------------------ Zalo

    private async Task SendAsync(object ev)
    {
        await using var db = _dbf.Create();
        var inbound = new ZaloInbound { ZaloOaId = 1, SuKien = "x", NoiDungJson = JsonSerializer.Serialize(ev), NhanLuc = DateTime.Now };
        db.ZaloInbounds.Add(inbound);
        await db.SaveChangesAsync();
        var zo = new ZaloOptions { PublicUrl = "https://evs.test", WorkerEnabled = false, GioYenLang = false };
        var sender = new ZaloSender(_api, new ZaloTokenService(_api, _secrets, NullLogger<ZaloTokenService>.Instance), zo);
        await new ZaloConversationService(_dbf, sender, _reader, Claims(), new DriverChargeService(_dbf, _reader, _storage, NullLogger<DriverChargeService>.Instance), new RedemptionService(_dbf), zo, _storage,
            NullLogger<ZaloConversationService>.Instance).ProcessAsync(db, inbound);
    }

    private Task TextAsync(string text) => SendAsync(new
    {
        event_name = "user_send_text", sender = new { id = "u1" }, recipient = new { id = "111" }, message = new { text, msg_id = Guid.NewGuid().ToString() },
    });

    [Fact]
    public async Task Zalo_unrecognized_station_asks_then_sends_to_review()
    {
        await SendReceiptAsync("HỘ KINH DOANH CHƯA KHAI TÊN");
        Assert.Contains("chưa nhận ra trạm", _api.LastText);
        await TextAsync("1");
        var c = await ClaimAsync();
        Assert.Equal(ClaimStatus.CanXemLai, c.TrangThai);
        Assert.Contains("Khách tự chọn trạm", c.GhiChu);
    }

    private async Task ReachStationChoiceAsync()
    {
        await SendReceiptAsync(TenChung);
        Assert.Contains("1. Trạm Kiến Đức 1 — Thôn 5", _api.LastText);
        Assert.Contains("2. Trạm Kiến Đức 2", _api.LastText);
    }

    private async Task SendReceiptAsync(string diaChi)
    {
        _reader.Result = new AiReadResult { Success = true, Provider = "Test", Model = "m", Data = Receipt(diaChi) };
        _api.Image = [0xFF, 0xD8, 0xFF, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13];
        await SendAsync(new
        {
            event_name = "user_send_image", sender = new { id = "u1" }, recipient = new { id = "111" },
            message = new { msg_id = "m1", attachments = new[] { new { type = "image", payload = new { url = "https://f1.zdn.vn/a.jpg" } } } },
        });
        await TextAsync("0912345678");
        await TextAsync("1");
    }

    [Fact]
    public async Task Zalo_customer_picks_station_by_number()
    {
        await ReachStationChoiceAsync();
        await TextAsync("9");
        Assert.Contains("chỉ có 2 trạm", _api.LastText);
        await TextAsync("trạm nào ta");
        Assert.Contains("nhắn SỐ của trạm", _api.LastText);
        await TextAsync("2");                       // số trạm, không phải mục 2 của menu
        Assert.Contains("Đã nhận phiếu", _api.LastText);
        Assert.Equal(11, (await ClaimAsync()).StationId);
    }

    [Fact]
    public async Task Zalo_zero_cancels_station_choice_and_deletes_image()
    {
        await ReachStationChoiceAsync();
        await TextAsync("0");
        Assert.Contains("Đã hủy", _api.LastText);
        Assert.Empty(Directory.GetFiles(_storage.TempDir));
        await using var db = _dbf.Create();
        Assert.False(await db.PointClaims.AnyAsync());
    }
}
