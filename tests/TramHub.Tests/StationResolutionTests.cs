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

    // ------------------------------------------------------------ Zalo

    private async Task SendAsync(object ev)
    {
        await using var db = _dbf.Create();
        var inbound = new ZaloInbound { ZaloOaId = 1, SuKien = "x", NoiDungJson = JsonSerializer.Serialize(ev), NhanLuc = DateTime.Now };
        db.ZaloInbounds.Add(inbound);
        await db.SaveChangesAsync();
        var zo = new ZaloOptions { PublicUrl = "https://evs.test", WorkerEnabled = false, GioYenLang = false };
        var sender = new ZaloSender(_api, new ZaloTokenService(_api, _secrets, NullLogger<ZaloTokenService>.Instance), zo);
        await new ZaloConversationService(_dbf, sender, _reader, Claims(), new RedemptionService(_dbf), zo, _storage,
            NullLogger<ZaloConversationService>.Instance).ProcessAsync(db, inbound);
    }

    private Task TextAsync(string text) => SendAsync(new
    {
        event_name = "user_send_text", sender = new { id = "u1" }, recipient = new { id = "111" }, message = new { text, msg_id = Guid.NewGuid().ToString() },
    });

    private async Task ReachStationChoiceAsync()
    {
        _reader.Result = new AiReadResult { Success = true, Provider = "Test", Model = "m", Data = Receipt(TenChung) };
        _api.Image = [0xFF, 0xD8, 0xFF, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13];
        await SendAsync(new
        {
            event_name = "user_send_image", sender = new { id = "u1" }, recipient = new { id = "111" },
            message = new { msg_id = "m1", attachments = new[] { new { type = "image", payload = new { url = "https://f1.zdn.vn/a.jpg" } } } },
        });
        await TextAsync("0912345678");
        await TextAsync("1");
        Assert.Contains("1. Trạm Kiến Đức 1 — Thôn 5", _api.LastText);
        Assert.Contains("2. Trạm Kiến Đức 2", _api.LastText);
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
