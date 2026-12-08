using EVStation.Core.Entities;
using EVStation.Core.Wallet;

namespace EVStation.Core.Modules;

/// <summary>Bật/tắt module theo gói cước của chủ đầu tư (cờ trên <see cref="Tenant"/>). Kiểm quyền module CHỈ qua đây.</summary>
public static class TenantModules
{
    public static bool IsEnabled(Tenant t, SourceModule module) => module switch
    {
        SourceModule.Loyalty or SourceModule.PartnerRedeem => t.EnableLoyalty,
        SourceModule.Pos => t.EnablePos,
        SourceModule.CarWash => t.EnableCarWashIoT,
        _ => false,
    };

    public static string DisabledMessage(SourceModule module) =>
        $"Trạm chưa bật dịch vụ \"{SourceModules.Label(module)}\".";
}
