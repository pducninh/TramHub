using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace TramHub.Infrastructure.Channels.Zalo;

public static class ZaloChannel
{
    /// <summary>Kênh Zalo OA: webhook → hàng đợi → tác vụ nền; OTP; thông báo gom 1 tin/người; hội thoại menu số.</summary>
    public static IServiceCollection AddZaloChannel(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection("Zalo").Get<ZaloOptions>() ?? new ZaloOptions();
        // Link gửi qua Zalo dùng tên miền chính thức (Site:PublicUrl, VD https://tramhub.vn) trừ khi Zalo:PublicUrl đặt riêng.
        if (string.IsNullOrWhiteSpace(options.PublicUrl) && !string.IsNullOrWhiteSpace(configuration["Site:PublicUrl"]))
            options.PublicUrl = configuration["Site:PublicUrl"]!;
        services.AddSingleton(options);
        services.AddSingleton<ZaloSecretProtector>();
        services.AddSingleton<ZaloSignal>();
        services.AddHttpClient<IZaloApi, ZaloApiClient>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<ZaloTokenService>();
        services.AddScoped<ZaloOAuthService>();
        services.AddScoped<ZaloSender>();
        services.AddScoped<ZaloConversationService>();
        services.AddScoped<ZaloOutboxProcessor>();
        services.AddScoped<ZaloDailyJobs>();
        services.AddScoped<ZaloLinkService>();
        services.AddScoped<OtpService>();
        services.AddScoped<ZaloOtpDelivery>();
        services.AddHostedService<ZaloWorker>();
        return services;
    }
}
