using System.Collections.Concurrent;
using TramHub.Core.CarWash;

namespace TramHub.Infrastructure.CarWash;

/// <summary>
/// Dấu "dữ liệu khoang vừa đổi" để bộ nhớ đệm hỏi lệnh biết phải hỏi lại CSDL. <c>AppDbContext.SaveChanges</c> TỰ gọi
/// khi lượt rửa / khoang / chương trình ESP32 đổi (Bump) và khi trạm / chủ đầu tư đổi (BumpAll) — nên mọi đường ghi
/// qua EF đều làm mới, không phải nhớ gọi tay. Sửa bằng SQL tay thì bộ đệm tự hết hạn sau <see cref="CarWashOptions.IdleCache"/>.
/// Dùng chung toàn tiến trình (chạy MỘT máy chủ); chỉ tăng nên nhiều bộ đệm cùng đọc vẫn đúng.
/// </summary>
public static class CarWashPollSignal
{
    /// <summary>
    /// Ghi trong giao dịch (VD trừ điểm Serializable) báo đổi TRƯỚC khi giao dịch xác nhận; lượt hỏi chen giữa thấy
    /// phiên bản mới mà chưa thấy dữ liệu. Nên khoang vừa đổi trong khoảng này thì KHÔNG đánh dấu "không có lệnh".
    /// </summary>
    public static readonly TimeSpan QuietAfterChange = TimeSpan.FromSeconds(5);

    private static readonly ConcurrentDictionary<int, (long Ver, long Tick)> Bays = new();
    private static long _all;

    public static void Bump(int bayId)
    {
        var tick = Environment.TickCount64;
        Bays.AddOrUpdate(bayId, (1, tick), (_, v) => (v.Ver + 1, tick));
    }

    public static void BumpAll()
    {
        Interlocked.Increment(ref _all);
    }

    public static (long All, long Bay) Version(int bayId) =>
        (Interlocked.Read(ref _all), Bays.TryGetValue(bayId, out var v) ? v.Ver : 0);

    /// <summary>Khoang vừa đổi trong khoảng <paramref name="window"/> (trạm / chủ đầu tư đổi không sinh lệnh nên không tính).</summary>
    public static bool RecentlyChanged(int bayId, TimeSpan window)
    {
        var since = Environment.TickCount64 - (long)window.TotalMilliseconds;
        return Bays.TryGetValue(bayId, out var v) && v.Tick > since;
    }
}

/// <summary>
/// Bộ nhớ đệm cho lượt hỏi lệnh của tủ (singleton). Ba việc:
/// (1) xác thực thiết bị không hỏi CSDL mỗi lần; (2) khoang đã biết "không có lệnh" thì trả lời ngay;
/// (3) "trực tuyến" tức thời giữ trong bộ nhớ, CSDL chỉ ghi <c>LanCuoiOnline</c> mỗi <see cref="CarWashOptions.HeartbeatPersist"/>.
/// Mọi chỗ kiểm khoang trực tuyến PHẢI đọc qua <see cref="LastSeen"/> (lấy mốc mới hơn giữa bộ nhớ và CSDL).
/// </summary>
public sealed class CarWashPollCache
{
    private static readonly TimeSpan AuthTtl = TimeSpan.FromSeconds(60);
    private readonly TimeSpan _quietAfterChange;

    /// <param name="quietAfterChange">Mặc định <see cref="CarWashPollSignal.QuietAfterChange"/>; test truyền 0 (CSDL bộ nhớ không có giao dịch).</param>
    public CarWashPollCache(TimeSpan? quietAfterChange = null) =>
        _quietAfterChange = quietAfterChange ?? CarWashPollSignal.QuietAfterChange;

    private sealed record AuthEntry(CarWashBay Bay, (long, long) Ver, DateTime Until);
    private sealed record IdleEntry((long, long) Ver, DateTime Until, int PollMs);
    private sealed record Presence(DateTime LastSeen, DateTime Persisted, string? Ip, string? Firmware);

    private readonly ConcurrentDictionary<string, AuthEntry> _auth = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<int, IdleEntry> _idle = new();
    private readonly ConcurrentDictionary<int, Presence> _seen = new();

    // ---- (1) Xác thực ----
    /// <summary>Khoang đã xác thực gần đây (còn hạn, chưa đổi). Khóa thiết bị vẫn phải kiểm lại mỗi lần.</summary>
    public CarWashBay? CachedBay(string code, DateTime now) =>
        _auth.TryGetValue(code, out var e) && e.Until > now && e.Ver == CarWashPollSignal.Version(e.Bay.Id) ? e.Bay : null;

    /// <summary>Gọi với phiên bản đọc TRƯỚC khi truy vấn CSDL, để thay đổi xảy ra giữa chừng làm bản lưu hết hiệu lực.</summary>
    public void RememberBay(string code, CarWashBay bay, (long, long) versionBeforeQuery, DateTime now) =>
        _auth[code] = new AuthEntry(bay, versionBeforeQuery, now + AuthTtl);

    // ---- (2) Khoang không có lệnh ----
    public int? IdlePollMs(int bayId, DateTime now) =>
        _idle.TryGetValue(bayId, out var e) && e.Until > now && e.Ver.Item2 == CarWashPollSignal.Version(bayId).Bay ? e.PollMs : null;

    public void MarkIdle(int bayId, (long, long) versionBeforeQuery, DateTime until, int pollMs)
    {
        if (CarWashPollSignal.RecentlyChanged(bayId, _quietAfterChange)) { ForgetIdle(bayId); return; }
        _idle[bayId] = new IdleEntry(versionBeforeQuery, until, pollMs);
    }

    public void ForgetIdle(int bayId) => _idle.TryRemove(bayId, out _);

    // ---- (3) Trực tuyến ----
    /// <summary>
    /// Ghi nhận tủ vừa hỏi. Trả true khi cần ghi xuống CSDL: lần đầu từ khi khởi động, đã quá
    /// <paramref name="persistEvery"/>, hoặc IP / phiên bản chương trình đổi.
    /// </summary>
    public bool Seen(int bayId, DateTime now, string? ip, string? firmware, TimeSpan persistEvery)
    {
        var need = false;
        _seen.AddOrUpdate(bayId,
            _ => { need = true; return new Presence(now, now, ip, firmware); },
            (_, p) =>
            {
                need = now - p.Persisted >= persistEvery || (ip != null && ip != p.Ip) || (firmware != null && firmware != p.Firmware);
                return need ? new Presence(now, now, ip ?? p.Ip, firmware ?? p.Firmware) : p with { LastSeen = now };
            });
        return need;
    }

    /// <summary>Lần cuối tủ hỏi: mốc mới hơn giữa bộ nhớ và CSDL (CSDL có thể chậm tới vài chục giây).</summary>
    public DateTime? LastSeen(int bayId, DateTime? dbValue) =>
        _seen.TryGetValue(bayId, out var p) && (dbValue == null || p.LastSeen > dbValue) ? p.LastSeen : dbValue;

    public bool IsOnline(CarWashBay bay, DateTime now, TimeSpan threshold) =>
        CarWashRules.IsOnline(LastSeen(bay.Id, bay.LanCuoiOnline), now, threshold);

    // ---- (4) Chương trình ESP32 đang mời cập nhật (bảng rất nhỏ, đổi thì BumpAll) ----
    private sealed record FirmwareEntry(long Ver, DateTime Until, IReadOnlyList<CarWashFirmware> Items);
    private FirmwareEntry? _firmwares;

    public IReadOnlyList<CarWashFirmware>? CachedFirmwares(DateTime now) =>
        _firmwares is { } f && f.Until > now && f.Ver == CarWashPollSignal.Version(0).All ? f.Items : null;

    public void RememberFirmwares(IReadOnlyList<CarWashFirmware> items, long allVersionBeforeQuery, DateTime now) =>
        _firmwares = new FirmwareEntry(allVersionBeforeQuery, now + TimeSpan.FromMinutes(1), items);
}
