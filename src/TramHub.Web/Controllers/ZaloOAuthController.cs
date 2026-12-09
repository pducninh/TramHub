using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Channels.Zalo;

namespace TramHub.Web.Controllers;

/// <summary>Callback OAuth v4 (PKCE) sau khi chủ trạm / Super Admin bấm "Đồng ý" trên trang cấp quyền Zalo.</summary>
[Authorize(Roles = Roles.SuperAdmin + "," + Roles.ChuDauTu)]
public class ZaloOAuthController : Controller
{
    private readonly ZaloOAuthService _oauth;
    private readonly ITenantContext _tenant;

    public ZaloOAuthController(ZaloOAuthService oauth, ITenantContext tenant)
    {
        _oauth = oauth;
        _tenant = tenant;
    }

    [HttpGet("/zalo/oauth/callback"), HttpGet("/oa/callback")]
    public async Task<IActionResult> Callback(string? code, string? state, string? oa_id, CancellationToken ct)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var res = await _oauth.CompleteAsync(code, state, oa_id, userId, _tenant.TenantId, _tenant.IsSuperAdmin, ct);
        TempData[res.Ok ? "Success" : "Error"] = res.Message;
        var target = Url.IsLocalUrl(res.ReturnUrl) ? res.ReturnUrl : "/Manage/ZaloOa";
        return LocalRedirect(target);
    }
}
