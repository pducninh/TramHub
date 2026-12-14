using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Integrations;
using TramHub.Infrastructure.Data;

namespace TramHub.Web.Infrastructure;

/// <summary>
/// Xác thực API mở bằng khóa của chủ đầu tư: header <c>Authorization: Bearer thk_…</c> hoặc <c>X-Api-Key</c>.
/// Thành công → principal có claim chủ đầu tư, nên <see cref="AppDbContext"/> tự lọc dữ liệu theo chủ đầu tư như trang quản trị.
/// Điều kiện: khóa còn hiệu lực, chủ đầu tư hoạt động, gói có tính năng API, chưa tạm ngưng.
/// </summary>
public sealed class ApiKeyAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string Scheme = "ApiKey";
    public const string Policy = "Api";
    public const string RateLimit = "api";

    private readonly SystemDbFactory _dbf;

    public ApiKeyAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, SystemDbFactory dbf)
        : base(options, logger, encoder) => _dbf = dbf;

    public static string? RawKey(HttpRequest r)
    {
        var auth = r.Headers.Authorization.ToString();
        if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return auth[7..].Trim();
        var k = r.Headers["X-Api-Key"].ToString();
        return string.IsNullOrWhiteSpace(k) ? null : k.Trim();
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var raw = RawKey(Request);
        if (raw == null) return AuthenticateResult.NoResult();
        var prefix = IntegrationRules.PrefixOf(raw);
        if (prefix == null) return AuthenticateResult.Fail("Khóa API sai định dạng.");

        await using var db = _dbf.Create();
        var key = await db.ApiKeys.FirstOrDefaultAsync(k => k.Prefix == prefix);
        if (key == null || !key.ConHieuLuc || !IntegrationRules.HashEquals(key.KeyHash, IntegrationRules.Hash(raw)))
            return AuthenticateResult.Fail("Khóa API không hợp lệ hoặc đã thu hồi.");

        var t = await db.Tenants.AsNoTracking().Include(x => x.Plan).FirstOrDefaultAsync(x => x.Id == key.TenantId);
        var now = DateTime.Now;
        if (t == null || !t.DangHoatDong) return AuthenticateResult.Fail("Chủ đầu tư đã ngưng hoạt động.");
        if (!PlanFeatures.Has(t.Plan, PlanFeature.Api)) return AuthenticateResult.Fail("Gói dịch vụ hiện tại không có API.");
        if (SubscriptionRules.Evaluate(t, now).TrangThai == TenantLifecycle.TamNgung) return AuthenticateResult.Fail("Gói dịch vụ đã tạm ngưng.");

        if (key.LanDungCuoi == null || now - key.LanDungCuoi > TimeSpan.FromMinutes(5))
        {
            key.LanDungCuoi = now;
            await db.SaveChangesAsync();
        }

        var id = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, "api-key:" + key.Id),
            new Claim(ClaimTypes.Name, "API " + key.Ten),
            new Claim(AppClaims.HoTen, "API " + key.Ten),
            new Claim(AppClaims.TenantId, key.TenantId.ToString()),
        ], Scheme);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(id), Scheme));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var fail = (await HandleAuthenticateOnceSafeAsync()).Failure?.Message ?? "Thiếu khóa API (header Authorization: Bearer …).";
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.ContentType = "application/json; charset=utf-8";
        await Response.WriteAsJsonAsync(new { ok = false, error = fail });
    }
}
