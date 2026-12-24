using TramHub.Infrastructure.Shared.Billing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TramHub.Core.CarWash;
using TramHub.Core.Shared.Iot;

namespace TramHub.Infrastructure.CarWash;

public static class CarWashModule
{
    /// <summary>Module Rửa xe tự động IoT (ESP32): quản lý khoang, gói rửa, luồng Hold → Poll → ACK → Commit/Release.</summary>
    public static IServiceCollection AddCarWashModule(this IServiceCollection services, IConfiguration? config = null)
    {
        var options = config?.GetSection(CarWashOptions.SectionName).Get<CarWashOptions>() ?? new CarWashOptions();
        services.AddSingleton(options);
        services.AddSingleton(_ => new CarWashPollCache());
        services.AddScoped<CarWashFirmwareService>();
        services.AddScoped<IIotCarWashDispatcher, HttpPollingCarWashDispatcher>();
        services.AddScoped<CarWashService>();
        services.AddScoped<CarWashPaymentService>();
        services.AddScoped<IBillableUnits, CarWashBillableUnits>();
        services.AddHostedService<CarWashCleanupWorker>();
        return services;
    }
}
