using Microsoft.Extensions.DependencyInjection;

namespace EVStation.Infrastructure.Loyalty;

public static class LoyaltyModule
{
    /// <summary>Module Tích điểm sạc: nhập Excel phiên sạc, phiếu ảnh (AI đọc), đối soát, quà và mã khuyến mãi.</summary>
    public static IServiceCollection AddLoyaltyModule(this IServiceCollection services)
    {
        services.AddScoped<SessionImportService>();
        services.AddScoped<IReceiptReader, ReceiptReader>();
        services.AddScoped<ClaimService>();
        services.AddScoped<RedemptionService>();
        return services;
    }
}
