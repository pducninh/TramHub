using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TramHub.Core.CarWash;
using TramHub.Core.Shared.Iot;
using TramHub.Infrastructure.CarWash;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Controllers;

/// <summary>
/// API cho bộ điều khiển rửa xe tự động ESP32 (HTTP Polling giai đoạn đầu).
/// Xác thực độc lập bằng cặp header <c>X-Device-Id</c> và <c>X-Device-Key</c>.
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/v1/iot")]
[EnableRateLimiting(RateLimits.Iot)]
public class IotCarWashController : ControllerBase
{
    private readonly CarWashService _service;
    private readonly CarWashFirmwareService _firmware;

    public IotCarWashController(CarWashService service, CarWashFirmwareService firmware)
    {
        _service = service;
        _firmware = firmware;
    }

    /// <summary>ESP32 gọi định kỳ 2–3 giây/lần để gửi nhịp sống (heartbeat) và nhận lệnh START/STOP/IDLE.</summary>
    [HttpGet("poll")]
    public async Task<IActionResult> Poll(CancellationToken ct)
    {
        var bay = await AuthenticateAsync(ct);
        if (bay == null) return UnauthorizedDevice();

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var fw = Request.Headers["X-Firmware-Version"].FirstOrDefault();
        var res = await _service.HandlePollAsync(bay.Id, bay.MaThietBi, ip, fw, ct,
            Request.Headers["X-Wash-Session"].FirstOrDefault(),
            int.TryParse(Request.Headers["X-Wash-Machine"].FirstOrDefault(), out var may) ? may : 0,
            Request.Headers["X-Wash-Used"].FirstOrDefault(),
            Request.Headers["X-Ota-Error"].FirstOrDefault());

        return res.Kind switch
        {
            IotPollCommandKind.Start => Ok(new
            {
                cmd = "START",
                session_code = res.SessionCode,
                duration_sec = res.DurationSec,
                expires_in_sec = res.ExpiresInSec,
                outputs = res.Outputs,
                choose = res.ChonBangNut,
                limits = res.Limits?.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
                poll_ms = res.PollMs,
            }),
            IotPollCommandKind.Stop => Ok(new
            {
                cmd = "STOP",
                session_code = res.SessionCode,
                poll_ms = res.PollMs,
            }),
            _ when res.SelectOutput is int chon => Ok(new
            {
                cmd = "IDLE",
                session_code = res.SessionCode,
                select = chon,
                select_seq = res.SelectSeq,
                poll_ms = res.PollMs,
            }),
            _ => await IdleAsync(bay.MaThietBi, fw, res.PollMs, ct),
        };
    }

    /// <summary>
    /// Không có lệnh: tủ đang nghỉ (không báo X-Wash-Session) thì mời cập nhật chương trình nếu có bản mới hơn.
    /// Tủ tự quyết lúc nào tải (chỉ khi nghỉ đủ lâu) và tự kiểm SHA-256 + chữ ký trước khi ghi.
    /// </summary>
    private async Task<IActionResult> IdleAsync(string maThietBi, string? fw, int pollMs, CancellationToken ct)
    {
        var offer = string.IsNullOrEmpty(Request.Headers["X-Wash-Session"].FirstOrDefault())
            ? await _firmware.OfferAsync(maThietBi, fw, ct)
            : null;
        if (offer == null) return Ok(new { cmd = "IDLE", poll_ms = pollMs });
        return Ok(new
        {
            cmd = "IDLE",
            poll_ms = pollMs,
            ota = new
            {
                version = offer.PhienBan,
                url = $"/api/v1/iot/firmware/{offer.Id}",
                size = offer.KichThuoc,
                sha256 = offer.Sha256,
                sig = offer.ChuKy,
            },
        });
    }

    /// <summary>Tủ tải tệp chương trình được mời (chỉ bản tủ này được nhận). Tủ kiểm chữ ký nên lộ tệp cũng không sao.</summary>
    [HttpGet("firmware/{id:int}")]
    public async Task<IActionResult> Firmware(int id, CancellationToken ct)
    {
        var bay = await AuthenticateAsync(ct);
        if (bay == null) return UnauthorizedDevice();
        var file = await _firmware.OpenForDeviceAsync(id, bay.MaThietBi, ct);
        if (file == null) return NotFound(new { ok = false, error = "Không có bản chương trình này cho thiết bị." });
        return PhysicalFile(file.Value.Path, "application/octet-stream");
    }

    /// <summary>ESP32 xác nhận đã đóng điện (hoặc báo lỗi) ngay sau khi thực thi lệnh START.</summary>
    [HttpPost("ack")]
    public async Task<IActionResult> Ack([FromBody] IotAckRequest? req, CancellationToken ct)
    {
        var bay = await AuthenticateAsync(ct);
        if (bay == null) return UnauthorizedDevice();
        if (req == null || string.IsNullOrWhiteSpace(req.SessionCode))
            return BadRequest(new { allow = false, cmd = "STOP", reason = "Thiếu mã lượt rửa (session_code)." });

        var res = await _service.HandleAckAsync(bay.Id, req.SessionCode, req.Ok, req.Reason, ct);
        return Ok(new
        {
            allow = res.Allow,
            cmd = res.Cmd,
            reason = res.Reason,
        });
    }

    /// <summary>ESP32 báo kết thúc chu trình rửa hoặc đã ngắt máy sau lệnh dừng khẩn cấp.</summary>
    [HttpPost("done")]
    public async Task<IActionResult> Done([FromBody] IotDoneRequest? req, CancellationToken ct)
    {
        var bay = await AuthenticateAsync(ct);
        if (bay == null) return UnauthorizedDevice();
        if (req == null || string.IsNullOrWhiteSpace(req.SessionCode))
            return BadRequest(new { ok = false, reason = "Thiếu mã lượt rửa (session_code)." });

        var ok = await _service.HandleDoneAsync(bay.Id, req.SessionCode, req.Ok, req.Reason, ct);
        return Ok(new { ok });
    }

    private Task<CarWashBay?> AuthenticateAsync(CancellationToken ct)
    {
        var deviceId = Request.Headers["X-Device-Id"].FirstOrDefault();
        var deviceKey = Request.Headers["X-Device-Key"].FirstOrDefault();
        return _service.AuthenticateDeviceAsync(deviceId, deviceKey, ct);
    }

    private IActionResult UnauthorizedDevice() =>
        Unauthorized(new { ok = false, error = "Thiết bị chưa được xác thực hoặc đang tạm ngưng." });
}

public sealed class IotAckRequest
{
    [JsonPropertyName("session_code")]
    public string? SessionCode { get; set; }

    [JsonPropertyName("ok")]
    public bool Ok { get; set; }

    [JsonPropertyName("reason")]
    public string? Reason { get; set; }
}

public sealed class IotDoneRequest
{
    [JsonPropertyName("session_code")]
    public string? SessionCode { get; set; }

    [JsonPropertyName("ok")]
    public bool Ok { get; set; } = true;

    [JsonPropertyName("actual_sec")]
    public int? ActualSec { get; set; }

    [JsonPropertyName("reason")]
    public string? Reason { get; set; }
}
