using System.Text.Json;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Core.Channels.Zalo;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Channels.Zalo;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

public class ZaloRulesTests
{
    [Theory]
    [InlineData("Điểm", ZaloCommandKind.Diem)]
    [InlineData("xem diem", ZaloCommandKind.Diem)]
    [InlineData("QUÀ", ZaloCommandKind.Qua)]
    [InlineData("mã", ZaloCommandKind.Ma)]
    [InlineData("OTP", ZaloCommandKind.Otp)]
    [InlineData("quên mật khẩu", ZaloCommandKind.Otp)]
    [InlineData("1", ZaloCommandKind.XacNhan)]
    [InlineData("0", ZaloCommandKind.Huy)]
    [InlineData("bc", ZaloCommandKind.BaoCao)]
    [InlineData("menu", ZaloCommandKind.HuongDan)]
    [InlineData("hủy liên kết", ZaloCommandKind.HuyLienKet)]
    [InlineData("trạm ở đâu vậy", ZaloCommandKind.Khac)]
    [InlineData("cách tích điểm", ZaloCommandKind.CachTichDiem)]
    public void Parses_commands(string text, ZaloCommandKind kind) => Assert.Equal(kind, ZaloCommandParser.Parse(text).Kind);

    [Theory]
    [InlineData("1", false, ZaloCommandKind.Diem)]
    [InlineData(" 2 ", false, ZaloCommandKind.Qua)]
    [InlineData("3.", false, ZaloCommandKind.Ma)]
    [InlineData("4", false, ZaloCommandKind.Otp)]
    [InlineData("5", false, ZaloCommandKind.CachTichDiem)]
    [InlineData("6", true, ZaloCommandKind.BaoCao)]
    public void Menu_digits_map_to_commands(string text, bool laChuTram, ZaloCommandKind kind) =>
        Assert.Equal(kind, ZaloMenu.Choice(text, laChuTram));

    [Theory]
    [InlineData("6")]   // báo cáo chỉ dành cho quản trị
    [InlineData("0")]
    [InlineData("7")]
    [InlineData("12")]
    [InlineData("diem")]
    public void Menu_rejects_other_text(string text) => Assert.Null(ZaloMenu.Choice(text, false));

    [Fact]
    public void Help_greets_by_name_and_lists_numbered_menu()
    {
        var khach = ZaloText.Help("TramHub", laChuTram: false, daLienKet: false, tenKhach: "An");
        Assert.StartsWith("👋 Chào An!", khach);
        Assert.Contains("Tỷ lệ mặc định: 1 kWh = 1 điểm.", khach);
        Assert.Contains("1️⃣ Xem điểm", khach);
        Assert.Contains("5️⃣ Hướng dẫn chụp ảnh", khach);
        Assert.DoesNotContain("6️⃣", khach);
        Assert.Contains("Lần đầu dùng", khach);

        var chuTram = ZaloText.Help("TramHub", laChuTram: true, daLienKet: true);
        Assert.StartsWith("👋 Chào bạn!", chuTram);
        Assert.Contains("6️⃣ Báo cáo hôm nay", chuTram);
        Assert.DoesNotContain("Lần đầu dùng", chuTram);
    }

    [Fact]
    public void Daily_report_includes_customer_activity_and_points_used_by_service()
    {
        var text = ZaloText.Report(new DailyReport
        {
            TenChuDauTu = "Chủ A",
            Ngay = new DateTime(2026, 12, 15),
            KhachLanDauTichDiem = 2,
            KhachCuQuayLai = 3,
            DiemDoiQua = 40,
            DiemDungPos = 20,
            DiemDungRuaXe = 10,
        });

        Assert.Contains("Khách lần đầu tích điểm: 2", text);
        Assert.Contains("Khách cũ quay lại tích điểm: 3", text);
        Assert.Contains("Đổi quà, mã dịch vụ: 40", text);
        Assert.Contains("Thanh toán POS: 20", text);
        Assert.Contains("Rửa xe: 10", text);
    }

    [Fact]
    public void Parses_report_day_arguments()
    {
        var today = new DateTime(2026, 12, 15);
        Assert.Equal(today, ZaloCommandParser.ParseReportDay(null, today));
        Assert.Equal(today.AddDays(-1), ZaloCommandParser.ParseReportDay("hôm qua", today));
        Assert.Equal(new DateTime(2026, 12, 14), ZaloCommandParser.ParseReportDay("14/12", today));
        Assert.Equal(new DateTime(2025, 12, 20), ZaloCommandParser.ParseReportDay("20/12", today));
        Assert.Equal(new DateTime(2026, 11, 1), ZaloCommandParser.ParseReportDay("01/11/2026", today));
        Assert.Null(ZaloCommandParser.ParseReportDay("abc", today));

        var cmd = ZaloCommandParser.Parse("bc hôm qua");
        Assert.Equal(ZaloCommandKind.BaoCao, cmd.Kind);
        Assert.Equal("hôm qua", cmd.Value);
    }

    [Fact]
    public void Daily_report_includes_charging_and_per_station_breakdown()
    {
        var text = ZaloText.Report(new DailyReport
        {
            TenChuDauTu = "Chủ A",
            Ngay = new DateTime(2026, 12, 15),
            PhienSacTrongNgay = 5,
            KwhTrongNgay = 123.4m,
            DoanhThuSacTrongNgay = 450000m,
            TheoTram = new[]
            {
                new StationDailyStat("Trạm 1", 3, 80.0m, 300000m),
                new StationDailyStat("Trạm 2", 2, 43.4m, 150000m),
            },
        });

        Assert.Contains("Sạc điện trong ngày: 5 phiên, 123.4 kWh, 450,000 đ", text);
        Assert.Contains("Trạm 1: 3 phiên, 80.0 kWh, 300,000 đ", text);
        Assert.Contains("Trạm 2: 2 phiên, 43.4 kWh, 150,000 đ", text);
    }

    [Fact]
    public void Point_rate_description_shows_enabled_tenant_and_station_rules()
    {
        var text = ZaloText.PointRateDescription(new[]
        {
            new PointRateRule
            {
                Ten = "Giờ ưu đãi",
                TuGio = new TimeSpan(9, 0, 0),
                DenGio = new TimeSpan(16, 0, 0),
                DiemMoiKwh = 2m,
            },
            new PointRateRule
            {
                Ten = "Riêng trạm",
                TuGio = new TimeSpan(22, 0, 0),
                DenGio = new TimeSpan(6, 0, 0),
                DiemMoiKwh = 3m,
                StationId = 12,
                Station = new Station { Id = 12, TenTram = "Trạm A" },
            },
            new PointRateRule
            {
                Ten = "Đã tắt",
                TuGio = TimeSpan.Zero,
                DenGio = TimeSpan.FromHours(1),
                DiemMoiKwh = 9m,
                DangBat = false,
            },
        });

        Assert.Contains("Mọi trạm: Giờ ưu đãi (09:00–16:00) — 2 điểm/kWh", text);
        Assert.Contains("Trạm A: Riêng trạm (22:00–06:00) — 3 điểm/kWh", text);
        Assert.DoesNotContain("Đã tắt", text);
        Assert.Contains("Ngoài các khung giờ đã cấu hình: 1 kWh = 1 điểm.", text);
    }

    [Fact]
    public void Receipt_summary_does_not_guess_points_from_kwh()
    {
        var text = ZaloText.ReceiptSummary(new ReceiptData { Kwh = 40m });

        Assert.Contains("40 kWh", text);
        Assert.Contains("giờ sạc và cấu hình của trạm", text);
        Assert.DoesNotContain("40 điểm", text);
    }

    [Fact]
    public void Same_day_claim_explains_vinfast_data_arrives_after_day_end()
    {
        var text = ZaloText.ClaimResult(new ClaimDecision
        {
            Status = ClaimStatus.ChoDoiSoat,
            BatDauTheoMa = DateTime.Today.AddHours(10),
            DiemDuKien = 40,
        }, "Trạm A", "Chủ trạm A", 0);

        Assert.Contains("sau khi VinFast cập nhật dữ liệu chính xác", text);
        Assert.Contains("sau khi hết ngày", text);
        Assert.Contains("dự kiến từ ngày mai", text);
    }

    [Theory]
    [InlineData("0912 345 678", "0912345678")]
    [InlineData("+84912345678", "0912345678")]
    public void Parses_phone(string text, string phone)
    {
        var c = ZaloCommandParser.Parse(text);
        Assert.Equal(ZaloCommandKind.SoDienThoai, c.Kind);
        Assert.Equal(phone, c.Value);
    }

    [Theory]
    [InlineData("LK abc234")]
    [InlineData("lk ABC 234")]
    [InlineData("LKABC234")]
    [InlineData("liên kết abc234")]
    public void Parses_link_code(string text)
    {
        var c = ZaloCommandParser.Parse(text);
        Assert.Equal(ZaloCommandKind.LienKet, c.Kind);
        Assert.Equal("ABC234", c.Value);
    }

    [Fact]
    public void Signature_matches_zalo_formula()
    {
        const string body = "{\"event_name\":\"user_send_text\"}";
        var mac = ZaloSignature.Compute("123", body, "1700000000000", "bimat");
        Assert.True(ZaloSignature.Verify("mac=" + mac, "123", body, "1700000000000", "bimat"));
        Assert.True(ZaloSignature.Verify(mac.ToUpperInvariant(), "123", body, "1700000000000", "bimat"));
        Assert.False(ZaloSignature.Verify("mac=" + mac, "123", body + " ", "1700000000000", "bimat"));
        Assert.False(ZaloSignature.Verify("mac=" + mac, "123", body, "1700000000000", "khac"));
        Assert.False(ZaloSignature.Verify(null, "123", body, "1", "bimat"));
    }

    [Fact]
    public void Parses_webhook_events()
    {
        var text = ZaloEvent.Parse("""{"app_id":"9","sender":{"id":"u1"},"recipient":{"id":"oa1"},"event_name":"user_send_text","message":{"text":"diem","msg_id":"m1"},"timestamp":"1"}""")!;
        Assert.Equal(("u1", "oa1", "m1", "diem"), (text.UserId, text.OaId, text.MsgId, text.Text));

        var img = ZaloEvent.Parse("""{"app_id":"9","sender":{"id":"u1"},"recipient":{"id":"oa1"},"event_name":"user_send_image","message":{"msg_id":"m2","attachments":[{"type":"image","payload":{"url":"https://f1.zdn.vn/a.jpg"}}]}}""")!;
        Assert.Equal("https://f1.zdn.vn/a.jpg", img.ImageUrl);

        var follow = ZaloEvent.Parse("""{"oa_id":"oa1","follower":{"id":"u2"},"event_name":"follow","app_id":"9","timestamp":"5"}""")!;
        Assert.Equal(("u2", "oa1"), (follow.UserId, follow.OaId));

        var info = ZaloEvent.Parse("""{"event_name":"user_submit_info","sender":{"id":"u3"},"recipient":{"id":"oa1"},"info":{"phone":"84912345678","name":"An"}}""")!;
        Assert.Equal(("84912345678", "An"), (info.InfoPhone, info.InfoName));

        var oaMsg = ZaloEvent.Parse("""{"event_name":"oa_send_text","sender":{"id":"oa1"},"recipient":{"id":"u1"},"message":{"text":"x"}}""")!;
        Assert.True(oaMsg.FromOa);
        Assert.Equal(("u1", "oa1"), (oaMsg.UserId, oaMsg.OaId));

        var fileInMsg = ZaloEvent.Parse("""{"event_name":"user_send_file","sender":{"id":"u4"},"recipient":{"id":"oa1"},"message":{"msg_id":"m3","attachments":[{"type":"file","payload":{"url":"https://file.zalo.me/s/v2/download?id=1","name":"vgreen.xlsx","type":"xlsx","size":12345}}]}}""")!;
        Assert.Equal(("https://file.zalo.me/s/v2/download?id=1", "vgreen.xlsx", "xlsx", 12345L),
            (fileInMsg.FileUrl, fileInMsg.FileName, fileInMsg.FileType, fileInMsg.FileSize));

        var fileAtRoot = ZaloEvent.Parse("""{"event_name":"user_send_file","sender":{"id":"u4"},"recipient":{"id":"oa1"},"message":{"msg_id":"m4"},"attachments":[{"type":"file","payload":{"url":"https://f1.zdn.vn/f.xlsx","name":"ngay.xlsx","type":"xlsx","size":"9876"}}]}""")!;
        Assert.Equal(("https://f1.zdn.vn/f.xlsx", "ngay.xlsx", "xlsx", 9876L),
            (fileAtRoot.FileUrl, fileAtRoot.FileName, fileAtRoot.FileType, fileAtRoot.FileSize));

        Assert.Null(ZaloEvent.Parse("không phải json"));
    }

    [Fact]
    public void Formats_excel_import_result_for_zalo()
    {
        var text = ZaloText.ExcelImportResult(new ExcelImportSummary
        {
            TenFile = "vgreen-27-11.xlsx",
            SoMoi = 16,
            SoTrung = 2,
            SoLoi = 1,
            TongKwhMoi = 412.5m,
            TuNgay = new DateTime(2026, 11, 27, 8, 0, 0),
            DenNgay = new DateTime(2026, 11, 27, 22, 0, 0),
            DoiSoatXacNhan = 3,
            DoiSoatDiemCong = 120,
            DoiSoatCanXemLai = 1,
            TramChuaKhaiBao = new Dictionary<string, int> { ["C.NEW001"] = 4 },
            LinkChiTiet = "https://tramhub.vn/Manage/NhapExcel/ChiTiet/9",
        });
        Assert.Contains("Đã nhập file vgreen-27-11.xlsx", text);
        Assert.Contains("Phiên mới: 16 (412.5 kWh)", text);
        Assert.Contains("27/11/2026", text);
        Assert.Contains("Đối soát xong: 3 phiếu (+120 điểm cho khách)", text);
        Assert.Contains("Cần xem lại: 1 phiếu", text);
        Assert.Contains("C.NEW001 (4 phiên)", text);
        Assert.Contains("https://tramhub.vn/Manage/NhapExcel/ChiTiet/9", text);
    }

    [Theory]
    [InlineData("https://f20-zpc.zdn.vn/abc.jpg", true)]
    [InlineData("https://s120.zadn.vn/x", true)]
    [InlineData("https://dl.zalo.me/x", true)]
    [InlineData("http://f20.zdn.vn/x", false)]
    [InlineData("https://zdn.vn.evil.com/x", false)]
    [InlineData("https://127.0.0.1/x", false)]
    [InlineData("file:///c:/windows", false)]
    public void Only_downloads_from_zalo(string url, bool ok) => Assert.Equal(ok, ZaloMediaUrl.IsAllowed(url));

    [Fact]
    public void Free_reply_window_is_seven_days()
    {
        var now = new DateTime(2026, 12, 9, 10, 0, 0);
        Assert.True(ZaloWindow.CanSendFree(now.AddDays(-6.9), now));
        Assert.False(ZaloWindow.CanSendFree(now.AddDays(-7), now));
        Assert.False(ZaloWindow.CanSendFree(null, now));
    }

    [Fact]
    public void Digest_groups_messages()
    {
        Assert.Equal("a", ZaloText.Digest(new[] { "a" }));
        var d = ZaloText.Digest(new[] { "a", "b" });
        Assert.StartsWith("🔔 Bạn có 2 thông báo mới", d);
        Assert.Contains("a", d);
        Assert.True(ZaloText.Digest(Enumerable.Repeat(new string('x', 500), 10).ToList()).Length <= ZaloText.MaxLength);
    }

    [Fact]
    public void Otp_and_link_codes()
    {
        Assert.Matches(@"^\d{6}$", OtpRules.NewCode());
        Assert.Equal("012345", OtpRules.Normalize(" 012 345 "));
        Assert.Null(OtpRules.Normalize("12345"));
        var code = LinkCodeRules.NewCode();
        Assert.Equal(code, LinkCodeRules.Normalize(code.ToLowerInvariant()));
        Assert.Null(LinkCodeRules.Normalize("ABC10O")); // ký tự dễ nhầm không có trong bảng mã
    }
}

/// <summary>API Zalo giả: ghi lại tin đã gửi, không gọi mạng.</summary>
public sealed class FakeZaloApi : IZaloApi
{
    public List<(string Token, string User, string Text)> Texts { get; } = new();
    public List<(string User, string Caption)> Images { get; } = new();
    public int Refreshes { get; private set; }
    public byte[]? Image { get; set; }
    public Func<string, ZaloApiResult>? TextResult { get; set; }

    public Task<ZaloApiResult> SendTextAsync(string accessToken, string userId, string text, CancellationToken ct)
    {
        var r = TextResult?.Invoke(accessToken) ?? ZaloApiResult.Success();
        if (r.Ok) Texts.Add((accessToken, userId, text));
        return Task.FromResult(r);
    }

    public Task<ZaloApiResult> SendImageAsync(string accessToken, string userId, byte[] png, string caption, CancellationToken ct)
    {
        Images.Add((userId, caption));
        return Task.FromResult(ZaloApiResult.Success());
    }

    public Func<string, ZaloTokenResult>? ExchangeResult { get; set; }
    public ZaloOaProfileResult ProfileResult { get; set; } = new(true, "999888777", "Trạm Sạc Hồng Thanh", 0, null);

    public Task<ZaloTokenResult> RefreshTokenAsync(string appId, string appSecret, string refreshToken, CancellationToken ct)
    {
        Refreshes++;
        return Task.FromResult(new ZaloTokenResult(true, "token-moi-" + Refreshes, "refresh-moi", 90000, null));
    }

    public Task<ZaloTokenResult> ExchangeAuthCodeAsync(string appId, string appSecret, string code, string codeVerifier, CancellationToken ct) =>
        Task.FromResult(ExchangeResult?.Invoke(code) ?? new ZaloTokenResult(true, "oauth-access", "oauth-refresh", 90000, null));

    public Task<ZaloOaProfileResult> GetOaProfileAsync(string accessToken, CancellationToken ct) =>
        Task.FromResult(ProfileResult);

    public Task<ZaloApiResult> GetOaInfoAsync(string accessToken, CancellationToken ct) => Task.FromResult(ZaloApiResult.Success("OA"));

    public Task<byte[]?> DownloadAsync(string url, long maxBytes, CancellationToken ct) => Task.FromResult(Image);

    public string LastText => Texts.Count == 0 ? "" : Texts[^1].Text;
    public string AllTo(string user) => string.Join("\n---\n", Texts.Where(t => t.User == user).Select(t => t.Text));
}

public sealed class FakeReader : IReceiptReader
{
    public AiReadResult Result { get; set; } = new() { Success = false };
    public Task<AiReadResult> ReadAsync(byte[] image, string mime, CancellationToken ct = default) => Task.FromResult(Result);
    public ScreenReadResult? Screen { get; set; }
    public Task<ScreenReadResult?> ReadScreenAsync(byte[] image, string mime, CancellationToken ct = default) => Task.FromResult(Screen);
}

/// <summary>Luồng Zalo OA: gửi ảnh, liên kết, OTP, thông báo gom tin, việc định kỳ.</summary>
public class ZaloFlowTests : IDisposable
{
    private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
        .Options;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "evs-zalo-" + Guid.NewGuid().ToString("N"));
    private readonly StorageOptions _storage;
    private readonly SystemDbFactory _dbf;
    private readonly ZaloSecretProtector _secrets = new(new EphemeralDataProtectionProvider());
    private readonly ZaloOptions _zo = new() { PublicUrl = "https://evs.test", WorkerEnabled = false, GioYenLang = false };
    private readonly FakeZaloApi _api = new();
    private readonly FakeReader _reader = new();
    private readonly DateTime _start = TestIds.Sec(DateTime.Now.AddHours(-3));
    private const int OaChung = 1, OaB = 2;

    public ZaloFlowTests()
    {
        _storage = new StorageOptions { Root = _root };
        Directory.CreateDirectory(_storage.TempDir);
        _dbf = new SystemDbFactory(_options);

        using var db = _dbf.Create();
        db.Tenants.AddRange(new Tenant { Id = 1, Ten = "Chủ A" }, new Tenant { Id = 2, Ten = "Chủ B" });
        db.Stations.AddRange(
            new Station { Id = 10, TenantId = 1, MaTram = "C.LDO12762", TenTram = "Trạm sạc Lê Duẩn", DonGiaKwh = 3858m },
            new Station { Id = 20, TenantId = 2, MaTram = "C.HCM00001", TenTram = "Trạm sạc Nguyễn Văn Linh" });
        db.Rewards.Add(new Reward { Id = 100, TenantId = 1, Ten = "Rửa xe", SoDiem = 40 });
        db.ZaloOas.AddRange(
            new ZaloOa { Id = OaChung, Ten = "TramHub", OaId = "111", AppId = "900", AccessTokenMaHoa = _secrets.Protect("tok") },
            new ZaloOa { Id = OaB, TenantId = 2, Ten = "Trạm B", OaId = "222", AppId = "901", AccessTokenMaHoa = _secrets.Protect("tokB") });
        db.Roles.Add(new IdentityRole { Id = "r-owner", Name = Roles.ChuDauTu, NormalizedName = "CHUDAUTU" });
        db.Users.Add(new ApplicationUser { Id = "owner1", UserName = "0911111111", HoTen = "Chủ trạm A", TenantId = 1 });
        db.UserRoles.Add(new IdentityUserRole<string> { UserId = "owner1", RoleId = "r-owner" });
        db.SaveChanges();
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* bỏ qua */ }
    }

    private ZaloSender Sender() => new(_api, new ZaloTokenService(_api, _secrets, NullLogger<ZaloTokenService>.Instance), _zo);

    private ZaloConversationService Conv() => new(_dbf, Sender(), _reader, new ClaimService(_dbf, _storage, NullLogger<ClaimService>.Instance),
        new DriverChargeService(_dbf, _reader, _storage, NullLogger<DriverChargeService>.Instance), new RedemptionService(_dbf), _zo, _storage, NullLogger<ZaloConversationService>.Instance);

    private async Task SendAsync(string json, int oa = OaChung)
    {
        await using var db = _dbf.Create();
        var ev = new ZaloInbound { ZaloOaId = oa, SuKien = "x", NoiDungJson = json, NhanLuc = DateTime.Now };
        db.ZaloInbounds.Add(ev);
        await db.SaveChangesAsync();
        await Conv().ProcessAsync(db, ev);
    }

    private static string Oa(int oa) => oa == OaChung ? "111" : "222";

    private Task TextAsync(string user, string text, int oa = OaChung) =>
        SendAsync(JsonSerializer.Serialize(new { event_name = "user_send_text", sender = new { id = user }, recipient = new { id = Oa(oa) }, message = new { text, msg_id = Guid.NewGuid().ToString() } }), oa);

    private Task ImageAsync(string user, int oa = OaChung)
    {
        var bytes = new byte[64];
        Random.Shared.NextBytes(bytes);
        bytes[0] = 0xFF; bytes[1] = 0xD8; bytes[2] = 0xFF;
        _api.Image = bytes;
        return SendAsync(JsonSerializer.Serialize(new
        {
            event_name = "user_send_image", sender = new { id = user }, recipient = new { id = Oa(oa) },
            message = new { msg_id = Guid.NewGuid().ToString(), attachments = new[] { new { type = "image", payload = new { url = "https://f1.zdn.vn/a.jpg" } } } },
        }), oa);
    }

    private Task SharePhoneAsync(string user, string phone, int oa = OaChung) =>
        SendAsync(JsonSerializer.Serialize(new { event_name = "user_submit_info", sender = new { id = user }, recipient = new { id = Oa(oa) }, info = new { phone, name = "Nguyễn Văn An" } }), oa);

    private void AiReads(string diaChi = "Trạm sạc Lê Duẩn, 123 Lê Duẩn, Đà Nẵng", decimal kwh = 47.71m, string? id = null) =>
        _reader.Result = new AiReadResult
        {
            Success = true, Provider = "Test", Model = "m",
            Data = new ReceiptData
            {
                LaPhieuSac = true, MaPhien = id ?? TestIds.For(_start), BatDau = _start.AddSeconds(-_start.Second),
                Kwh = kwh, TongTien = Math.Round(kwh * 3858m), DiaChi = diaChi,
            },
        };

    private async Task<ZaloFollower> FollowerAsync(string user, int oa = OaChung)
    {
        await using var db = _dbf.Create();
        return await db.ZaloFollowers.AsNoTracking().SingleAsync(f => f.ZaloUserId == user && f.ZaloOaId == oa);
    }

    /// <summary>Liên kết bằng mã LK (như nhân viên cấp tại quầy).</summary>
    private async Task<int> LinkAsync(string user, string phone = "0912345678", int oa = OaChung)
    {
        await SharePhoneAsync(user, phone, oa);     // biểu mẫu Zalo chỉ cho tên hiển thị, không liên kết
        Assert.Null((await FollowerAsync(user, oa)).CustomerId);
        int cid;
        await using (var db = _dbf.Create())
        {
            var c = await db.Customers.FirstOrDefaultAsync(x => x.SoDienThoai == phone);
            if (c == null) db.Customers.Add(c = new Customer { SoDienThoai = phone, HoTen = "Nguyễn Văn An" });
            await db.SaveChangesAsync();
            cid = c.Id;
        }
        await TextAsync(user, "LK " + await new ZaloLinkService(_dbf).CreateCodeAsync(cid, null), oa);
        return (await FollowerAsync(user, oa)).CustomerId!.Value;
    }

    // ------------------------------------------------------------ chào + menu

    [Fact]
    public async Task Unknown_text_always_gets_greeting_and_menu()
    {
        await TextAsync("u1", "trạm mở cửa mấy giờ vậy");
        Assert.Contains("👋 Chào bạn!", _api.LastText);
        Assert.Contains("1️⃣ Xem điểm", _api.LastText);

        await LinkAsync("u1");                    // đã chia sẻ tên → chào theo tên
        await TextAsync("u1", "alo");
        Assert.Contains("👋 Chào Nguyễn Văn An!", _api.LastText);
    }

    [Fact]
    public async Task Menu_digits_run_commands()
    {
        await LinkAsync("u1");
        await TextAsync("u1", "1");
        Assert.Contains("Bạn chưa có điểm", _api.LastText);
        await TextAsync("u1", "5");
        Assert.Contains("Cách tích điểm", _api.LastText);
        await TextAsync("u1", "6");               // khách không phải quản trị → menu
        Assert.Contains("1️⃣ Xem điểm", _api.LastText);
    }

    [Fact]
    public async Task Pending_phone_state_reminds_then_shows_menu()
    {
        AiReads();
        await ImageAsync("u1");
        await TextAsync("u1", "sao lâu vậy");
        Assert.Contains("đang gửi dở một phiếu", _api.LastText);
        Assert.Contains("1️⃣ Xem điểm", _api.LastText);
        Assert.Equal(ZaloStates.ChoSoDienThoai, (await FollowerAsync("u1")).TrangThai);
    }

    [Fact]
    public async Task One_still_confirms_when_draft_waits_for_confirmation()
    {
        AiReads();
        await ImageAsync("u1");
        await TextAsync("u1", "0912345678");
        await TextAsync("u1", "hả");                // đang chờ xác nhận: chỉ nhắc, không hiện menu số
        Assert.Contains("nhắn 1 để xác nhận", _api.LastText);
        Assert.DoesNotContain("1️⃣", _api.LastText);
        await TextAsync("u1", "1");
        Assert.Contains("Đã nhận phiếu", _api.LastText);
    }

    // ------------------------------------------------------------ đổi quà trên Zalo

    private async Task GivePointsAsync(int customerId, int points)
    {
        await using var db = _dbf.Create();
        WalletLedger.Add(db, 1, customerId, LedgerType.DieuChinh, points, SourceModule.Loyalty, WalletLedger.NewAdjustmentReference(), "Thử", null, DateTime.Now);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Linked_customer_redeems_on_zalo_with_number_then_confirm()
    {
        var cid = await LinkAsync("u1");
        await GivePointsAsync(cid, 50);

        await TextAsync("u1", "2");
        Assert.Contains("1. Rửa xe — 40 điểm ✅", _api.LastText);
        Assert.Equal(ZaloStates.ChonQua, (await FollowerAsync("u1")).TrangThai);

        await TextAsync("u1", "1");                 // chọn quà số 1 (không phải "xác nhận")
        Assert.Contains("Đổi \"Rửa xe\"", _api.LastText);
        Assert.Contains("còn 10 điểm", _api.LastText);
        await using (var db = _dbf.Create()) Assert.False(await db.Redemptions.AnyAsync());

        await TextAsync("u1", "1");                 // xác nhận
        Assert.Contains("Đổi quà thành công", _api.LastText);
        Assert.Single(_api.Images);
        Assert.Null((await FollowerAsync("u1")).TrangThai);

        await TextAsync("u1", "1");                 // nhắn lại "1" → chỉ là mục Xem điểm, không đổi thêm
        Assert.Contains("10 điểm", _api.LastText);
        await using var db2 = _dbf.Create();
        var red = await db2.Redemptions.SingleAsync();
        Assert.Equal(cid, red.CustomerId);
        var refId = red.Id.ToString();
        Assert.Equal(-40, await db2.PointLedgers.Where(l => l.SourceModule == SourceModule.PartnerRedeem && l.ReferenceId == refId).SumAsync(l => l.SoDiem));
        Assert.Contains(await db2.PointLedgers.Select(l => l.NguoiTaoTen).ToListAsync(), n => n == "Khách hàng (Zalo)");
    }

    [Fact]
    public async Task Not_enough_points_lists_rewards_without_waiting_for_choice()
    {
        var cid = await LinkAsync("u1");
        await GivePointsAsync(cid, 10);
        await TextAsync("u1", "qua");
        Assert.Contains("chưa đủ điểm", _api.LastText);
        Assert.Null((await FollowerAsync("u1")).TrangThai);
    }

    [Fact]
    public async Task Ranking_shows_only_when_owner_turns_it_on_and_customer_can_hide()
    {
        var cid = await LinkAsync("u1");
        await GivePointsAsync(cid, 10);
        await TextAsync("u1", "xep hang");
        Assert.Contains("chưa mở bảng xếp hạng", _api.LastText);
        await TextAsync("u1", "diem");
        Assert.DoesNotContain("XEP HANG", _api.LastText);

        await using (var db = _dbf.Create())
        {
            (await db.Tenants.FirstAsync(t => t.Id == 1)).BangXepHang = LeaderboardMode.TatCa;
            await db.SaveChangesAsync();
        }
        await TextAsync("u1", "diem");
        Assert.Contains("Nhắn XEP HANG", _api.LastText);
        await TextAsync("u1", "xep hang");
        Assert.Contains("Khách sạc nhiều tháng", _api.LastText);
        await TextAsync("u1", "an xep hang");
        Assert.Contains("Đã ẩn", _api.LastText);
        await TextAsync("u1", "xep hang");
        Assert.Contains("HIEN XEP HANG", _api.LastText);

        await TextAsync("la", "xep hang");          // Zalo chưa liên kết → không xem được
        Assert.DoesNotContain("🏆", _api.LastText);
    }

    [Fact]
    public async Task Wrong_number_cancel_and_other_command_leave_reward_step()
    {
        var cid = await LinkAsync("u1");
        await GivePointsAsync(cid, 50);
        await TextAsync("u1", "2");
        await TextAsync("u1", "5");
        Assert.Contains("Không có quà số 5", _api.LastText);
        await TextAsync("u1", "0");
        Assert.Contains("Đã thôi đổi quà", _api.LastText);
        Assert.Null((await FollowerAsync("u1")).TrangThai);

        await TextAsync("u1", "2");
        await TextAsync("u1", "diem");              // nhắn việc khác → bỏ bước đổi quà
        Assert.Contains("50 điểm", _api.LastText);
        Assert.Null((await FollowerAsync("u1")).TrangThai);
        await using var db = _dbf.Create();
        Assert.False(await db.Redemptions.AnyAsync());
    }

    [Fact]
    public async Task Typed_phone_is_not_enough_to_redeem()
    {
        await TextAsync("u1", "0912345678");        // SĐT tự gõ → chỉ SoDienThoaiTam
        await TextAsync("u1", "2");
        Assert.Contains("chưa liên kết", _api.AllTo("u1"));
        Assert.Null((await FollowerAsync("u1")).TrangThai);
        await using var db = _dbf.Create();
        Assert.False(await db.Redemptions.AnyAsync());
    }

    // ------------------------------------------------------------ gửi ảnh

    [Fact]
    public async Task Unlinked_user_sends_image_then_phone_then_confirms()
    {
        AiReads();
        await ImageAsync("u1");
        Assert.Contains("Nhắn SỐ ĐIỆN THOẠI", _api.AllTo("u1"));
        Assert.Equal(ZaloStates.ChoSoDienThoai, (await FollowerAsync("u1")).TrangThai);

        await TextAsync("u1", "0912 345 678");
        Assert.Contains("TẠO TÀI KHOẢN", _api.LastText);

        await TextAsync("u1", "1");
        Assert.Contains("Đã nhận phiếu", _api.LastText);
        Assert.Contains("báo bạn qua Zalo", _api.LastText);
        Assert.Contains("Ví chưa kích hoạt. Nhắn 4", _api.LastText);   // nhắc đặt mật khẩu
        await using var db = _dbf.Create();
        var claim = await db.PointClaims.Include(c => c.Customer).SingleAsync();
        Assert.Equal("0912345678", claim.Customer!.SoDienThoai);
        Assert.False(claim.KhachSuaTay);

        var f = await FollowerAsync("u1");
        Assert.Equal(claim.CustomerId, f.CustomerId);   // số mới, ví vừa tạo → liên kết luôn
        Assert.Null(f.TrangThai);

        await TextAsync("u1", "diem");
        Assert.Contains("+47 chờ đối soát", _api.LastText);
    }

    [Fact]
    public void Account_line_hides_name_until_zalo_is_linked()
    {
        Assert.Equal("👤 Khách hàng: Nguyễn Văn An – 0912 *** 678", ZaloText.Account("0912345678", "Nguyễn Văn An", daXacMinh: true));
        Assert.Equal("👤 Khách hàng: Nguyễn V*** A*** – 0912 *** 678", ZaloText.Account("0912345678", "Nguyễn Văn An", daXacMinh: false));
        Assert.Equal("👤 Khách hàng: 0912 *** 678", ZaloText.Account("0912345678", null, daXacMinh: true));
    }

    [Fact]
    public async Task Typed_phone_claim_reply_shows_masked_customer()
    {
        await using (var db = _dbf.Create())
        {
            db.Customers.Add(new Customer { SoDienThoai = "0912345678", HoTen = "Nguyễn Văn An" });
            await db.SaveChangesAsync();
        }
        AiReads();
        await ImageAsync("u1");
        await TextAsync("u1", "0912345678");
        await TextAsync("u1", "1");
        Assert.Contains("Đã nhận phiếu", _api.LastText);
        Assert.Contains("👤 Khách hàng: Nguyễn V*** A*** – 0912 *** 678", _api.LastText);
        Assert.DoesNotContain("Nguyễn Văn An", _api.LastText);
        Assert.DoesNotContain("báo bạn qua Zalo", _api.LastText);   // chưa liên kết → không gửi tin báo được
        Assert.Contains("nhắn KICH HOAT", _api.LastText);

        Assert.Null((await FollowerAsync("u1")).CustomerId);         // ví đã có từ trước → không tự liên kết
        await TextAsync("u1", "diem");
        Assert.Contains("chưa liên kết", _api.LastText);
        await TextAsync("u1", "otp");
        await using var db2 = _dbf.Create();
        Assert.False(await db2.CustomerOtps.AnyAsync());
    }

    // ------------------------------------------------------------ tự kích hoạt bằng phiên sạc cũ

    private string OldId(int i) => TestIds.For(_start.AddDays(-20 + i), "0123456789abcde" + i);

    /// <summary>Ví mở bằng phiếu 0 trên web, thêm các phiếu 1..n-1 (đều đã cộng điểm).</summary>
    private async Task<int> OldWalletAsync(int soPhieu, Action<Customer>? sua = null, ClaimStatus dau = ClaimStatus.DaXacNhan, int tenantCuoi = 1)
    {
        await using var db = _dbf.Create();
        var mo = DateTime.Now.AddDays(-19);
        var cus = new Customer { SoDienThoai = "0912345678", NgayTao = mo };
        sua?.Invoke(cus);
        db.Customers.Add(cus);
        await db.SaveChangesAsync();
        for (var i = 0; i < soPhieu; i++)
        {
            var tid = i == soPhieu - 1 ? tenantCuoi : 1;
            db.PointClaims.Add(new PointClaim
            {
                TenantId = tid, StationId = await db.Stations.Where(s => s.TenantId == tid).Select(s => s.Id).FirstAsync(),
                CustomerId = cus.Id, MaPhien = OldId(i), AnhPath = "x" + i, AnhSha256 = "sha" + i,
                NgayGui = mo.AddDays(i), BatDauTheoMa = _start.AddDays(-20 + i), TrangThai = i == 0 ? dau : ClaimStatus.DaXacNhan,
            });
            await db.SaveChangesAsync();
        }
        return cus.Id;
    }

    [Fact]
    public async Task Customer_activates_with_first_two_old_sessions()
    {
        var cid = await OldWalletAsync(3);
        await TextAsync("u1", "Kích hoạt");
        Assert.Contains("SỐ ĐIỆN THOẠI", _api.LastText);
        await TextAsync("u1", "0912345678");
        Assert.Contains(_start.AddDays(-20).ToString("dd/MM/yyyy"), _api.LastText);

        AiReads(id: OldId(0));
        await ImageAsync("u1");
        Assert.Contains("Đúng rồi", _api.LastText);
        Assert.Null((await FollowerAsync("u1")).CustomerId);
        await ImageAsync("u1");                              // gửi lại đúng ảnh cũ → vẫn thiếu phiên thứ hai
        Assert.Null((await FollowerAsync("u1")).CustomerId);

        await TextAsync("u1", OldId(1));                     // dán mã thay ảnh cũng được
        Assert.Equal(cid, (await FollowerAsync("u1")).CustomerId);
        Assert.Contains("Đã xác minh", _api.AllTo("u1"));
        await using var db = _dbf.Create();
        Assert.Equal(1, await db.CustomerOtps.CountAsync(o => o.CustomerId == cid));
        Assert.Equal(3, await db.PointClaims.CountAsync());  // ảnh xác minh không thành phiếu mới
    }

    [Fact]
    public async Task Single_claim_wallet_needs_only_that_session()
    {
        var cid = await OldWalletAsync(1);
        await TextAsync("u1", "kich hoat");
        await TextAsync("u1", "0912345678");
        await TextAsync("u1", OldId(0));
        Assert.Equal(cid, (await FollowerAsync("u1")).CustomerId);
    }

    [Fact]
    public async Task Later_claims_prove_nothing_and_wrong_attempts_are_limited()
    {
        await OldWalletAsync(4);
        await TextAsync("ke-gian", "kich hoat");
        await TextAsync("ke-gian", "0912345678");
        // Kẻ gian tự gửi phiếu 2, 3 của mình vào số này rồi dùng chính chúng để xác minh.
        for (var i = 0; i < 5; i++) await TextAsync("ke-gian", OldId(2 + i % 2));
        Assert.Contains("không đúng phiên", _api.LastText);
        await TextAsync("ke-gian", OldId(0));
        Assert.Contains("quá nhiều lần", _api.LastText);
        Assert.Null((await FollowerAsync("ke-gian")).CustomerId);
    }

    [Theory]
    [InlineData("mat-khau")]
    [InlineData("zalo-khac")]
    [InlineData("nhieu-chu")]
    [InlineData("vi-mo-truoc")]
    [InlineData("cho-doi-soat")]
    public async Task Wallets_that_cannot_self_activate(string ca)
    {
        var cid = await OldWalletAsync(2,
            c =>
            {
                if (ca == "mat-khau") { c.MatKhauHash = "x"; c.KichHoatLuc = DateTime.Now; }
                if (ca == "vi-mo-truoc") c.NgayTao = c.NgayTao.AddDays(-3);
            },
            ca == "cho-doi-soat" ? ClaimStatus.ChoDoiSoat : ClaimStatus.DaXacNhan, ca == "nhieu-chu" ? 2 : 1);
        if (ca == "zalo-khac") await LinkAsync("chu-that");
        await TextAsync("u1", "kich hoat");
        await TextAsync("u1", "0912345678");
        Assert.Contains(ca == "cho-doi-soat" ? "đang chờ trạm đối soát" : "chưa tự kích hoạt", _api.LastText);
        await TextAsync("u1", OldId(0));
        await TextAsync("u1", OldId(1));
        Assert.Null((await FollowerAsync("u1")).CustomerId);
        await using var db = _dbf.Create();
        Assert.False(await db.ZaloFollowers.AnyAsync(f => f.CustomerId == cid && f.ZaloUserId == "u1"));
    }

    [Fact]
    public void Activation_nudge_only_when_something_is_missing()
    {
        Assert.Null(ZaloText.ActivationNudge(true, true));
        Assert.Contains("Nhắn 4", ZaloText.ActivationNudge(true, false));
        Assert.Contains("nhân viên", ZaloText.ActivationNudge(false, false));
        Assert.Contains("Liên kết Zalo", ZaloText.ActivationNudge(false, true));
    }

    [Fact]
    public async Task Existing_account_is_masked_and_cancel_discards_draft()
    {
        await using (var db = _dbf.Create())
        {
            db.Customers.Add(new Customer { SoDienThoai = "0912345678", HoTen = "Nguyễn Văn An" });
            await db.SaveChangesAsync();
        }
        AiReads();
        await ImageAsync("u1");
        await TextAsync("u1", "0912345678");
        Assert.Contains("Nguyễn V*** A***", _api.LastText);
        Assert.DoesNotContain("Nguyễn Văn An", _api.LastText);

        await TextAsync("u1", "0");
        Assert.Contains("Đã hủy", _api.LastText);
        Assert.Empty(Directory.GetFiles(_storage.TempDir));
        await using var db2 = _dbf.Create();
        Assert.False(await db2.PointClaims.AnyAsync());
    }

    [Fact]
    public async Task Zalo_form_phone_never_takes_over_existing_wallet()
    {
        var owner = await LinkAsync("chu-that");
        await SharePhoneAsync("ke-gian", "84912345678");   // biểu mẫu Zalo sửa được số
        Assert.Null((await FollowerAsync("ke-gian")).CustomerId);
        Assert.Equal(owner, (await FollowerAsync("chu-that")).CustomerId);

        AiReads();
        await ImageAsync("ke-gian");
        await SharePhoneAsync("ke-gian", "84912345678");   // đang chờ phiếu → chỉ như số tự gõ, phải xác nhận
        Assert.Contains("Có đúng là bạn?", _api.LastText);
        await TextAsync("ke-gian", "1");
        Assert.Null((await FollowerAsync("ke-gian")).CustomerId);
        Assert.Equal(owner, (await FollowerAsync("chu-that")).CustomerId);
    }

    [Fact]
    public async Task Linked_user_image_is_submitted_directly()
    {
        await LinkAsync("u1");
        AiReads();
        await ImageAsync("u1");
        Assert.Contains("Đã nhận phiếu", _api.LastText);
        Assert.DoesNotContain(_api.Texts, t => t.Text.Contains("Nhắn 1"));
        Assert.Contains("báo bạn qua Zalo", _api.LastText);
        Assert.Contains("👤 Khách hàng: ", _api.LastText);   // nói rõ ghi cho khách nào
        Assert.Contains("0912 *** 678", _api.LastText);
        Assert.DoesNotContain("0912345678", _api.LastText);
    }

    [Fact]
    public async Task Tenant_oa_only_accepts_its_own_stations()
    {
        AiReads(); // ảnh trạm Lê Duẩn của chủ A gửi vào OA riêng của chủ B
        await LinkAsync("u9", oa: OaB);
        await ImageAsync("u9", OaB);
        Assert.Contains("Phiếu chưa được nhận", _api.LastText);
        Assert.Contains("chỉ nhận phiếu tại các trạm của Trạm B", _api.LastText);
        await using var db = _dbf.Create();
        Assert.False(await db.PointClaims.AnyAsync());
    }

    [Fact]
    public async Task Ai_failure_points_to_web_form()
    {
        _reader.Result = new AiReadResult { NoKey = true };
        await ImageAsync("u1");
        Assert.Contains("https://evs.test/TichDiem", _api.LastText);
        Assert.Empty(Directory.GetFiles(_storage.TempDir));
    }

    [Fact]
    public async Task Same_image_twice_is_refused()
    {
        await LinkAsync("u1");
        AiReads();
        await ImageAsync("u1");
        await SendAsync(JsonSerializer.Serialize(new
        {
            event_name = "user_send_image", sender = new { id = "u1" }, recipient = new { id = "111" },
            message = new { msg_id = "x", attachments = new[] { new { type = "image", payload = new { url = "https://f1.zdn.vn/a.jpg" } } } },
        }));
        Assert.Contains("đã được gửi tích điểm", _api.LastText);
    }

    // ------------------------------------------------------------ liên kết bằng mã, OTP

    [Fact]
    public async Task Link_code_from_web_links_customer_and_admin()
    {
        int cid;
        await using (var db = _dbf.Create())
        {
            var c = new Customer { SoDienThoai = "0987654321", MatKhauHash = "x", KichHoatLuc = DateTime.Now };
            db.Customers.Add(c);
            await db.SaveChangesAsync();
            cid = c.Id;
        }
        var links = new ZaloLinkService(_dbf);
        var code = await links.CreateCodeAsync(cid, null);
        await TextAsync("u2", "lk " + code.ToLowerInvariant());
        Assert.Equal(cid, (await FollowerAsync("u2")).CustomerId);

        await TextAsync("u2", "LK " + code);           // mã dùng một lần
        Assert.Contains("không đúng hoặc đã hết hạn", _api.LastText);

        var adminCode = await links.CreateCodeAsync(null, "owner1");
        await TextAsync("u3", "LK" + adminCode);
        Assert.Equal("owner1", (await FollowerAsync("u3")).UserId);
        await TextAsync("u3", "bc");
        Assert.Contains("Báo cáo ngày", _api.LastText);
    }

    [Fact]
    public async Task Only_owner_sees_and_runs_the_station_report_menu()
    {
        await using (var db = _dbf.Create())
        {
            db.Roles.Add(new IdentityRole { Id = "r-staff", Name = "Staff", NormalizedName = "STAFF" });
            db.Users.Add(new ApplicationUser { Id = "staff1", UserName = "0912222222", HoTen = "Nhân viên", TenantId = 1 });
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = "staff1", RoleId = "r-staff" });
            await db.SaveChangesAsync();
        }

        var code = await new ZaloLinkService(_dbf).CreateCodeAsync(null, "staff1");
        await TextAsync("staff-user", "LK " + code);
        await TextAsync("staff-user", "6");
        Assert.Contains("1️⃣ Xem điểm", _api.LastText);
        Assert.DoesNotContain("6️⃣ Báo cáo hôm nay", _api.LastText);

        await TextAsync("staff-user", "bc");
        Assert.Contains("Báo cáo ngày chỉ dành cho tài khoản chủ đầu tư", _api.LastText);
    }

    [Fact]
    public async Task Daily_report_counts_first_time_and_returning_customers_and_service_points()
    {
        var day = DateTime.Today;
        const int oldSessionId = 101;
        const int repeatSessionId = 102;
        const int newSessionId = 103;
        int repeatCustomerId;
        int newCustomerId;
        await using (var db = _dbf.Create())
        {
            var repeatCustomer = new Customer { SoDienThoai = "0913333333" };
            var newCustomer = new Customer { SoDienThoai = "0914444444" };
            db.Customers.AddRange(repeatCustomer, newCustomer);
            await db.SaveChangesAsync();
            repeatCustomerId = repeatCustomer.Id;
            newCustomerId = newCustomer.Id;

            var oldSessionDay = day.AddDays(-1);
            db.ImportBatches.Add(new ImportBatch { Id = 20, TenantId = 1, TenFile = "test.xlsx", Sha256 = "x" });
            db.ChargingSessions.AddRange(
                new ChargingSession
                {
                    Id = oldSessionId, TenantId = 1, StationId = 10, MaPhien = "old",
                    BatDau = oldSessionDay.AddHours(10), KetThuc = oldSessionDay.AddHours(11), ImportBatchId = 20,
                },
                new ChargingSession
                {
                    Id = repeatSessionId, TenantId = 1, StationId = 10, MaPhien = "repeat",
                    BatDau = day.AddHours(8), KetThuc = day.AddHours(9), ImportBatchId = 20,
                },
                new ChargingSession
                {
                    Id = newSessionId, TenantId = 1, StationId = 10, MaPhien = "new",
                    BatDau = day.AddHours(9), KetThuc = day.AddHours(10), ImportBatchId = 20,
                });
            db.PointClaims.AddRange(
                new PointClaim { TenantId = 1, StationId = 10, CustomerId = repeatCustomerId, MaPhien = "old", SessionId = oldSessionId, TrangThai = ClaimStatus.DaXacNhan, NgayXuLy = oldSessionDay.AddHours(12) },
                // Phiếu cộng điểm hôm nay cho phiên đã kết thúc hôm qua (Excel nhập trễ) vẫn phải được đếm.
                new PointClaim { TenantId = 1, StationId = 10, CustomerId = repeatCustomerId, MaPhien = "repeat", SessionId = repeatSessionId, TrangThai = ClaimStatus.DaXacNhan, NgayXuLy = day.AddHours(10) },
                new PointClaim { TenantId = 1, StationId = 10, CustomerId = newCustomerId, MaPhien = "new", SessionId = oldSessionId, TrangThai = ClaimStatus.DaXacNhan, NgayXuLy = day.AddHours(11) });
            WalletLedger.Add(db, 1, repeatCustomerId, LedgerType.Tru, -40, SourceModule.PartnerRedeem, "red", "Đổi quà", null, day.AddHours(1));
            WalletLedger.Add(db, 1, repeatCustomerId, LedgerType.Tru, -20, SourceModule.Pos, "pos", "POS", null, day.AddHours(1));
            WalletLedger.Add(db, 1, newCustomerId, LedgerType.Tru, -10, SourceModule.CarWash, "wash", "Rửa xe", null, day.AddHours(1));
            await db.SaveChangesAsync();
        }

        await using var reportDb = _dbf.Create();
        var report = await ZaloReports.BuildAsync(reportDb, 1, day);
        Assert.Equal(1, report.KhachLanDauTichDiem);
        Assert.Equal(1, report.KhachCuQuayLai);
        Assert.Equal(40, report.DiemDoiQua);
        Assert.Equal(20, report.DiemDungPos);
        Assert.Equal(10, report.DiemDungRuaXe);
        Assert.Equal(2, report.PhienSacTrongNgay);
    }

    [Fact]
    public async Task Owner_can_query_yesterday_report_with_station_breakdown()
    {
        var yesterday = DateTime.Today.AddDays(-1);
        await using (var db = _dbf.Create())
        {
            db.Stations.Add(new Station { Id = 11, TenantId = 1, MaTram = "ST11", TenTram = "Trạm Phụ", DangHoatDong = true });
            db.ImportBatches.Add(new ImportBatch { Id = 21, TenantId = 1, TenFile = "y.xlsx", Sha256 = "y" });
            db.ChargingSessions.AddRange(
                new ChargingSession
                {
                    Id = 201, TenantId = 1, StationId = 10, MaPhien = "y1",
                    BatDau = yesterday.AddHours(8), KetThuc = yesterday.AddHours(9),
                    Kwh = 30m, TongTien = 100000m, ImportBatchId = 21,
                },
                new ChargingSession
                {
                    Id = 202, TenantId = 1, StationId = 11, MaPhien = "y2",
                    BatDau = yesterday.AddHours(10), KetThuc = yesterday.AddHours(11),
                    Kwh = 20m, TongTien = 70000m, ImportBatchId = 21,
                });
            await db.SaveChangesAsync();
        }

        var code = await new ZaloLinkService(_dbf).CreateCodeAsync(null, "owner1");
        await TextAsync("owner-z", "LK " + code);
        await TextAsync("owner-z", "bc hôm qua");
        Assert.Contains($"Báo cáo ngày {yesterday:dd/MM/yyyy}", _api.LastText);
        Assert.Contains("Sạc điện trong ngày: 2 phiên, 50.0 kWh, 170,000 đ", _api.LastText);
        Assert.Contains("Trạm Phụ: 1 phiên, 20.0 kWh, 70,000 đ", _api.LastText);

        await TextAsync("owner-z", "bc xyz");
        Assert.Contains("Ngày báo cáo không hợp lệ", _api.LastText);
    }

    [Fact]
    public async Task Admin_of_other_tenant_cannot_link_on_tenant_oa()
    {
        var code = await new ZaloLinkService(_dbf).CreateCodeAsync(null, "owner1"); // chủ A
        await TextAsync("u3", "LK " + code, OaB);                                     // OA riêng của chủ B
        Assert.Null((await FollowerAsync("u3", OaB)).UserId);
    }

    [Fact]
    public async Task Wrong_link_codes_are_rate_limited()
    {
        for (var i = 0; i < 5; i++) await TextAsync("u4", "LK ABCDEF");
        await TextAsync("u4", "LK ABCDEF");
        Assert.Contains("quá nhiều lần", _api.LastText);
    }

    [Fact]
    public async Task Otp_via_zalo_logs_in_once_and_is_not_logged()
    {
        await LinkAsync("u1");
        await TextAsync("u1", "otp");
        var code = Regex.Match(_api.LastText, @"\b\d{6}\b").Value;
        Assert.NotEmpty(code);

        await using (var db = _dbf.Create())
            Assert.DoesNotContain(await db.ZaloOutbounds.Select(o => o.NoiDung).ToListAsync(), t => t.Contains(code));

        var otp = new OtpService(_dbf);
        Assert.True((await otp.VerifyAsync("0912345678", code)).Ok);
        Assert.False((await otp.VerifyAsync("0912345678", code)).Ok); // dùng một lần
    }

    [Fact]
    public async Task Otp_is_burned_after_five_wrong_attempts()
    {
        await LinkAsync("u1");
        await TextAsync("u1", "otp");
        var code = Regex.Match(_api.LastText, @"\b\d{6}\b").Value;
        var wrong = code == "000000" ? "111111" : "000000";
        var otp = new OtpService(_dbf);
        for (var i = 0; i < OtpRules.MaxAttempts; i++) Assert.False((await otp.VerifyAsync("0912345678", wrong)).Ok);
        Assert.False((await otp.VerifyAsync("0912345678", code)).Ok);
    }

    [Fact]
    public async Task Unlinked_user_cannot_get_otp()
    {
        await TextAsync("u1", "0912345678"); // tự nhắn số — chưa xác minh
        await TextAsync("u1", "otp");
        Assert.DoesNotMatch(@"\b\d{6}\b", _api.LastText);
        Assert.Contains("chưa liên kết", _api.LastText);
    }

    [Fact]
    public async Task Web_otp_delivery_respects_seven_day_window()
    {
        await LinkAsync("u1");
        var delivery = new ZaloOtpDelivery(_dbf, Sender(), _zo);
        Assert.Equal(OtpDeliveryResult.DaGui, await delivery.SendAsync("0912345678"));
        Assert.Equal(OtpDeliveryResult.KhongGui, await delivery.SendAsync("0999999999"));

        await using (var db = _dbf.Create())
        {
            var f = await db.ZaloFollowers.SingleAsync();
            f.TuongTacCuoi = DateTime.Now.AddDays(-8);
            await db.SaveChangesAsync();
        }
        Assert.Equal(OtpDeliveryResult.KhongGui, await delivery.SendAsync("0912345678"));
    }

    [Fact]
    public async Task Codes_command_sends_qr_images()
    {
        var cid = await LinkAsync("u1");
        await using (var db = _dbf.Create())
        {
            db.Redemptions.Add(new Redemption { TenantId = 1, CustomerId = cid, RewardId = 100, TenQua = "Rửa xe", SoDiem = 40, MaKhuyenMai = "ABCD2345", HetHan = DateTime.Now.AddDays(5) });
            await db.SaveChangesAsync();
        }
        await TextAsync("u1", "ma");
        Assert.Contains("EV-ABCD-2345", _api.AllTo("u1"));
        Assert.Single(_api.Images);
    }

    // ------------------------------------------------------------ thông báo gom tin

    private async Task ImportAsync(decimal kwh)
    {
        var parsed = new SessionParseResult();
        parsed.Rows.Add(new SessionRow { RowNumber = 2, MaPhien = TestIds.For(_start), MaTram = "C.LDO12762", BatDau = _start, Kwh = kwh, Model = "SC_60kW" });
        var ctx = new FixedTenantContext(1, userId: "owner1", userName: "Chủ A");
        await using var db = new AppDbContext(_options, ctx);
        await new SessionImportService(db, ctx).ImportRowsAsync(parsed, "phien.xlsx", "sha");
    }

    private async Task<int> RunOutboxAsync(DateTime? now = null)
    {
        await using var db = _dbf.Create();
        return await new ZaloOutboxProcessor(Sender(), _zo).RunAsync(db, now ?? DateTime.Now.AddMinutes(2));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Instant_credit_shows_balance_only_when_linked(bool daLienKet)
    {
        await ImportAsync(47.73m);                  // đã có Excel → cộng điểm ngay khi gửi
        if (daLienKet) await LinkAsync("u1");
        AiReads();
        await ImageAsync("u1");
        if (!daLienKet)
        {
            await using (var db = _dbf.Create())
            {
                db.Customers.Add(new Customer { SoDienThoai = "0912345678" });
                await db.SaveChangesAsync();
            }
            await TextAsync("u1", "0912345678");
            await TextAsync("u1", "1");
        }
        Assert.Contains("Đã cộng 47 điểm", _api.LastText);
        if (daLienKet) Assert.Contains("Số dư Chủ A: 47 điểm", _api.LastText);
        else
        {
            Assert.DoesNotContain("Số dư Chủ A", _api.LastText);
            Assert.Contains("Ví chưa kích hoạt", _api.LastText);
        }
    }

    [Fact]
    public async Task Reconcile_credit_is_sent_once_with_balance()
    {
        await LinkAsync("u1");
        AiReads();
        await ImageAsync("u1");
        _api.Texts.Clear();

        await ImportAsync(47.73m);
        Assert.Equal(0, await RunOutboxAsync(DateTime.Now));       // chờ gom tin
        Assert.Equal(1, await RunOutboxAsync());
        Assert.Contains("Đã cộng 47 điểm", _api.LastText);
        Assert.Contains("👤 Khách hàng: ", _api.LastText);
        Assert.Contains("0912 *** 678", _api.LastText);
        Assert.Contains("Số dư Chủ A: 47 điểm", _api.LastText);
        Assert.Equal(0, await RunOutboxAsync());                     // không gửi lại
        await using var db = _dbf.Create();
        Assert.Equal(ZaloOutboundStatus.DaGui, (await db.ZaloOutbounds.SingleAsync(o => o.Loai == ZaloKinds.CongDiem)).TrangThai);
    }

    [Fact]
    public async Task Customer_notices_wait_for_morning_but_security_does_not()
    {
        var cid = await LinkAsync("u1");
        _api.Texts.Clear();
        _zo.GioYenLang = true;
        var dem = DateTime.Today.AddHours(23);
        await using (var db = _dbf.Create())
        {
            db.ZaloOutbounds.Add(new ZaloOutbound { DoiTuong = ZaloRecipientKind.Khach, TenantId = 1, CustomerId = cid, Loai = ZaloKinds.CongDiem, NoiDung = "cộng", TaoLuc = dem });
            db.ZaloOutbounds.Add(new ZaloOutbound { DoiTuong = ZaloRecipientKind.Khach, TenantId = 1, CustomerId = cid, Loai = ZaloKinds.BaoMat, NoiDung = "bảo mật", TaoLuc = dem });
            (await db.ZaloFollowers.SingleAsync()).TuongTacCuoi = dem;
            await db.SaveChangesAsync();
        }
        Assert.Equal(1, await RunOutboxAsync(dem.AddMinutes(5)));
        Assert.Contains("bảo mật", _api.LastText);
        Assert.DoesNotContain("cộng", _api.LastText);
        Assert.Equal(0, await RunOutboxAsync(dem.AddHours(7).AddMinutes(59)));   // 6:59 vẫn chờ
        Assert.Equal(1, await RunOutboxAsync(dem.AddHours(8)));                  // 7:00 gửi
        Assert.Contains("cộng", _api.LastText);
        Assert.False(ZaloQuietHours.IsQuiet(DateTime.Today.AddHours(20).AddMinutes(59)));
    }

    [Fact]
    public async Task Several_notifications_become_one_message()
    {
        var cid = await LinkAsync("u1");
        _api.Texts.Clear();
        await using (var db = _dbf.Create())
        {
            ZaloNotify.Customer(db, 1, cid, ZaloKinds.MaHetHan, "Mã 1 sắp hết hạn");
            ZaloNotify.Customer(db, 1, cid, ZaloKinds.MaHetHan, "Mã 2 sắp hết hạn");
            await db.SaveChangesAsync();
        }
        Assert.Equal(1, await RunOutboxAsync());
        Assert.Single(_api.Texts);
        Assert.Contains("2 thông báo", _api.LastText);
    }

    [Fact]
    public async Task Notifications_are_skipped_outside_window_or_without_link()
    {
        var cid = await LinkAsync("u1");
        await using (var db = _dbf.Create())
        {
            (await db.ZaloFollowers.SingleAsync()).TuongTacCuoi = DateTime.Now.AddDays(-8);
            ZaloNotify.Customer(db, 1, cid, ZaloKinds.CongDiem, "a");
            ZaloNotify.Customer(db, 1, cid + 99, ZaloKinds.CongDiem, "b");
            await db.SaveChangesAsync();
        }
        _api.Texts.Clear();
        Assert.Equal(0, await RunOutboxAsync());
        Assert.Empty(_api.Texts);
        await using var db2 = _dbf.Create();
        Assert.All(await db2.ZaloOutbounds.Where(o => o.DoiTuong == ZaloRecipientKind.Khach).ToListAsync(),
            o => Assert.Equal(ZaloOutboundStatus.BoQua, o.TrangThai));
    }

    [Fact]
    public async Task Tenant_with_own_disabled_oa_gets_no_messages()
    {
        await using (var db = _dbf.Create())
        {
            (await db.ZaloOas.SingleAsync(o => o.Id == OaB)).DangBat = false;
            ZaloNotify.Owners(db, 2, ZaloKinds.BaoCao, "x");
            await db.SaveChangesAsync();
        }
        await RunOutboxAsync();
        await using var db2 = _dbf.Create();
        Assert.Equal("Chủ đầu tư chưa kết nối Zalo OA.", (await db2.ZaloOutbounds.SingleAsync()).Loi);
    }

    [Fact]
    public async Task Owner_gets_review_alert_with_link()
    {
        var code = await new ZaloLinkService(_dbf).CreateCodeAsync(null, "owner1");
        await TextAsync("boss", "LK " + code);
        _api.Texts.Clear();

        // Phiếu lệch số kWh với Excel → cần xem lại → báo chủ đầu tư.
        await ImportAsync(30m);
        await LinkAsync("u1");
        AiReads();
        await ImageAsync("u1");
        await RunOutboxAsync();
        var toBoss = _api.AllTo("boss");
        Assert.Contains("cần xem lại", toBoss);
        Assert.Contains("https://evs.test/Manage/PhieuTichDiem", toBoss);
    }

    [Fact]
    public async Task Rejection_by_staff_notifies_customer()
    {
        await LinkAsync("u1");
        AiReads();
        await ImageAsync("u1");
        _api.Texts.Clear();
        await using (var db = _dbf.Create())
        {
            var c = await db.PointClaims.Include(x => x.Station).SingleAsync();
            ZaloNotify.Customer(db, c.TenantId, c.CustomerId, ZaloKinds.TuChoi, ZaloText.Rejected(c.MaPhien, c.Station!.TenTram, "Ảnh bị chỉnh sửa",
                ZaloText.Account("0912345678", "Nguyễn Văn An", daXacMinh: true)));
            await db.SaveChangesAsync();
        }
        await RunOutboxAsync();
        Assert.Contains("Lý do: Ảnh bị chỉnh sửa", _api.LastText);
    }

    // ------------------------------------------------------------ token, việc định kỳ

    [Fact]
    public async Task Expired_token_is_refreshed_and_token_error_retried()
    {
        await using (var db = _dbf.Create())
        {
            var oa = await db.ZaloOas.SingleAsync(o => o.Id == OaChung);
            oa.AppSecretMaHoa = _secrets.Protect("app-secret");
            oa.RefreshTokenMaHoa = _secrets.Protect("refresh");
            oa.TokenHetHan = DateTime.Now.AddMinutes(-1);
            await db.SaveChangesAsync();
        }
        await TextAsync("u1", "menu");
        Assert.Equal(1, _api.Refreshes);
        Assert.Equal("token-moi-1", _api.Texts[^1].Token);

        // Token bị Zalo từ chối giữa chừng → làm mới và gửi lại 1 lần.
        _api.TextResult = t => t == "token-moi-1" ? ZaloApiResult.Fail(-216, "Access token is invalid") : ZaloApiResult.Success();
        await TextAsync("u1", "menu");
        Assert.Equal(2, _api.Refreshes);
        Assert.Equal("token-moi-2", _api.Texts[^1].Token);
        await using var db2 = _dbf.Create();
        var saved = await db2.ZaloOas.SingleAsync(o => o.Id == OaChung);
        Assert.Equal("token-moi-2", _secrets.Unprotect(saved.AccessTokenMaHoa));
    }

    [Fact]
    public async Task Daily_jobs_run_once_per_day()
    {
        var cid = await LinkAsync("u1");
        await using (var db = _dbf.Create())
        {
            db.Redemptions.Add(new Redemption { TenantId = 1, CustomerId = cid, RewardId = 100, TenQua = "Rửa xe", SoDiem = 40, MaKhuyenMai = "ABCD2345", HetHan = DateTime.Today.AddDays(1).AddHours(23) });
            await db.SaveChangesAsync();
        }
        var jobs = new ZaloDailyJobs(_zo);
        var morning = DateTime.Today.AddHours(9).AddMinutes(30);
        await using (var db = _dbf.Create())
        {
            await jobs.RunDueAsync(db, morning);
            await jobs.RunDueAsync(db, morning.AddMinutes(5));
        }
        await using var db2 = _dbf.Create();
        Assert.Equal(1, await db2.ZaloOutbounds.CountAsync(o => o.Loai == ZaloKinds.MaHetHan));
        Assert.Equal(2, await db2.ZaloOutbounds.CountAsync(o => o.Loai == ZaloKinds.NhacExcel)); // cả 2 chủ đầu tư chưa nhập hôm qua
        Assert.True((await db2.Redemptions.SingleAsync()).DaNhacHetHan);
        Assert.Equal(4, await db2.ScheduledJobRuns.CountAsync()); // nhắc Excel, nhắc mã, nhắc gia hạn, thưởng liên kết Zalo
        Assert.Equal(0, await db2.ZaloOutbounds.CountAsync(o => o.Loai == ZaloKinds.GiaHan)); // gói không giới hạn: không nhắc
    }

    [Fact]
    public async Task OAuth_pkce_connects_tenant_oa_and_blocks_wrong_user_or_duplicate_oa()
    {
        var opts = new ZaloOptions
        {
            PublicUrl = "https://tramhub.vn",
            AppId = "2491946577951111185",
            AppSecret = "app-secret-test",
            OaSecret = "oa-webhook-secret",
        };
        var dp = DataProtectionProvider.Create("test-oauth-" + Guid.NewGuid());
        var svc = new ZaloOAuthService(dp, opts, _secrets, _api, _dbf);

        var url = svc.BuildAuthorizeUrl(tenantId: 1, userId: "owner-1", returnUrl: "/Manage/ZaloOa");
        Assert.StartsWith("https://oauth.zaloapp.com/v4/oa/permission?app_id=2491946577951111185", url);
        Assert.Contains("redirect_uri=https%3A%2F%2Ftramhub.vn%2Foa%2Fcallback", url);
        Assert.Contains("code_challenge=", url);

        // Lấy state từ URL
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query);
        var state = query["state"]!;

        // Sai người dùng → từ chối (chống CSRF)
        var badUser = await svc.CompleteAsync("auth-code-1", state, null, "owner-khac", 1, false);
        Assert.False(badUser.Ok);

        // Đúng người dùng → lưu OA riêng cho Tenant 1
        var ok = await svc.CompleteAsync("auth-code-1", state, null, "owner-1", 1, false);
        Assert.True(ok.Ok, ok.Message);
        Assert.Equal("/Manage/ZaloOa", ok.ReturnUrl);

        await using (var db = _dbf.Create())
        {
            var saved = await db.ZaloOas.SingleAsync(o => o.TenantId == 1);
            Assert.Equal("999888777", saved.OaId);
            Assert.Equal("Trạm Sạc Hồng Thanh", saved.Ten);
            Assert.Equal("2491946577951111185", saved.AppId);
            Assert.Equal("oauth-access", _secrets.Unprotect(saved.AccessTokenMaHoa));
            Assert.Equal("oauth-refresh", _secrets.Unprotect(saved.RefreshTokenMaHoa));
            Assert.Equal("oa-webhook-secret", _secrets.Unprotect(saved.OaSecretMaHoa));
        }

        // Chủ đầu tư 2 cố gắn trùng OA ID 999888777 → bị chặn
        var url2 = svc.BuildAuthorizeUrl(tenantId: 2, userId: "owner-2", returnUrl: "/Manage/ZaloOa");
        var state2 = System.Web.HttpUtility.ParseQueryString(new Uri(url2).Query)["state"]!;
        var dup = await svc.CompleteAsync("auth-code-2", state2, null, "owner-2", 2, false);
        Assert.False(dup.Ok);
        Assert.Contains("chủ đầu tư khác", dup.Message);
    }

    [Fact]
    public async Task Expired_receipt_image_is_rejected_before_asking_phone()
    {
        var oldStart = DateTime.Now.AddDays(-10);
        var expiredId = TestIds.For(oldStart);
        AiReads(id: expiredId);

        await ImageAsync("u-expired");

        Assert.Contains("quá 7 ngày", _api.LastText);
        Assert.DoesNotContain("số điện thoại", _api.LastText, StringComparison.OrdinalIgnoreCase);
        var follower = await FollowerAsync("u-expired");
        Assert.Null(follower.TrangThai);
    }

    // ------------------------------------------------------------ nhập Excel qua Zalo (chủ trạm)

    private static byte[] BuildVGreenExcel(params (string MaPhien, string MaTram, DateTime BatDau, decimal Kwh)[] rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("PhienSac");
        ws.Cell(1, 1).Value = "Mã Giao Dịch Sạc";
        ws.Cell(1, 2).Value = "Mã Trạm";
        ws.Cell(1, 3).Value = "Model";
        ws.Cell(1, 4).Value = "Thời Gian Bắt Đầu Sạc";
        ws.Cell(1, 5).Value = "Tổng Điện Tiêu Thụ (kWh)";
        ws.Cell(1, 6).Value = "Tổng Tiền";
        for (var i = 0; i < rows.Length; i++)
        {
            var r = i + 2;
            ws.Cell(r, 1).Value = rows[i].MaPhien;
            ws.Cell(r, 2).Value = rows[i].MaTram;
            ws.Cell(r, 3).Value = "SC_60kW_V3";
            ws.Cell(r, 4).Value = rows[i].BatDau.ToString("dd/MM/yyyy HH:mm:ss");
            ws.Cell(r, 5).Value = rows[i].Kwh;
            ws.Cell(r, 6).Value = Math.Round(rows[i].Kwh * 3858m);
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private Task FileAsync(string user, byte[]? content, string fileName = "vgreen.xlsx", string fileType = "xlsx", int oa = OaChung)
    {
        _api.Image = content;
        return SendAsync(JsonSerializer.Serialize(new
        {
            event_name = "user_send_file",
            sender = new { id = user },
            recipient = new { id = Oa(oa) },
            message = new
            {
                msg_id = Guid.NewGuid().ToString(),
                attachments = new[]
                {
                    new
                    {
                        type = "file",
                        payload = new
                        {
                            url = "https://file.zalo.me/s/v2/download?id=123",
                            name = fileName,
                            type = fileType,
                            size = content?.Length ?? 100,
                        },
                    },
                },
            },
        }), oa);
    }

    [Fact]
    public async Task Owner_sends_excel_file_imports_sessions_and_reconciles_claim()
    {
        // Khách u1 gửi ảnh phiếu sạc (chờ đối soát)
        await LinkAsync("u1");
        AiReads();
        await ImageAsync("u1");

        // Chủ trạm A liên kết Zalo
        var code = await new ZaloLinkService(_dbf).CreateCodeAsync(null, "owner1");
        await TextAsync("boss", "LK " + code);
        _api.Texts.Clear();

        // Chủ trạm gửi file Excel V-Green qua Zalo
        var excel = BuildVGreenExcel((TestIds.For(_start), "C.LDO12762", _start, 47.73m));
        await FileAsync("boss", excel, "vgreen-hom-nay.xlsx");

        var toBoss = _api.AllTo("boss");
        Assert.Contains("Đang nhập dữ liệu và đối soát", toBoss, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Đã nhập file vgreen-hom-nay.xlsx", toBoss);
        Assert.Contains("Phiên mới: 1", toBoss);
        Assert.Contains("Đối soát xong: 1 phiếu (+47 điểm cho khách)", toBoss);
        Assert.Contains("https://evs.test/Manage/NhapExcel/ChiTiet/", toBoss);

        await using (var db = _dbf.Create())
        {
            var batch = await db.ImportBatches.SingleAsync();
            Assert.Equal("Chủ trạm A (Zalo)", batch.NguoiNhapTen);
            Assert.Equal(1, batch.SoMoi);
            Assert.Equal(ClaimStatus.DaXacNhan, (await db.PointClaims.SingleAsync()).TrangThai);
            Assert.Contains(await db.AuditLogs.Select(a => a.HanhDong).ToListAsync(), h => h == "Nhập Excel phiên sạc");
        }

        // Khách nhận thông báo cộng điểm qua hàng đợi Zalo
        Assert.Equal(1, await RunOutboxAsync());
        Assert.Contains("Đã cộng 47 điểm", _api.AllTo("u1"));

        // Gửi lại cùng file → không sinh trùng
        _api.Texts.Clear();
        await FileAsync("boss", excel, "vgreen-hom-nay.xlsx");
        Assert.Contains("Phiên mới: 0", _api.LastText);
        Assert.Contains("Đã có sẵn (bỏ qua): 1", _api.LastText);
    }

    [Fact]
    public async Task Non_owner_sending_file_is_not_imported()
    {
        var excel = BuildVGreenExcel((TestIds.For(_start), "C.LDO12762", _start, 20m));

        // Khách thường gửi tệp → giữ thông báo hướng dẫn gửi ảnh
        await LinkAsync("u1");
        _api.Texts.Clear();
        await FileAsync("u1", excel);
        Assert.Contains("dạng ảnh, không gửi tệp", _api.LastText);

        // Nhân viên (không phải ChuDauTu) gửi tệp → từ chối
        await using (var db = _dbf.Create())
        {
            db.Roles.Add(new IdentityRole { Id = "r-staff", Name = Roles.NhanVien, NormalizedName = "NHANVIEN" });
            db.Users.Add(new ApplicationUser { Id = "staff1", UserName = "0922222222", HoTen = "Nhân viên A", TenantId = 1 });
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = "staff1", RoleId = "r-staff" });
            await db.SaveChangesAsync();
        }
        var staffCode = await new ZaloLinkService(_dbf).CreateCodeAsync(null, "staff1");
        await TextAsync("staff-zalo", "LK " + staffCode);
        _api.Texts.Clear();
        await FileAsync("staff-zalo", excel);
        Assert.Contains("chỉ dành cho tài khoản chủ đầu tư", _api.LastText);

        await using var db2 = _dbf.Create();
        Assert.False(await db2.ImportBatches.AnyAsync());
    }

    [Fact]
    public async Task Owner_file_validation_rejects_non_xlsx_corrupt_and_disabled_module()
    {
        var code = await new ZaloLinkService(_dbf).CreateCodeAsync(null, "owner1");
        await TextAsync("boss", "LK " + code);
        _api.Texts.Clear();

        // Sai định dạng (.pdf)
        await FileAsync("boss", [1, 2, 3], "bao-cao.pdf", "pdf");
        Assert.Contains("Chỉ nhận file Excel (.xlsx)", _api.LastText);

        // File .xlsx hỏng
        await FileAsync("boss", [1, 2, 3, 4], "hong.xlsx", "xlsx");
        Assert.Contains("❌ Không đọc được file", _api.LastText);

        // Chủ đầu tư tắt module Loyalty
        await using (var db = _dbf.Create())
        {
            (await db.Tenants.SingleAsync(t => t.Id == 1)).EnableLoyalty = false;
            await db.SaveChangesAsync();
        }
        var excel = BuildVGreenExcel((TestIds.For(_start), "C.LDO12762", _start, 20m));
        await FileAsync("boss", excel);
        Assert.Contains("chưa bật tính năng tích điểm", _api.LastText);

        await using var db2 = _dbf.Create();
        Assert.False(await db2.ImportBatches.AnyAsync());
    }
}
