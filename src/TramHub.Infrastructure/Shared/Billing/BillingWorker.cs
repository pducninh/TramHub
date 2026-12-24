using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TramHub.Infrastructure.Shared.Billing;

/// <summary>Việc chạy tối đa một lần mỗi ngày (chỉ mục duy nhất ScheduledJobRuns chặn chạy trùng).</summary>
public static class DailyJob
{
    public static async Task<bool> RunOnceAsync(AppDbContext db, string key, DateTime now, Func<Task<string>> job, CancellationToken ct)
    {
        var day = now.Date;
        if (await db.ScheduledJobRuns.AnyAsync(j => j.Khoa == key && j.Ngay == day, ct)) return false;
        var run = new ScheduledJobRun { Khoa = key, Ngay = day, ChayLuc = now };
        db.ScheduledJobRuns.Add(run);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.Entry(run).State = EntityState.Detached;
            return false;
        }
        run.KetQua = await job();
        await db.SaveChangesAsync(ct);
        return true;
    }
}

/// <summary>Tác vụ nền gói cước: mỗi ngày tạo sẵn hóa đơn gia hạn (nhắc qua Zalo do kênh Zalo đảm nhận).</summary>
internal sealed class BillingWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<BillingWorker> _log;

    public BillingWorker(IServiceScopeFactory scopes, ILogger<BillingWorker> log)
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
                var billing = sp.GetRequiredService<BillingService>();
                var clock = sp.GetRequiredService<TimeProvider>();
                await DailyJob.RunOnceAsync(db, "goi-hoa-don-gia-han", clock.GetLocalNow().DateTime,
                    async () => $"Tạo {await billing.CreateRenewalInvoicesAsync(db, stoppingToken)} hóa đơn", stoppingToken);
                var now = clock.GetLocalNow().DateTime;
                await DailyJob.RunOnceAsync(db, "diem-het-han", now,
                    async () => $"Trừ điểm hết hạn {await Wallet.PointExpiry.RunAsync(db, now, stoppingToken)} ví", stoppingToken);
                await DailyJob.RunOnceAsync(db, "thuong-gioi-thieu", now,
                    async () => $"Thưởng giới thiệu {await Wallet.Referrals.RunAsync(db, now, stoppingToken)} cặp", stoppingToken);
                await DailyJob.RunOnceAsync(db, "thuong-kich-hoat", now,
                    async () => $"Thưởng kích hoạt {await Wallet.WelcomeBonus.RunActivatedAsync(db, now, stoppingToken)} khách", stoppingToken);
                await DailyJob.RunOnceAsync(db, "het-mo-tam", now, async () =>
                {
                    var expired = await billing.ExpireProofsAsync(db, stoppingToken);
                    if (expired.Count > 0 && sp.GetService<IPaymentProofNotifier>() is { } notifier)
                    {
                        foreach (var p in expired) await notifier.ProvisionExpiredAsync(db, p, stoppingToken);
                        await db.SaveChangesAsync(stoppingToken);
                    }
                    return $"Hết hạn mở tạm {expired.Count} hóa đơn";
                }, stoppingToken);
                if (now.Hour is >= 9 and < 21)
                {
                    var email = sp.GetRequiredService<Email.EmailQueue>();
                    await DailyJob.RunOnceAsync(db, "email-nhac-gia-han", now,
                        async () => $"Gửi {await BillingService.EmailRenewalRemindersAsync(db, email, now, stoppingToken)} email", stoppingToken);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _log.LogError(ex, "Tác vụ nền gói cước lỗi");
            }
            try { await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
