using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TramHub.Core.Loyalty;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Loyalty;

/// <summary>Mỗi 30 phút: dò lại phiên cho phiếu ảnh màn hình trụ và cộng điểm phiếu đã đủ 7 ngày.</summary>
internal sealed class DriverChargeWorker(IServiceScopeFactory scopes, ILogger<DriverChargeWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try { await RunAsync(stoppingToken); }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested) { log.LogError(ex, "Tác vụ phiếu ảnh trụ lỗi"); }
                await Task.Delay(TimeSpan.FromMinutes(30), stoppingToken);
            }
        }
        catch (OperationCanceledException) { /* ứng dụng dừng */ }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var dbf = scope.ServiceProvider.GetRequiredService<SystemDbFactory>();
        var now = DateTime.Now;
        List<int> tenants;
        await using (var db = dbf.Create())
            tenants = await db.DriverCharges
                .Where(x => x.TrangThai == DriverChargeStatus.ChoDoiSoat || x.TrangThai == DriverChargeStatus.KhongThay)
                .Select(x => x.TenantId).Distinct().ToListAsync(ct);
        foreach (var t in tenants)
        {
            await using var db = dbf.Create();
            await DriverChargeReconciler.MatchAsync(db, t, now, ct);
        }
        await DriverChargeReconciler.SettleAsync(dbf, now, log, ct);
    }
}
