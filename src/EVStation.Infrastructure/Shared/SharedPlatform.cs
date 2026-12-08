using EVStation.Core.Shared.Wallet;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Shared.Ai;
using EVStation.Infrastructure.Shared.Discovery;
using EVStation.Infrastructure.Shared.Media;
using EVStation.Infrastructure.Shared.Wallet;
using Microsoft.Extensions.DependencyInjection;

namespace EVStation.Infrastructure.Shared;

public static class SharedPlatform
{
    /// <summary>Dịch vụ nền tảng dùng chung cho mọi module: CSDL hệ thống, ví điểm, bộ gọi AI, tài khoản khách.</summary>
    public static IServiceCollection AddSharedPlatform(this IServiceCollection services)
    {
        services.AddScoped<SystemDbFactory>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IWalletService, WalletService>();
        services.AddScoped<CustomerAccountService>();
        services.AddSingleton<StationDirectoryCache>();
        services.AddScoped<IStationDirectory, StationDirectory>();
        services.AddScoped<StationPhotoService>();

        services.AddSingleton<AiKeyProtector>();
        services.AddHttpClient<GeminiVisionProvider>(c => c.Timeout = TimeSpan.FromSeconds(90));
        services.AddHttpClient<OpenAiVisionProvider>(c => c.Timeout = TimeSpan.FromSeconds(90));
        services.AddTransient<IAiVisionProvider>(sp => sp.GetRequiredService<GeminiVisionProvider>());
        services.AddTransient<IAiVisionProvider>(sp => sp.GetRequiredService<OpenAiVisionProvider>());
        services.AddSingleton<IAiVisionProvider, AnthropicVisionProvider>();
        services.AddScoped<IAiVisionGateway, RotatingAiVisionGateway>();
        return services;
    }
}
