using System.Security.Claims;
using EVStation.Core.Tenancy;
using EVStation.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace EVStation.Web.Infrastructure;

public static class AppClaims
{
    public const string TenantId = "evs:tenant";
    public const string HoTen = "evs:hoten";
}

public static class Policies
{
    public const string SuperAdmin = "SuperAdmin";
    public const string ChuDauTu = "ChuDauTu";
    public const string NhanVienTram = "NhanVienTram";
}

/// <summary>Chủ đầu tư lấy từ claim của người đăng nhập.</summary>
public sealed class HttpTenantContext : ITenantContext
{
    private readonly IHttpContextAccessor _http;

    public HttpTenantContext(IHttpContextAccessor http) => _http = http;

    private ClaimsPrincipal? User => _http.HttpContext?.User;

    public int? TenantId =>
        int.TryParse(User?.FindFirstValue(AppClaims.TenantId), out var id) ? id : null;

    public bool IsSuperAdmin => User?.IsInRole(Roles.SuperAdmin) == true;

    public string? UserId => User?.FindFirstValue(ClaimTypes.NameIdentifier);

    public string? UserName => User?.FindFirstValue(AppClaims.HoTen) ?? User?.Identity?.Name;
}

public sealed class AppClaimsPrincipalFactory : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>
{
    public AppClaimsPrincipalFactory(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager,
        IOptions<IdentityOptions> options) : base(userManager, roleManager, options) { }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var id = await base.GenerateClaimsAsync(user);
        id.AddClaim(new Claim(AppClaims.HoTen, user.HoTen));
        if (user.TenantId is int t) id.AddClaim(new Claim(AppClaims.TenantId, t.ToString()));
        return id;
    }
}
