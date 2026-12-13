using System.Net;
using System.Net.Mail;
using TramHub.Core.Shared.Notifications;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TramHub.Infrastructure.Shared.Email;

/// <summary>Cấu hình mục "Email" trong appsettings. Để trống Host = không gửi email (không xếp hàng).</summary>
public sealed class EmailOptions
{
    public string Host { get; set; } = "";
    /// <summary>587 (STARTTLS). Cổng 465 (SSL ngay từ đầu) KHÔNG hỗ trợ.</summary>
    public int Port { get; set; } = 587;
    public bool Ssl { get; set; } = true;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string From { get; set; } = "";
    public string FromName { get; set; } = "";

    /// <summary>Tên thương hiệu và địa chỉ web công khai (gán từ mục Site khi khởi động) — dùng trong nội dung thư.</summary>
    public string ThuongHieu { get; set; } = "";
    public string PublicUrl { get; set; } = "";

    public bool Enabled => !string.IsNullOrWhiteSpace(Host) && EmailRules.IsValidAddress(From);

    public string Url(string path) => PublicUrl.TrimEnd('/') + "/" + path.TrimStart('/');
}

/// <summary>Xếp thư vào hàng đợi (người gọi tự SaveChanges — thư đi cùng giao dịch nghiệp vụ).</summary>
public sealed class EmailQueue
{
    private readonly EmailOptions _o;

    public EmailQueue(EmailOptions o) => _o = o;

    public EmailOptions Options => _o;

    public bool Add(AppDbContext db, string? den, string loai, string tieuDe, string html, int? tenantId = null)
    {
        if (!_o.Enabled || !EmailRules.IsValidAddress(den)) return false;
        db.EmailMessages.Add(new EmailMessage
        {
            TenantId = tenantId,
            Den = den!.Trim(),
            Loai = loai,
            TieuDe = tieuDe.Length > 200 ? tieuDe[..200] : tieuDe,
            NoiDungHtml = html,
            TaoLuc = DateTime.Now,
        });
        return true;
    }

    /// <summary>Thư theo khung chung (tiêu đề + đoạn văn + một nút).</summary>
    public bool Add(AppDbContext db, string? den, string loai, string tieuDe, IEnumerable<string> doan, string? nutChu = null, string? nutLink = null, int? tenantId = null) =>
        Add(db, den, loai, tieuDe, EmailRules.Layout(_o.ThuongHieu, tieuDe, doan, nutChu, nutLink), tenantId);
}

/// <summary>Gửi thư trong hàng đợi mỗi phút (tối đa 20 thư / lượt).</summary>
internal sealed class EmailWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly EmailOptions _o;
    private readonly ILogger<EmailWorker> _log;

    public EmailWorker(IServiceScopeFactory scopes, EmailOptions o, ILogger<EmailWorker> log)
    {
        _scopes = scopes;
        _o = o;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_o.Enabled) return;
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                await using var db = scope.ServiceProvider.GetRequiredService<SystemDbFactory>().Create();
                await SendPendingAsync(db, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _log.LogError(ex, "Tác vụ gửi email lỗi");
            }
            try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task SendPendingAsync(AppDbContext db, CancellationToken ct)
    {
        var now = DateTime.Now;
        var batch = await db.EmailMessages
            .Where(m => m.GuiLuc == null && m.SoLanThu < EmailRules.MaxTries && (m.ThuLaiSau == null || m.ThuLaiSau <= now))
            .OrderBy(m => m.Id).Take(20).ToListAsync(ct);
        if (batch.Count == 0) return;

        using var smtp = new SmtpClient(_o.Host, _o.Port)
        {
            EnableSsl = _o.Ssl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 20_000,
        };
        if (!string.IsNullOrEmpty(_o.User)) smtp.Credentials = new NetworkCredential(_o.User, _o.Password);

        foreach (var m in batch)
        {
            m.SoLanThu++;
            try
            {
                using var mail = new MailMessage
                {
                    From = new MailAddress(_o.From, string.IsNullOrWhiteSpace(_o.FromName) ? _o.ThuongHieu : _o.FromName),
                    Subject = m.TieuDe,
                    Body = m.NoiDungHtml,
                    IsBodyHtml = true,
                    SubjectEncoding = System.Text.Encoding.UTF8,
                    BodyEncoding = System.Text.Encoding.UTF8,
                };
                mail.To.Add(m.Den);
                await smtp.SendMailAsync(mail, ct);
                m.GuiLuc = DateTime.Now;
                m.LoiCuoi = null;
            }
            catch (Exception ex) when (ex is SmtpException or FormatException or InvalidOperationException)
            {
                m.LoiCuoi = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                m.ThuLaiSau = EmailRules.NextTry(DateTime.Now, m.SoLanThu);
                _log.LogWarning(ex, "Gửi email #{Id} ({Loai}) lỗi lần {Lan}", m.Id, m.Loai, m.SoLanThu);
            }
            await db.SaveChangesAsync(ct);
        }
    }
}
