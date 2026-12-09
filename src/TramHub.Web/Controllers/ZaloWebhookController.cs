using System.Text;
using TramHub.Core.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Channels.Zalo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Controllers;

/// <summary>
/// Nhận sự kiện Zalo OA (một địa chỉ cho mọi OA — nhận OA theo app_id + OA ID). Chỉ kiểm chữ ký, lưu sự kiện
/// rồi trả 200 ngay; tác vụ nền <see cref="ZaloWorker"/> mới xử lý (AI đọc ảnh có thể mất vài chục giây).
/// </summary>
[AllowAnonymous, IgnoreAntiforgeryToken]
public class ZaloWebhookController : Controller
{
    private readonly SystemDbFactory _dbf;
    private readonly ZaloSecretProtector _secrets;
    private readonly ZaloSignal _signal;
    private readonly ILogger<ZaloWebhookController> _log;

    public ZaloWebhookController(SystemDbFactory dbf, ZaloSecretProtector secrets, ZaloSignal signal, ILogger<ZaloWebhookController> log)
    {
        _dbf = dbf;
        _secrets = secrets;
        _signal = signal;
        _log = log;
    }

    [HttpGet("/zalo/webhook"), HttpGet("/webhook/oa")]
    public IActionResult Ping() => Content("TramHub Zalo webhook");

    [HttpPost("/zalo/webhook"), HttpPost("/webhook/oa"), RequestSizeLimit(512 * 1024)]
    public async Task<IActionResult> Receive()
    {
        string body;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
            body = await reader.ReadToEndAsync();

        var ev = ZaloEvent.Parse(body);
        if (ev == null || string.IsNullOrEmpty(ev.EventName)) return Ok();

        await using var db = _dbf.Create();
        var oa = await FindOaAsync(db, ev);
        if (oa == null)
        {
            _log.LogWarning("Webhook Zalo không khớp OA nào (app_id {AppId}, oa {OaId}, sự kiện {Event})", ev.AppId, ev.OaId, ev.EventName);
            return Ok();
        }

        // Bắt buộc kiểm chữ ký: không có thì kẻ xấu giả được sự kiện "chia sẻ số điện thoại" để chiếm tài khoản khách.
        var oaSecret = _secrets.Unprotect(oa.OaSecretMaHoa);
        if (oaSecret == null)
        {
            await NoteAsync(db, oa, "Chưa khai báo OA Secret Key (mục Webhook) — hệ thống không nhận tin nhắn.");
            return Ok();
        }
        var header = Request.Headers["X-ZEvent-Signature"].ToString();
        if (!ZaloSignature.Verify(header, oa.AppId, body, ev.Timestamp ?? "", oaSecret))
        {
            _log.LogWarning("Sai chữ ký webhook Zalo cho OA #{Id} (sự kiện {Event})", oa.Id, ev.EventName);
            await NoteAsync(db, oa, "Tin nhận về sai chữ ký — kiểm tra lại OA Secret Key.");
            return Unauthorized();
        }

        oa.LanNhanCuoi = DateTime.Now;
        if (ev.FromOa)
        {
            await db.SaveChangesAsync();
            return Ok();
        }

        // follow/unfollow/chia sẻ thông tin không có msg_id → ghép khóa từ người dùng + thời điểm để chống trùng.
        var msgId = Cut(ev.MsgId ?? (ev.UserId != null && ev.Timestamp != null ? $"{ev.EventName}:{ev.UserId}:{ev.Timestamp}" : null), 100);
        if (msgId != null && await db.ZaloInbounds.AnyAsync(x => x.ZaloOaId == oa.Id && x.MsgId == msgId))
        {
            await db.SaveChangesAsync();
            return Ok(); // Zalo gửi lại sự kiện đã nhận
        }
        db.ZaloInbounds.Add(new ZaloInbound
        {
            ZaloOaId = oa.Id,
            SuKien = Cut(ev.EventName, 60)!,
            ZaloUserId = ev.UserId == null ? null : Cut(ev.UserId, 50),
            MsgId = msgId,
            NoiDungJson = body,
        });
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Ok(); // Zalo gửi lại sự kiện đã nhận
        }
        _signal.Notify();
        return Ok();
    }

    /// <summary>Ghi lỗi lên OA để trang quản trị hiện (tối đa 1 lần / 10 phút).</summary>
    private static async Task NoteAsync(AppDbContext db, ZaloOa oa, string error)
    {
        if (oa.LoiCuoi == error && oa.LanLoiCuoi > DateTime.Now.AddMinutes(-10)) return;
        oa.LoiCuoi = error;
        oa.LanLoiCuoi = DateTime.Now;
        await db.SaveChangesAsync();
    }

    private static async Task<ZaloOa?> FindOaAsync(AppDbContext db, ZaloEvent ev)
    {
        if (!string.IsNullOrEmpty(ev.OaId))
        {
            var byOa = await db.ZaloOas.FirstOrDefaultAsync(o => o.OaId == ev.OaId);
            if (byOa != null && (ev.AppId == null || byOa.AppId == ev.AppId)) return byOa;
        }
        if (string.IsNullOrEmpty(ev.AppId)) return null;
        var byApp = await db.ZaloOas.Where(o => o.AppId == ev.AppId).Take(2).ToListAsync();
        return byApp.Count == 1 ? byApp[0] : null;
    }

    private static string? Cut(string? s, int n) => s == null ? null : s.Length > n ? s[..n] : s;
}
