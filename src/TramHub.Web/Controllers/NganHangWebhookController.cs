using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TramHub.Core.Shared.Billing;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TramHub.Web.Controllers;

/// <summary>
/// Webhook dịch vụ đối soát ngân hàng (định dạng SePay): mỗi giao dịch tiền vào tài khoản nhận phí được báo về đây,
/// hệ thống tìm mã hóa đơn trong nội dung chuyển khoản và kích hoạt gói ngay. Xác thực bằng khóa API trong header
/// "Authorization: Apikey {khóa}" (cấu hình Billing:WebhookApiKey; trống = tắt).
/// </summary>
[AllowAnonymous, IgnoreAntiforgeryToken]
public class NganHangWebhookController : Controller
{
    private readonly BankWebhookOptions _o;
    private readonly SystemDbFactory _dbf;
    private readonly BankReconciler _reconciler;
    private readonly BillingNotifier _notify;
    private readonly ILogger<NganHangWebhookController> _log;

    public NganHangWebhookController(BankWebhookOptions o, SystemDbFactory dbf, BankReconciler reconciler, BillingNotifier notify,
        ILogger<NganHangWebhookController> log)
    {
        _o = o;
        _dbf = dbf;
        _reconciler = reconciler;
        _notify = notify;
        _log = log;
    }

    [HttpPost("/webhook/ngan-hang"), RequestSizeLimit(64 * 1024)]
    public async Task<IActionResult> Nhan(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_o.WebhookApiKey)) return NotFound();
        if (!Authorized(Request.Headers.Authorization.ToString()))
        {
            _log.LogWarning("Webhook ngân hàng: sai khóa API từ {Ip}", HttpContext.Connection.RemoteIpAddress);
            return Unauthorized(new { success = false });
        }

        BankTxInput? input;
        try
        {
            using var doc = await JsonDocument.ParseAsync(Request.Body, cancellationToken: ct);
            input = BankReconciler.ParseSePay(doc.RootElement, _o.WebhookNguon);
        }
        catch (JsonException)
        {
            return BadRequest(new { success = false, message = "JSON không hợp lệ" });
        }
        if (input == null) return BadRequest(new { success = false, message = "Thiếu mã giao dịch" });

        await using var db = _dbf.Create();
        var r = await _reconciler.ProcessAsync(db, input, ct);
        if (r.Payment != null)
        {
            await _notify.PaymentAsync(db, r.Payment, input.SoTien, ct);
            await db.SaveChangesAsync(ct);
        }
        _log.LogInformation("Webhook ngân hàng {Ma}: {SoTien} → {KetQua} {HoaDon}", r.Transaction.MaGiaoDich, input.SoTien,
            r.Transaction.KetQua, r.Transaction.MaHoaDon);
        // Trả 200 cho mọi giao dịch đã lưu (kể cả không khớp) để nguồn không gửi lại.
        return Ok(new { success = true });
    }

    private bool Authorized(string header)
    {
        const string prefix = "Apikey ";
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var got = Encoding.UTF8.GetBytes(header[prefix.Length..].Trim());
        var want = Encoding.UTF8.GetBytes(_o.WebhookApiKey.Trim());
        return CryptographicOperations.FixedTimeEquals(got, want);
    }

}
