using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Integrations;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Integrations;

namespace TramHub.Tests;

/// <summary>API mở + webhook: khóa, chữ ký, chặn địa chỉ nội bộ, phát tán theo chủ đầu tư, thử lại, tự tắt, dọn nhật ký.</summary>
public class IntegrationTests
{
    private readonly SystemDbFactory _dbf;
    private const int Chu = 1, Khac = 2;

    public IntegrationTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbf = new SystemDbFactory(options);
        using var db = _dbf.Create();
        db.Tenants.AddRange(new Tenant { Id = Chu, Ten = "Chủ" }, new Tenant { Id = Khac, Ten = "Khác" });
        db.SaveChanges();
    }

    [Fact]
    public void Key_has_prefix_and_hash_matches()
    {
        var (full, prefix, hash) = IntegrationRules.NewKey();
        Assert.StartsWith(IntegrationRules.KeyStart + prefix + "_", full);
        Assert.Equal(prefix, IntegrationRules.PrefixOf(full));
        Assert.True(IntegrationRules.HashEquals(hash, IntegrationRules.Hash(full)));
        Assert.False(IntegrationRules.HashEquals(hash, IntegrationRules.Hash(full + "x")));
        Assert.NotEqual(full, IntegrationRules.NewKey().Full);
        Assert.Null(IntegrationRules.PrefixOf("abc"));
        Assert.Null(IntegrationRules.PrefixOf("thk_12_xyz"));
        Assert.Null(IntegrationRules.PrefixOf(null));
    }

    [Fact]
    public void Signature_is_hmac_of_timestamp_and_body()
    {
        // HMAC-SHA256("key", "1.{}") — giá trị cố định để bên nhận đối chiếu cách tính.
        var a = IntegrationRules.Sign("key", 1, "{}");
        Assert.Equal(64, a.Length);
        Assert.Equal(a, IntegrationRules.Sign("key", 1, "{}"));
        Assert.NotEqual(a, IntegrationRules.Sign("key", 2, "{}"));
        Assert.NotEqual(a, IntegrationRules.Sign("khac", 1, "{}"));
    }

    [Theory]
    [InlineData("https://hooks.example.com/tram", true)]
    [InlineData("http://hooks.example.com/tram", false)]
    [InlineData("https://localhost/x", false)]
    [InlineData("https://may.local/x", false)]
    [InlineData("https://10.0.0.5/x", false)]
    [InlineData("https://192.168.1.2/x", false)]
    [InlineData("https://169.254.169.254/latest", false)]
    [InlineData("https://127.0.0.1/x", false)]
    [InlineData("https://hooks.example.com:8443/x", false)]
    [InlineData("https://u:p@hooks.example.com/x", false)]
    [InlineData("https://8.8.8.8/x", true)]
    [InlineData("", false)]
    public void Url_must_be_public_https(string url, bool ok) =>
        Assert.Equal(ok, IntegrationRules.ValidateUrl(url, out _) == null);

    [Fact]
    public void Private_ips_are_not_public()
    {
        Assert.False(IntegrationRules.IsPublic(IPAddress.Parse("172.20.0.1")));
        Assert.False(IntegrationRules.IsPublic(IPAddress.Parse("100.64.0.1")));
        Assert.False(IntegrationRules.IsPublic(IPAddress.Parse("::1")));
        Assert.False(IntegrationRules.IsPublic(IPAddress.Parse("fd00::1")));
        Assert.False(IntegrationRules.IsPublic(IPAddress.Parse("::ffff:10.0.0.1")));
        Assert.True(IntegrationRules.IsPublic(IPAddress.Parse("1.1.1.1")));
    }

    [Fact]
    public async Task Fan_out_only_to_subscribed_endpoints_of_same_tenant()
    {
        await using (var db = _dbf.Create())
        {
            db.WebhookEndpoints.AddRange(
                new WebhookEndpoint { Id = 1, TenantId = Chu, Url = "https://a.example.com/h", SecretMaHoa = "x", SuKien = WebhookEvents.CongDiem },
                new WebhookEndpoint { Id = 2, TenantId = Chu, Url = "https://b.example.com/h", SecretMaHoa = "x", SuKien = WebhookEvents.BanHang },
                new WebhookEndpoint { Id = 3, TenantId = Chu, Url = "https://c.example.com/h", SecretMaHoa = "x", SuKien = WebhookEvents.CongDiem, DangBat = false },
                new WebhookEndpoint { Id = 4, TenantId = Khac, Url = "https://d.example.com/h", SecretMaHoa = "x", SuKien = WebhookEvents.CongDiem });
            Webhooks.Enqueue(db, Chu, WebhookEvents.CongDiem, new { maPhien = "P1", soDiem = 12 });
            await db.SaveChangesAsync();
        }
        await using (var db = _dbf.Create())
        {
            Assert.Equal(1, await WebhookWorker.FanOutAsync(db, DateTime.Now, default));
            Assert.Equal(0, await WebhookWorker.FanOutAsync(db, DateTime.Now, default)); // không phát tán hai lần
        }
        await using (var db = _dbf.Create())
        {
            var d = Assert.Single(db.WebhookDeliveries);
            Assert.Equal(1, d.EndpointId);
            Assert.Equal(Chu, d.TenantId);
        }
    }

    [Fact]
    public async Task Deliver_signs_request_and_retries_with_backoff()
    {
        var protector = new WebhookSecretProtector(new EphemeralDataProtectionProvider());
        var handler = new FakeHandler(HttpStatusCode.InternalServerError);
        var sender = new WebhookSender(new FakeFactory(handler));
        var now = new DateTime(2026, 12, 14, 9, 0, 0);
        await using (var db = _dbf.Create())
        {
            db.WebhookEndpoints.Add(new WebhookEndpoint { Id = 1, TenantId = Chu, Url = "https://a.example.com/h", SecretMaHoa = protector.Protect("whs_bi_mat"), SuKien = WebhookEvents.CongDiem });
            Webhooks.Enqueue(db, Chu, WebhookEvents.CongDiem, new { maPhien = "P1", tram = "Trạm Hà Nội" });
            await db.SaveChangesAsync();
            await WebhookWorker.FanOutAsync(db, now, default);
        }

        await using (var db = _dbf.Create())
        {
            Assert.Equal(0, await WebhookWorker.DeliverDueAsync(db, sender, protector, now, default));
            var d = db.WebhookDeliveries.Single();
            Assert.Equal(WebhookDeliveryStatus.ChoGui, d.TrangThai);
            Assert.Equal(1, d.SoLanThu);
            Assert.Equal(now.AddMinutes(1), d.LanThuTiep);
            Assert.Equal(500, d.MaPhanHoi);
            // chưa tới hạn thử lại → không gửi
            Assert.Equal(0, await WebhookWorker.DeliverDueAsync(db, sender, protector, now.AddSeconds(30), default));
            Assert.Equal(1, handler.Calls);
        }

        handler.Status = HttpStatusCode.OK;
        await using (var db = _dbf.Create())
        {
            Assert.Equal(1, await WebhookWorker.DeliverDueAsync(db, sender, protector, now.AddMinutes(2), default));
            var d = db.WebhookDeliveries.Include(x => x.Endpoint).Single();
            Assert.Equal(WebhookDeliveryStatus.DaGui, d.TrangThai);
            Assert.Equal(0, d.Endpoint!.LoiLienTiep);
        }

        var req = handler.Last!;
        Assert.Contains("Trạm Hà Nội", req.Body); // giữ nguyên tiếng Việt
        var ts = long.Parse(req.Headers["X-Webhook-Timestamp"]);
        Assert.Equal("sha256=" + IntegrationRules.Sign("whs_bi_mat", ts, req.Body), req.Headers["X-Webhook-Signature"]);
        Assert.Equal(WebhookEvents.CongDiem, req.Headers["X-Webhook-Event"]);
    }

    [Fact]
    public async Task Endpoint_disabled_after_many_consecutive_errors()
    {
        var protector = new WebhookSecretProtector(new EphemeralDataProtectionProvider());
        var sender = new WebhookSender(new FakeFactory(new FakeHandler(HttpStatusCode.BadGateway)));
        var now = DateTime.Now;
        await using (var db = _dbf.Create())
        {
            db.WebhookEndpoints.Add(new WebhookEndpoint { Id = 1, TenantId = Chu, Url = "https://a.example.com/h", SecretMaHoa = protector.Protect("s"), SuKien = WebhookEvents.CongDiem, LoiLienTiep = IntegrationRules.TatSauLoiLienTiep - 1 });
            Webhooks.Enqueue(db, Chu, WebhookEvents.CongDiem, new { });
            await db.SaveChangesAsync();
            await WebhookWorker.FanOutAsync(db, now, default);
            await WebhookWorker.DeliverDueAsync(db, sender, protector, now, default);
        }
        await using (var db = _dbf.Create())
        {
            var ep = db.WebhookEndpoints.Single();
            Assert.False(ep.DangBat);
            Assert.Equal("HTTP 502", ep.LoiCuoi);
        }
    }

    [Fact]
    public async Task Purge_removes_old_events_but_keeps_pending()
    {
        var now = DateTime.Now;
        await using (var db = _dbf.Create())
        {
            db.WebhookEndpoints.Add(new WebhookEndpoint { Id = 1, TenantId = Chu, Url = "https://a.example.com/h", SecretMaHoa = "x", SuKien = WebhookEvents.CongDiem });
            var cu = Webhooks.Enqueue(db, Chu, WebhookEvents.CongDiem, new { });
            cu.TaoLuc = now.AddDays(-40); cu.PhatTanLuc = now.AddDays(-40);
            var cho = Webhooks.Enqueue(db, Chu, WebhookEvents.CongDiem, new { });
            cho.TaoLuc = now.AddDays(-40); cho.PhatTanLuc = now.AddDays(-40);
            db.WebhookDeliveries.Add(new WebhookDelivery { TenantId = Chu, Event = cho, EndpointId = 1, TrangThai = WebhookDeliveryStatus.ChoGui });
            db.WebhookDeliveries.Add(new WebhookDelivery { TenantId = Chu, Event = cu, EndpointId = 1, TrangThai = WebhookDeliveryStatus.DaGui });
            Webhooks.Enqueue(db, Chu, WebhookEvents.CongDiem, new { }).PhatTanLuc = now; // mới
            await db.SaveChangesAsync();
        }
        await using (var db = _dbf.Create())
        {
            Assert.Equal(1, await WebhookWorker.PurgeAsync(db, now, default));
            Assert.Equal(2, db.WebhookEvents.Count());
        }
    }

    private sealed record Captured(string Body, Dictionary<string, string> Headers);

    private sealed class FakeHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = status;
        public int Calls { get; private set; }
        public Captured? Last { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Last = new Captured(await request.Content!.ReadAsStringAsync(ct),
                request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value)));
            return new HttpResponseMessage(Status);
        }
    }

    private sealed class FakeFactory(HttpMessageHandler h) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(h, disposeHandler: false);
    }
}
