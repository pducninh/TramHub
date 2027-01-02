using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Controllers;

/// <summary>SePay của từng người bán (chủ trạm: quán = 0, hoặc quán có tài khoản riêng) báo tiền bán hàng, khóa riêng trong header "Authorization: Apikey {khóa}".</summary>
[AllowAnonymous, IgnoreAntiforgeryToken, EnableRateLimiting(RateLimits.TienVe)]
public class TienBanHangWebhookController : Controller
{
    private readonly PosBankService _bank;
    private readonly ILogger<TienBanHangWebhookController> _log;

    public TienBanHangWebhookController(PosBankService bank, ILogger<TienBanHangWebhookController> log)
    {
        _bank = bank;
        _log = log;
    }

    public static string Path(int tenantId, int? shopId) => $"/webhook/ban-hang/{tenantId}/{shopId ?? 0}";

    [HttpPost("/webhook/ban-hang/{tenantId:int}/{quan:int}"), RequestSizeLimit(64 * 1024)]
    public async Task<IActionResult> Nhan(int tenantId, int quan, CancellationToken ct)
    {
        const string prefix = "Apikey ";
        int? shopId = quan == 0 ? null : quan;
        var header = Request.Headers.Authorization.ToString();
        var key = header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? header[prefix.Length..].Trim() : null;
        if (!await _bank.AuthenticateAsync(tenantId, shopId, key, ct))
        {
            _log.LogWarning("Webhook tiền bán hàng: sai khóa cho chủ đầu tư {TenantId}, quán {Quan} từ {Ip}", tenantId, quan, HttpContext.Connection.RemoteIpAddress);
            return Unauthorized(new { success = false });
        }

        BankTxInput? input;
        try
        {
            using var doc = await JsonDocument.ParseAsync(Request.Body, cancellationToken: ct);
            input = BankReconciler.ParseSePay(doc.RootElement, "SePay");
        }
        catch (JsonException)
        {
            return BadRequest(new { success = false, message = "JSON không hợp lệ" });
        }
        if (input == null) return BadRequest(new { success = false, message = "Thiếu mã giao dịch" });

        // SePay ngắt kết nối giữa chừng vẫn xử lý cho xong (tiền đã về thật).
        await _bank.ProcessAsync(tenantId, shopId, input, CancellationToken.None);
        return Ok(new { success = true });
    }
}
