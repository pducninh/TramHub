using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TramHub.Core.Shared.Integrations;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Shared.Integrations;

/// <summary>
/// Xếp hàng sự kiện webhook — gọi trong CÙNG lần SaveChanges với dữ liệu nghiệp vụ (không gửi HTTP ở đây).
/// <see cref="WebhookWorker"/> phát tán tới các địa chỉ đã đăng ký và gửi.
/// </summary>
public static class Webhooks
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
    };

    public static WebhookEvent Enqueue(AppDbContext db, int tenantId, string loai, object data)
    {
        var e = new WebhookEvent { TenantId = tenantId, Loai = loai, DuLieu = JsonSerializer.Serialize(data, Json), TaoLuc = DateTime.Now };
        db.WebhookEvents.Add(e);
        return e;
    }

    /// <summary>Thân tin gửi đi: { id, loai, thoiGian, duLieu }.</summary>
    public static string Body(WebhookEvent e) =>
        $"{{\"id\":\"{e.MaSuKien}\",\"loai\":\"{e.Loai}\",\"thoiGian\":\"{e.TaoLuc:yyyy-MM-ddTHH:mm:ss}\",\"duLieu\":{e.DuLieu}}}";
}

/// <summary>Mã hóa khóa ký webhook (Data Protection, khóa ở App_Data/dp-keys).</summary>
public sealed class WebhookSecretProtector
{
    private readonly IDataProtector _p;
    public WebhookSecretProtector(IDataProtectionProvider provider) => _p = provider.CreateProtector("TramHub.Webhook.v1");
    public string Protect(string s) => _p.Protect(s);

    public string? Unprotect(string cipher)
    {
        try { return _p.Unprotect(cipher); }
        catch { return null; }
    }
}

public sealed record WebhookSendResult(bool Ok, int? Status, string? Error);

/// <summary>Gửi một tin webhook. HttpClient riêng: chỉ kết nối tới IP công khai (kiểm lúc kết nối — chống DNS trỏ vào mạng nội bộ), không theo chuyển hướng.</summary>
public sealed class WebhookSender
{
    public const string ClientName = "webhook";
    private readonly IHttpClientFactory _http;

    public WebhookSender(IHttpClientFactory http) => _http = http;

    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(5),
        ConnectCallback = async (ctx, ct) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, ct);
            var ip = addresses.FirstOrDefault(IntegrationRules.IsPublic)
                     ?? throw new HttpRequestException("Địa chỉ webhook trỏ vào mạng nội bộ.");
            if (addresses.Any(a => !IntegrationRules.IsPublic(a))) throw new HttpRequestException("Địa chỉ webhook trỏ vào mạng nội bộ.");
            var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(ip, ctx.DnsEndPoint.Port), ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
    };

    public async Task<WebhookSendResult> SendAsync(string url, string secret, WebhookEvent e, CancellationToken ct)
    {
        if (IntegrationRules.ValidateUrl(url, out _) is { } bad) return new(false, null, bad);
        var body = Webhooks.Body(e);
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        req.Headers.Add("X-Webhook-Id", e.MaSuKien);
        req.Headers.Add("X-Webhook-Event", e.Loai);
        req.Headers.Add("X-Webhook-Timestamp", ts.ToString());
        req.Headers.Add("X-Webhook-Signature", "sha256=" + IntegrationRules.Sign(secret, ts, body));
        try
        {
            using var res = await _http.CreateClient(ClientName).SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            var code = (int)res.StatusCode;
            return code is >= 200 and < 300 ? new(true, code, null) : new(false, code, $"HTTP {code}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            return new(false, null, ex is TaskCanceledException ? "Quá thời gian chờ (10 giây)" : ex.Message.Length > 200 ? ex.Message[..200] : ex.Message);
        }
    }
}

/// <summary>Tác vụ nền: phát tán sự kiện thành lượt gửi, gửi lượt tới hạn, thử lại theo lùi dần, tự tắt địa chỉ lỗi liên tục.</summary>
public sealed class WebhookWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<WebhookWorker> _log;
    private DateTime _nextPurge = DateTime.MinValue;

    public WebhookWorker(IServiceScopeFactory scopes, ILogger<WebhookWorker> log)
    {
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken); }
        catch (OperationCanceledException) { return; }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var sp = scope.ServiceProvider;
                await using var db = sp.GetRequiredService<SystemDbFactory>().Create();
                await FanOutAsync(db, DateTime.Now, stoppingToken);
                await DeliverDueAsync(db, sp.GetRequiredService<WebhookSender>(), sp.GetRequiredService<WebhookSecretProtector>(), DateTime.Now, stoppingToken);
                if (DateTime.Now >= _nextPurge) { await PurgeAsync(db, DateTime.Now, stoppingToken); _nextPurge = DateTime.Now.AddHours(1); }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _log.LogError(ex, "Tác vụ webhook lỗi");
            }
            try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Mỗi sự kiện chưa phát tán → một lượt gửi cho mỗi địa chỉ đang bật có đăng ký loại sự kiện đó.</summary>
    public static async Task<int> FanOutAsync(AppDbContext db, DateTime now, CancellationToken ct)
    {
        var events = await db.WebhookEvents.Where(e => e.PhatTanLuc == null).OrderBy(e => e.Id).Take(200).ToListAsync(ct);
        if (events.Count == 0) return 0;
        var tids = events.Select(e => e.TenantId).Distinct().ToList();
        var endpoints = await db.WebhookEndpoints.AsNoTracking().Where(x => x.DangBat && tids.Contains(x.TenantId)).ToListAsync(ct);
        var n = 0;
        foreach (var e in events)
        {
            foreach (var ep in endpoints.Where(x => x.TenantId == e.TenantId && (e.Loai == WebhookEvents.Thu || x.Events.Contains(e.Loai))))
            {
                db.WebhookDeliveries.Add(new WebhookDelivery { TenantId = e.TenantId, EndpointId = ep.Id, EventId = e.Id, LanThuTiep = now, TaoLuc = now });
                n++;
            }
            e.PhatTanLuc = now;
        }
        await db.SaveChangesAsync(ct);
        return n;
    }

    public static async Task<int> DeliverDueAsync(AppDbContext db, WebhookSender sender, WebhookSecretProtector secrets, DateTime now, CancellationToken ct)
    {
        var due = await db.WebhookDeliveries.Include(d => d.Event).Include(d => d.Endpoint)
            .Where(d => d.TrangThai == WebhookDeliveryStatus.ChoGui && d.LanThuTiep <= now)
            .OrderBy(d => d.LanThuTiep).Take(50).ToListAsync(ct);
        var ok = 0;
        foreach (var d in due)
        {
            var ep = d.Endpoint!;
            if (!ep.DangBat)
            {
                d.TrangThai = WebhookDeliveryStatus.Loi;
                d.Loi = "Địa chỉ đã tắt";
                continue;
            }
            var secret = secrets.Unprotect(ep.SecretMaHoa);
            var r = secret == null ? new WebhookSendResult(false, null, "Không giải mã được khóa ký (đã mất khóa dp-keys?)")
                                   : await sender.SendAsync(ep.Url, secret, d.Event!, ct);
            d.SoLanThu++;
            d.MaPhanHoi = r.Status;
            d.GuiLuc = DateTime.Now;
            if (r.Ok)
            {
                d.TrangThai = WebhookDeliveryStatus.DaGui;
                d.Loi = null;
                ep.LoiLienTiep = 0;
                ok++;
            }
            else
            {
                d.Loi = r.Error;
                ep.LoiLienTiep++;
                ep.LoiCuoi = r.Error;
                if (d.SoLanThu >= IntegrationRules.MaxAttempts) d.TrangThai = WebhookDeliveryStatus.Loi;
                else d.LanThuTiep = now.Add(IntegrationRules.Backoff(d.SoLanThu));
                if (ep.LoiLienTiep >= IntegrationRules.TatSauLoiLienTiep) ep.DangBat = false;
            }
        }
        await db.SaveChangesAsync(ct);
        return ok;
    }

    /// <summary>Dọn sự kiện đã phát tán quá <see cref="IntegrationRules.GiuNhatKyNgay"/> ngày và không còn lượt chờ gửi (lượt gửi xóa theo).</summary>
    public static async Task<int> PurgeAsync(AppDbContext db, DateTime now, CancellationToken ct)
    {
        var cutoff = now.AddDays(-IntegrationRules.GiuNhatKyNgay);
        var old = await db.WebhookEvents
            .Where(e => e.PhatTanLuc != null && e.TaoLuc < cutoff
                        && !db.WebhookDeliveries.Any(d => d.EventId == e.Id && d.TrangThai == WebhookDeliveryStatus.ChoGui))
            .OrderBy(e => e.Id).Take(1000).ToListAsync(ct);
        if (old.Count == 0) return 0;
        db.WebhookEvents.RemoveRange(old);
        await db.SaveChangesAsync(ct);
        return old.Count;
    }
}


internal sealed class IntegrationModel :
    IEntityTypeConfiguration<ApiKey>, IEntityTypeConfiguration<WebhookEndpoint>,
    IEntityTypeConfiguration<WebhookEvent>, IEntityTypeConfiguration<WebhookDelivery>
{
    public void Configure(EntityTypeBuilder<ApiKey> e)
    {
        e.Property(x => x.Ten).HasMaxLength(100).IsRequired();
        e.Property(x => x.Prefix).HasMaxLength(IntegrationRules.PrefixLength).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.Prefix).IsUnique();
        e.Property(x => x.KeyHash).HasMaxLength(64).IsUnicode(false).IsRequired();
        e.Property(x => x.NguoiTao).HasMaxLength(150);
        e.Ignore(x => x.ConHieuLuc);
    }

    public void Configure(EntityTypeBuilder<WebhookEndpoint> e)
    {
        e.Property(x => x.Url).HasMaxLength(500).IsRequired();
        e.Property(x => x.SecretMaHoa).HasMaxLength(1000).IsRequired();
        e.Property(x => x.SuKien).HasMaxLength(300).IsUnicode(false);
        e.Property(x => x.LoiCuoi).HasMaxLength(300);
        e.Ignore(x => x.Events);
    }

    public void Configure(EntityTypeBuilder<WebhookEvent> e)
    {
        e.Property(x => x.MaSuKien).HasMaxLength(32).IsUnicode(false).IsRequired();
        e.Property(x => x.Loai).HasMaxLength(50).IsUnicode(false).IsRequired();
        e.HasIndex(x => x.PhatTanLuc);
        e.HasIndex(x => new { x.TenantId, x.TaoLuc });
    }

    public void Configure(EntityTypeBuilder<WebhookDelivery> e)
    {
        e.Property(x => x.Loi).HasMaxLength(300);
        e.HasIndex(x => new { x.TrangThai, x.LanThuTiep });
        e.HasIndex(x => new { x.TenantId, x.TaoLuc });
        e.HasOne(x => x.Event).WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
        e.HasOne(x => x.Endpoint).WithMany().HasForeignKey(x => x.EndpointId).OnDelete(DeleteBehavior.Cascade);
    }
}
