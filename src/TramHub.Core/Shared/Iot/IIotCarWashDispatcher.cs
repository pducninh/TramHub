namespace TramHub.Core.Shared.Iot;

/// <summary>Lệnh kích hoạt máy rửa xe gửi tới thiết bị ESP32.</summary>
public sealed record IotWashStartCommand(
    string MaThietBi,
    string MaLuot,
    int ThoiLuongGiay,
    DateTime HetHanLenhLuc);

/// <summary>Lệnh dừng khẩn cấp máy rửa xe gửi tới thiết bị ESP32.</summary>
public sealed record IotWashStopCommand(
    string MaThietBi,
    string MaLuot);

/// <summary>Kết quả đẩy lệnh qua kênh giao tiếp IoT.</summary>
public sealed record IotDispatchResult(bool Ok, string? Error = null)
{
    public static IotDispatchResult Success() => new(true);
    public static IotDispatchResult Fail(string error) => new(false, error);
}

public enum IotPollCommandKind
{
    Idle = 0,
    Start = 1,
    Stop = 2,
}

/// <summary>
/// Phản hồi khi ESP32 hỏi lệnh định kỳ (HTTP Polling). <c>Outputs</c>: các máy được phép chạy (mỗi bit một máy);
/// <c>ChonBangNut</c>: khách bấm nút tại khoang để chọn máy, false = chạy ngay.
/// <c>Limits</c>: thời gian tối đa (giây) của từng máy theo bit máy; null = chỉ tính tổng thời gian.
/// </summary>
public sealed record IotPollResponse(
    IotPollCommandKind Kind,
    string? SessionCode = null,
    int? DurationSec = null,
    int? ExpiresInSec = null,
    int PollMs = 2000,
    int Outputs = 1,
    bool ChonBangNut = false,
    int? SelectOutput = null,
    int SelectSeq = 0,
    IReadOnlyDictionary<int, int>? Limits = null)
{
    public static IotPollResponse Idle(int pollMs = 2000) =>
        new(IotPollCommandKind.Idle, PollMs: pollMs);

    /// <summary>Đang rửa và khách vừa chọn máy trên điện thoại (0 = tạm dừng).</summary>
    public static IotPollResponse Select(string sessionCode, int output, int seq, int pollMs) =>
        new(IotPollCommandKind.Idle, sessionCode, PollMs: pollMs, SelectOutput: output, SelectSeq: seq);

    public static IotPollResponse Start(string sessionCode, int durationSec, int expiresInSec, int pollMs = 2000,
        int outputs = 1, bool chonBangNut = false, IReadOnlyDictionary<int, int>? limits = null) =>
        new(IotPollCommandKind.Start, sessionCode, durationSec, expiresInSec, pollMs, outputs, chonBangNut, Limits: limits is { Count: > 0 } ? limits : null);

    public static IotPollResponse Stop(string sessionCode, int pollMs = 2000) =>
        new(IotPollCommandKind.Stop, sessionCode, PollMs: pollMs);
}

/// <summary>
/// Hợp đồng giao tiếp thiết bị rửa xe IoT (ESP32).
/// Giai đoạn đầu (shared hosting) dùng HTTP Polling; khi lên VPS chỉ thay bản cài đặt sang MQTT mà không sửa nghiệp vụ.
/// </summary>
public interface IIotCarWashDispatcher
{
    /// <summary>Đẩy lệnh bật máy tới thiết bị (lệnh mang hạn ngắn hơn hạn giữ điểm).</summary>
    Task<IotDispatchResult> DispatchStartAsync(IotWashStartCommand command, CancellationToken ct = default);

    /// <summary>Đẩy lệnh dừng khẩn cấp tới thiết bị đang chạy.</summary>
    Task<IotDispatchResult> DispatchStopAsync(IotWashStopCommand command, CancellationToken ct = default);

    /// <summary>Thiết bị hỏi lệnh kế tiếp (dùng cho chế độ HTTP Polling).</summary>
    Task<IotPollResponse> PollNextAsync(string maThietBi, CancellationToken ct = default);
}
