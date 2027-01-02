using TramHub.Infrastructure.Shared.Billing;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Ai;
using TramHub.Infrastructure.Shared.Discovery;
using TramHub.Infrastructure.Shared.Media;
using TramHub.Infrastructure.Shared.Wallet;
using Microsoft.Extensions.DependencyInjection;

namespace TramHub.Infrastructure.Shared;

public static class SharedPlatform
{
    /// <summary>Dịch vụ nền tảng dùng chung cho mọi module: CSDL hệ thống, ví điểm, bộ gọi AI, tài khoản khách.</summary>
    public static IServiceCollection AddSharedPlatform(this IServiceCollection services)
    {
        services.AddScoped<SystemDbFactory>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IWalletService, WalletService>();
        services.AddScoped<MoneyWallet>();
        services.AddScoped<CustomerAccountService>();
        services.AddSingleton<StationDirectoryCache>();
        services.AddScoped<IStationDirectory, StationDirectory>();
        services.AddScoped<StationPhotoService>();
        services.AddScoped<BillingService>();
        services.AddScoped<BankReconciler>();
        services.AddScoped<PaymentProofService>();
        services.AddHostedService<BillingWorker>();
        services.AddScoped<Email.EmailQueue>();
        services.AddHostedService<Email.EmailWorker>();
        services.AddSingleton<Integrations.WebhookSecretProtector>();
        services.AddScoped<Integrations.WebhookSender>();
        services.AddHttpClient(Integrations.WebhookSender.ClientName, c => c.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(Integrations.WebhookSender.CreateHandler);
        services.AddHostedService<Integrations.WebhookWorker>();

        services.AddSingleton<AiKeyProtector>();
        services.AddHttpClient<GeminiVisionProvider>(c => c.Timeout = TimeSpan.FromSeconds(90));
        services.AddHttpClient<OpenAiVisionProvider>(c => c.Timeout = TimeSpan.FromSeconds(90));
        services.AddTransient<IAiVisionProvider>(sp => sp.GetRequiredService<GeminiVisionProvider>());
        services.AddTransient<IAiVisionProvider>(sp => sp.GetRequiredService<OpenAiVisionProvider>());
        services.AddSingleton<IAiVisionProvider, AnthropicVisionProvider>();
        services.AddScoped<IAiVisionGateway, RotatingAiVisionGateway>();
        services.AddHttpClient<AiImageClient>(c => c.Timeout = TimeSpan.FromSeconds(120));
        services.AddScoped<IAiImageGateway, RotatingAiImageGateway>();
        return services;
    }
}
