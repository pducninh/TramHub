namespace TramHub.Core.CarWash;

/// <summary>Cấu hình thời gian cho module Rửa xe IoT (mục "CarWash" trong appsettings.json).</summary>
public sealed class CarWashOptions
{
    public const string SectionName = "CarWash";

    /// <summary>Thời gian tạm giữ điểm (mặc định 8 giây).</summary>
    public int HoldTimeoutSeconds { get; set; } = 8;

    /// <summary>Thời hạn hiệu lực của lệnh START gửi xuống ESP32 (mặc định 6 giây, luôn ngắn hơn Hold).</summary>
    public int CommandTtlSeconds { get; set; } = 6;

    /// <summary>Ngưỡng coi thiết bị đang trực tuyến tính từ lần poll gần nhất (mặc định 15 giây).</summary>
    public int DeviceOnlineThresholdSeconds { get; set; } = 15;

    /// <summary>Thời gian cộng thêm sau khi hết thời lượng rửa để tự đóng phiên nếu ESP32 mất mạng không gửi done.</summary>
    public int StaleRunningGraceSeconds { get; set; } = 60;

    /// <summary>Chu kỳ gợi ý ESP32 gọi poll (mili giây, mặc định 2000 ms).</summary>
    public int PollIntervalMs { get; set; } = 2000;

    public TimeSpan HoldTimeout => TimeSpan.FromSeconds(Math.Clamp(HoldTimeoutSeconds, 3, 60));

    /// <summary>Hạn lệnh START luôn ngắn hơn hạn tạm giữ ít nhất 1 giây.</summary>
    public TimeSpan CommandTtl
    {
        get
        {
            var hold = Math.Clamp(HoldTimeoutSeconds, 3, 60);
            var ttl = Math.Clamp(CommandTtlSeconds, 2, hold - 1);
            return TimeSpan.FromSeconds(ttl);
        }
    }

    public TimeSpan DeviceOnlineThreshold => TimeSpan.FromSeconds(Math.Clamp(DeviceOnlineThresholdSeconds, 5, 120));
    public TimeSpan StaleRunningGrace => TimeSpan.FromSeconds(Math.Clamp(StaleRunningGraceSeconds, 15, 600));
    public int EffectivePollIntervalMs => Math.Clamp(PollIntervalMs, 1000, 10000);
}
