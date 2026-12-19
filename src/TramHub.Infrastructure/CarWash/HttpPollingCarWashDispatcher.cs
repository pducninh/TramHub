using Microsoft.EntityFrameworkCore;
using TramHub.Core.CarWash;
using TramHub.Core.Shared.Iot;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.CarWash;

/// <summary>
/// Cài đặt <see cref="IIotCarWashDispatcher"/> bằng HTTP Polling (phù hợp shared hosting, không cần broker MQTT).
/// Lệnh được lưu bền vững trong bảng <c>CarWashSessions</c>; ESP32 gọi định kỳ 2–3 giây/lần để nhận lệnh.
/// Khi chuyển lên VPS chỉ cần thay lớp này bằng bản cài đặt MQTT.
/// </summary>
public sealed class HttpPollingCarWashDispatcher : IIotCarWashDispatcher
{
    private readonly SystemDbFactory _dbf;
    private readonly TimeProvider _clock;
    private readonly CarWashOptions _options;

    public HttpPollingCarWashDispatcher(SystemDbFactory dbf, TimeProvider clock, CarWashOptions options)
    {
        _dbf = dbf;
        _clock = clock;
        _options = options;
    }

    private DateTime Now => _clock.GetLocalNow().DateTime;

    public Task<IotDispatchResult> DispatchStartAsync(IotWashStartCommand command, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(command.MaThietBi) || string.IsNullOrWhiteSpace(command.MaLuot))
            return Task.FromResult(IotDispatchResult.Fail("Thiếu thông tin thiết bị hoặc mã lượt rửa."));
        if (command.ThoiLuongGiay <= 0)
            return Task.FromResult(IotDispatchResult.Fail("Thời lượng rửa không hợp lệ."));
        if (CarWashRules.RemainingCommandSeconds(command.HetHanLenhLuc, Now) <= 0)
            return Task.FromResult(IotDispatchResult.Fail("Lệnh kích hoạt đã quá hạn."));

        // Với HTTP Polling, lệnh đã nằm sẵn trong CSDL và sẽ được giao ngay lần poll kế tiếp của ESP32.
        return Task.FromResult(IotDispatchResult.Success());
    }

    public Task<IotDispatchResult> DispatchStopAsync(IotWashStopCommand command, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(command.MaThietBi) || string.IsNullOrWhiteSpace(command.MaLuot))
            return Task.FromResult(IotDispatchResult.Fail("Thiếu thông tin thiết bị hoặc mã lượt rửa."));

        // Cờ YeuCauDung đã lưu trong CSDL; lần poll kế tiếp ESP32 sẽ nhận lệnh STOP.
        return Task.FromResult(IotDispatchResult.Success());
    }

    public async Task<IotPollResponse> PollNextAsync(string maThietBi, CancellationToken ct = default)
    {
        var code = CarWashRules.NormalizeDeviceCode(maThietBi);
        if (code == null) return IotPollResponse.Idle(_options.EffectivePollIntervalMs);

        await using var db = _dbf.Create();
        var bay = await db.CarWashBays.AsNoTracking()
            .Where(b => b.MaThietBi == code && b.DangHoatDong)
            .Select(b => new { b.Id, b.ThietBi })
            .FirstOrDefaultAsync(ct);
        if (bay == null) return IotPollResponse.Idle(_options.EffectivePollIntervalMs);

        var now = Now;

        // Ưu tiên 1: Lệnh dừng khẩn cấp cho lượt đang chạy.
        var stopping = await db.CarWashSessions.AsNoTracking()
            .Where(s => s.BayId == bay.Id && s.TrangThai == CarWashSessionStatus.DangRua && s.YeuCauDung)
            .OrderByDescending(s => s.Id)
            .Select(s => s.MaLuot)
            .FirstOrDefaultAsync(ct);
        if (stopping != null)
            return IotPollResponse.Stop(stopping, _options.EffectivePollIntervalMs);

        // Ưu tiên 2: Lệnh START đang chờ thiết bị và còn hạn.
        var pending = await db.CarWashSessions.AsNoTracking()
            .Where(s => s.BayId == bay.Id && s.TrangThai == CarWashSessionStatus.ChoThietBi && !s.YeuCauDung)
            .OrderByDescending(s => s.Id)
            .Select(s => new { s.MaLuot, s.ThoiLuongGiay, s.HetHanLenhLuc, s.ThietBi, s.TheoTungMay, s.GiayXitNuoc, s.GiayBotTuyet, s.GiayHutBui })
            .FirstOrDefaultAsync(ct);
        if (pending != null)
        {
            var remaining = CarWashRules.RemainingCommandSeconds(pending.HetHanLenhLuc, now);
            if (remaining > 0)
                return IotPollResponse.Start(pending.MaLuot, pending.ThoiLuongGiay, remaining, _options.EffectivePollIntervalMs,
                    (int)pending.ThietBi, CarWashMachineRules.CanBamNut(bay.ThietBi),
                    CarWashTimeRules.Limits(new CarWashSession { TheoTungMay = pending.TheoTungMay, GiayXitNuoc = pending.GiayXitNuoc, GiayBotTuyet = pending.GiayBotTuyet, GiayHutBui = pending.GiayHutBui }, pending.ThietBi)
                        .ToDictionary(kv => (int)kv.Key, kv => kv.Value));
        }

        // Ưu tiên 3: khách chọn máy trên điện thoại trong lượt đang chạy (hỏi dày hơn để máy ăn lệnh nhanh).
        if (CarWashMachineRules.CanBamNut(bay.ThietBi))
        {
            var running = await db.CarWashSessions.AsNoTracking()
                .Where(s => s.BayId == bay.Id && s.TrangThai == CarWashSessionStatus.DangRua)
                .OrderByDescending(s => s.Id)
                .Select(s => new { s.MaLuot, s.MayYeuCau, s.LenhChonMay, s.ChonMayLuc })
                .FirstOrDefaultAsync(ct);
            if (running != null)
            {
                return running.LenhChonMay > 0 && running.ChonMayLuc > now - CarWashMachineRules.HanLenhChonMay
                    ? IotPollResponse.Select(running.MaLuot, (int)running.MayYeuCau, running.LenhChonMay, ActivePollMs)
                    : IotPollResponse.Idle(ActivePollMs);
            }
        }

        return IotPollResponse.Idle(_options.EffectivePollIntervalMs);
    }

    private const int ActivePollMs = 1000;
}
