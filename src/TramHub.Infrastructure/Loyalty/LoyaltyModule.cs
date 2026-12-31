using Microsoft.Extensions.DependencyInjection;
using TramHub.Core.Shared;

namespace TramHub.Infrastructure.Loyalty;

public static class LoyaltyModule
{
    /// <summary>Module Tích điểm sạc: nhập Excel phiên sạc, phiếu ảnh (AI đọc), đối soát, quà và mã khuyến mãi.</summary>
    public static IServiceCollection AddLoyaltyModule(this IServiceCollection services)
    {
        services.AddScoped<SessionImportService>();
        services.AddScoped<IReceiptReader, ReceiptReader>();
        services.AddScoped<ClaimService>();
        services.AddScoped<DriverChargeService>();
        services.AddHostedService<DriverChargeWorker>();
        services.AddMemoryCache();
        services.AddScoped<StationBusyQueries>();
        services.AddScoped<RedemptionService>();
        services.AddScoped<ICustomerChargingStats, LoyaltyChargingStats>();
        return services;
    }
}
