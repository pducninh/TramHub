using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TramHub.Infrastructure.CarWash;

/// <summary>Tác vụ nền nhẹ định kỳ dọn lượt rửa quá hạn, giải phóng khoang treo và dọn PointHolds hết hạn.</summary>
internal sealed class CarWashCleanupWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<CarWashCleanupWorker> _log;

    public CarWashCleanupWorker(IServiceScopeFactory scopes, ILogger<CarWashCleanupWorker> log)
    {
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                using var scope = _scopes.CreateScope();
                var svc = scope.ServiceProvider.GetRequiredService<CarWashService>();
                await svc.CleanupExpiredAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Lỗi tác vụ nền dọn lượt rửa xe quá hạn.");
            }
        }
    }
}
