using TramHub.Core.Shared.Wallet;

namespace TramHub.Core.Shared;

/// <summary>Bật/tắt module theo gói cước của chủ đầu tư (cờ trên <see cref="Tenant"/>). Kiểm quyền module CHỈ qua đây.</summary>
public static class TenantModules
{
    /// <summary>Các module bán theo gói (đổi quà đi kèm tích điểm nên không bật riêng).</summary>
    public static readonly IReadOnlyList<SourceModule> Sellable = [SourceModule.Loyalty, SourceModule.Pos, SourceModule.CarWash];

    /// <summary>
    /// Module đã phát hành (có chức năng thật). Module bật trong gói nhưng chưa phát hành thì KHÔNG quảng cáo
    /// trên tramhub.vn. Làm xong POS / rửa xe thì thêm vào đây.
    /// </summary>
    public static readonly IReadOnlySet<SourceModule> Released = new HashSet<SourceModule>
    {
        SourceModule.Loyalty,
        SourceModule.CarWash,
        SourceModule.Pos,
    };

    public static bool IsEnabled(Tenant t, SourceModule module) => module switch
    {
        SourceModule.Loyalty or SourceModule.PartnerRedeem => t.EnableLoyalty,
        SourceModule.Pos => t.EnablePos,
        SourceModule.CarWash => t.EnableCarWashIoT,
        _ => false,
    };

    public static bool IsAvailable(Tenant t, SourceModule module) =>
        Released.Contains(module) && IsEnabled(t, module);

    public static string DisabledMessage(SourceModule module) =>
        $"Trạm chưa bật dịch vụ \"{SourceModules.Label(module)}\".";

    /// <summary>"Tích điểm sạc, Rửa xe" — ghi nhật ký khi đổi gói.</summary>
    public static string Describe(Tenant t)
    {
        var on = Sellable.Where(m => IsEnabled(t, m)).Select(SourceModules.Label).ToList();
        return on.Count == 0 ? "(không bật module nào)" : string.Join(", ", on);
    }
}
