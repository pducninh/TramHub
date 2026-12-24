using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TramHub.Infrastructure.CarWash;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Controllers;

/// <summary>SePay của TỪNG chủ trạm báo tiền rửa xe về đây, khóa riêng trong header "Authorization: Apikey {khóa}".</summary>
[AllowAnonymous, IgnoreAntiforgeryToken, EnableRateLimiting(RateLimits.TienVe)]
public class TienRuaXeWebhookController : Controller
{
    private readonly CarWashPaymentService _payments;
    private readonly ILogger<TienRuaXeWebhookController> _log;

    public TienRuaXeWebhookController(CarWashPaymentService payments, ILogger<TienRuaXeWebhookController> log)
    {
        _payments = payments;
        _log = log;
    }

    [HttpPost("/webhook/rua-xe/{tenantId:int}"), RequestSizeLimit(64 * 1024)]
    public async Task<IActionResult> Nhan(int tenantId, CancellationToken ct)
    {
        const string prefix = "Apikey ";
        var header = Request.Headers.Authorization.ToString();
        var key = header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? header[prefix.Length..].Trim() : null;
        if (!await _payments.AuthenticateAsync(tenantId, key, ct))
        {
            _log.LogWarning("Webhook tiền rửa xe: sai khóa cho chủ đầu tư {TenantId} từ {Ip}", tenantId, HttpContext.Connection.RemoteIpAddress);
            return Unauthorized(new { success = false });
        }

        BankTxInput? input;
        try
        {
            using var doc = await JsonDocument.ParseAsync(Request.Body, cancellationToken: ct);
            input = CarWashPaymentService.Parse(doc.RootElement);
        }
        catch (JsonException)
        {
            return BadRequest(new { success = false, message = "JSON không hợp lệ" });
        }
        if (input == null) return BadRequest(new { success = false, message = "Thiếu mã giao dịch" });

        // SePay ngắt kết nối giữa chừng vẫn xử lý cho xong (tiền đã về thật).
        await _payments.ProcessAsync(tenantId, input, CancellationToken.None);
        return Ok(new { success = true });
    }
}
