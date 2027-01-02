using System.Globalization;
using System.Threading.RateLimiting;
using TramHub.Core.Shared;
using TramHub.Infrastructure.CarWash;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared;
using TramHub.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;

var storageRoot = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "App_Data"));
try
{
var builder = WebApplication.CreateBuilder(args);

// Thương hiệu & tên miền công khai (tramhub.vn) — mục "Site".
var site = builder.Configuration.GetSection("Site").Get<SiteOptions>() ?? new SiteOptions();
builder.Services.AddSingleton(site);

// Email (mục "Email": SMTP). Để trống Host → không gửi email nào.
var email = builder.Configuration.GetSection("Email").Get<TramHub.Infrastructure.Shared.Email.EmailOptions>() ?? new();
email.ThuongHieu = site.Ten;
email.PublicUrl = site.PublicUrl;
builder.Services.AddSingleton(email);

// Webhook ngân hàng (mục "Billing"): khóa API do dịch vụ đối soát (SePay…) gửi kèm. Để trống → tắt webhook.
builder.Services.AddSingleton(builder.Configuration.GetSection("Billing").Get<BankWebhookOptions>() ?? new BankWebhookOptions());

// Bảo mật (mục "BaoMat"): bắt buộc xác thực 2 lớp, proxy tin cậy.
builder.Services.AddSingleton(builder.Configuration.GetSection("Ai").Get<TramHub.Core.Shared.AiImageOptions>() ?? new());
var security = builder.Configuration.GetSection("BaoMat").Get<SecurityOptions>() ?? new SecurityOptions();
builder.Services.AddSingleton(security);
// Đứng sau Cloudflare / Nginx: chỉ tin X-Forwarded-For từ proxy đã khai, để giới hạn tần suất & nhật ký thấy IP thật của khách.
var trustedProxies = security.ProxyTinCay.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToList();
if (trustedProxies.Count > 0)
{
    builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
        o.KnownProxies.Clear();
        o.KnownIPNetworks.Clear();
        foreach (var p in trustedProxies)
        {
            if (System.Net.IPNetwork.TryParse(p, out var net)) o.KnownIPNetworks.Add(net);
            else if (System.Net.IPAddress.TryParse(p, out var ip)) o.KnownProxies.Add(ip);
            else throw new InvalidOperationException($"BaoMat:ProxyTinCay có giá trị không phải IP / dải IP: \"{p}\"");
        }
    });
}

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(o =>
    {
        o.Password.RequiredLength = 8;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireDigit = true;
        o.User.RequireUniqueEmail = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<VietnameseIdentityErrorDescriber>()
    .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>();

// Khóa tài khoản / chủ đầu tư có hiệu lực trong vòng 1 phút (đổi SecurityStamp).
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "TramHub_Admin";
    o.LoginPath = "/TaiKhoan/DangNhap";
    o.LogoutPath = "/TaiKhoan/DangXuat";
    o.AccessDeniedPath = "/TaiKhoan/TuChoi";
    o.ExpireTimeSpan = TimeSpan.FromDays(7);
    o.SlidingExpiration = true;
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
// Cookie chống giả mạo biểu mẫu: chỉ gửi qua HTTPS trên máy chủ thật.
builder.Services.AddAntiforgery(o =>
{
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
// Không tiết lộ máy chủ web (Kestrel) trong header phản hồi.
builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);

builder.Services.AddAuthorization(o =>
{
    o.AddPolicy(Policies.SuperAdmin, p => p.RequireRole(Roles.SuperAdmin));
    o.AddPolicy(Policies.ChuDauTu, p => p.RequireRole(Roles.ChuDauTu).RequireClaim(AppClaims.TenantId));
    o.AddPolicy(Policies.NhanVienTram, p => p.RequireRole(Roles.ChuDauTu, Roles.NhanVien).RequireClaim(AppClaims.TenantId));
    o.AddPolicy(Policies.BanHang, p => p.RequireRole(Roles.ChuDauTu, Roles.NhanVien, Roles.NhanVienQuan).RequireClaim(AppClaims.TenantId));
    o.AddPolicy(Policies.LapTuRuaXe, p => p.RequireAssertion(ctx => ctx.User.IsInRole(Roles.SuperAdmin)
        || ((ctx.User.IsInRole(Roles.ChuDauTu) || ctx.User.IsInRole(Roles.NhanVien)) && ctx.User.HasClaim(c => c.Type == AppClaims.TenantId))));
    // Trang nào không khai báo quyền thì mặc định phải đăng nhập.
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

builder.Services.AddScoped<StationScope>();
builder.Services.AddScoped<PosAccess>();
builder.Services.AddScoped<ModuleAccess>();
builder.Services.AddScoped<AuditWriter>();
builder.Services.AddScoped<BillingNotifier>();
builder.Services.AddScoped<TramHub.Infrastructure.Shared.Billing.IPaymentProofNotifier>(sp => sp.GetRequiredService<BillingNotifier>());
builder.Services.AddScoped<TenantProvisioner>();

// ---- Lưu trữ ngoài wwwroot & khóa mã hóa (khóa AI, mã nháp phiếu) ----
storageRoot = Path.GetFullPath(builder.Configuration["Storage:Root"] ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data"));
var storage = new StorageOptions { Root = storageRoot };
Directory.CreateDirectory(storage.TempDir);
Directory.CreateDirectory(Path.Combine(storage.Root, "logs"));
builder.Services.AddSingleton(storage);
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("TramHub")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(storage.Root, "dp-keys")));
// Có chứng chỉ → khóa MỚI được mã hóa khi ghi đĩa (khóa cũ dạng thường vẫn đọc được, hết hạn sau 90 ngày thì tự thay).
// Không dùng DPAPI của Windows: khóa gắn chặt một máy, khôi phục sao lưu sang máy khác sẽ mất khả năng giải mã.
if (!string.IsNullOrWhiteSpace(security.ChungChiKhoa))
{
    var certPath = Path.GetFullPath(security.ChungChiKhoa, builder.Environment.ContentRootPath);
    var cert = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12FromFile(certPath, security.MatKhauChungChi,
        System.Security.Cryptography.X509Certificates.X509KeyStorageFlags.MachineKeySet);
    dataProtection.ProtectKeysWithCertificate(cert);
}

// ---- Modular Monolith: nền tảng dùng chung + từng module ----
builder.Services.AddSharedPlatform();
builder.Services.AddLoyaltyModule();
builder.Services.AddCarWashModule(builder.Configuration);
builder.Services.AddPosModule();
builder.Services.AddZaloChannel(builder.Configuration);
builder.Services.AddSingleton<ClaimDraftProtector>();

// ---- Đăng nhập khách hàng (cookie riêng, tách tài khoản quản trị) ----
builder.Services.AddAuthentication().AddCookie(CustomerAuth.Scheme, o =>
{
    o.Cookie.Name = "TramHub_Khach";
    o.LoginPath = "/Khach/DangNhap";
    o.LogoutPath = "/Khach/DangXuat";
    o.AccessDeniedPath = "/Khach/DangNhap";
    o.ExpireTimeSpan = TimeSpan.FromDays(30);
    o.SlidingExpiration = true;
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.Events.OnValidatePrincipal = CustomerAuth.ValidateAsync;
});
builder.Services.AddAuthorization(o => o.AddPolicy(CustomerAuth.Policy, p => p
    .AddAuthenticationSchemes(CustomerAuth.Scheme)
    .RequireAuthenticatedUser()
    .RequireClaim(CustomerAuth.CustomerIdClaim)));

// ---- API mở cho chủ đầu tư (khóa API, gói có tính năng API) ----
builder.Services.AddAuthentication().AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, ApiKeyAuthHandler>(ApiKeyAuthHandler.Scheme, null);
builder.Services.AddAuthorization(o => o.AddPolicy(ApiKeyAuthHandler.Policy, p => p
    .AddAuthenticationSchemes(ApiKeyAuthHandler.Scheme)
    .RequireAuthenticatedUser()
    .RequireClaim(AppClaims.TenantId)));

// Chống lạm dụng trang công khai (mỗi ảnh tốn một lượt gọi AI).
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(RateLimits.Upload, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(10) }));
    o.AddPolicy(RateLimits.Login, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 15, Window = TimeSpan.FromMinutes(5) }));
    o.AddPolicy(RateLimits.Public, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
    // Gọi món tại xe: tách khỏi mức đăng nhập — khách 4G thường dùng chung IP (CGNAT), trạm đông không bị chặn nhầm.
    o.AddPolicy(RateLimits.GoiMon, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(5) }));
    o.AddPolicy(RateLimits.XemDon, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy(ApiKeyAuthHandler.RateLimit, ctx => RateLimitPartition.GetFixedWindowLimiter(
        TramHub.Core.Shared.Integrations.IntegrationRules.PrefixOf(ApiKeyAuthHandler.RawKey(ctx.Request)) ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
    // Theo IP (KHÔNG theo header X-Device-Id: kẻ xấu đổi header mỗi lần là vượt giới hạn). Nhiều khoang rửa
    // chung một mạng (một IP) — mỗi ESP32 ~30–40 lượt/phút → 600 đủ cho ~15 khoang/IP.
    // Chọn máy rửa xe trên điện thoại: khách đổi máy liên tục, nhiều khách chung IP 4G.
    o.AddPolicy(RateLimits.ChonMay, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy(RateLimits.TienVe, ctx => RateLimitPartition.GetFixedWindowLimiter(
        $"{ctx.Connection.RemoteIpAddress}|{ctx.Request.RouteValues["tenantId"]}",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy(RateLimits.Iot, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1) }));
    o.OnRejected = async (ctx, ct) =>
    {
        if (ctx.HttpContext.Request.Path.StartsWithSegments("/api"))
        {
            ctx.HttpContext.Response.ContentType = "application/json; charset=utf-8";
            await ctx.HttpContext.Response.WriteAsync("{\"ok\":false,\"error\":\"Quá giới hạn yêu cầu.\"}", ct);
            return;
        }
        ctx.HttpContext.Response.ContentType = "text/html; charset=utf-8";
        await ctx.HttpContext.Response.WriteAsync(
            "<!DOCTYPE html><meta charset=utf-8><meta name=viewport content='width=device-width'>" +
            "<div style='font-family:sans-serif;padding:2rem;text-align:center'>Bạn thao tác quá nhanh. Vui lòng thử lại sau ít phút.<br><a href='/'>Về trang chủ</a></div>", ct);
    };
});

builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add<TwoFactorGateFilter>();
    o.Filters.Add<SubscriptionGateFilter>();
});
// Xuất tiếng Việt nguyên dạng (mặc định Razor đổi thành &#x...; làm trang nặng gấp đôi).
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));

var app = builder.Build();

// Phải chạy đầu tiên: mọi middleware sau (giới hạn tần suất, chuyển HTTPS, nhật ký) thấy IP / giao thức thật.
if (trustedProxies.Count > 0) app.UseForwardedHeaders();

var vi = new CultureInfo("vi-VN");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(vi),
    SupportedCultures = new[] { vi },
    SupportedUICultures = new[] { vi },
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// www.tramhub.vn → tramhub.vn (301), giữ nguyên đường dẫn.
if (site.BoWww && site.Host.Length > 0)
{
    app.Use(async (ctx, next) =>
    {
        if (ctx.Request.Host.Host.Equals("www." + site.Host, StringComparison.OrdinalIgnoreCase))
        {
            ctx.Response.Redirect(site.Url(ctx.Request.Path + ctx.Request.QueryString), permanent: true);
            return;
        }
        await next();
    });
}

// Header bảo mật cho MỌI phản hồi (kể cả tệp tĩnh, ảnh, lỗi). CSP chỉ chặn những thứ chắc chắn không dùng
// (nhúng trang vào khung lạ, <base> giả, plugin) — chưa siết script vì trang còn script nội tuyến.
app.Use(async (ctx, next) =>
{
    ctx.Response.OnStarting(() =>
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "SAMEORIGIN";
        h["Referrer-Policy"] = "strict-origin-when-cross-origin";
        h["Permissions-Policy"] = "camera=(self), geolocation=(self), microphone=(), payment=(), usb=()";
        h["Content-Security-Policy"] = "base-uri 'self'; object-src 'none'; frame-ancestors 'self'";
        h["Cross-Origin-Opener-Policy"] = "same-origin-allow-popups";
        return Task.CompletedTask;
    });
    await next();
});

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets().AllowAnonymous();

// Kiểm tra sức khỏe cho dịch vụ giám sát (UptimeRobot…): gọi 5 phút/lần còn giữ ứng dụng IIS không ngủ,
// để các tác vụ nền (Zalo, gia hạn, rửa xe) chạy đúng giờ. Không trả chi tiết lỗi ra ngoài.
app.MapGet("/suc-khoe", async (TramHub.Infrastructure.Data.SystemDbFactory dbs, ILogger<Program> log, CancellationToken ct) =>
{
    var csdl = false;
    try
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        await using var db = dbs.Create();
        csdl = await db.Database.CanConnectAsync(cts.Token);
    }
    catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
    {
        log.LogWarning(ex, "Kiểm tra sức khỏe: không kết nối được CSDL");
    }
    return Results.Json(new { ok = csdl, csdl, luc = DateTimeOffset.Now },
        statusCode: csdl ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
}).AllowAnonymous().RequireRateLimiting(RateLimits.Public);

app.MapControllerRoute("areas", "{area:exists}/{controller=Home}/{action=Index}/{id?}").WithStaticAssets();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();

await DbInitializer.InitializeAsync(app.Services);

app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    FileErrorLog.Write(storageRoot, "startup-error.log", "Lỗi khởi động ứng dụng", ex);
    Console.Error.WriteLine(ex);
    throw;
}

public partial class Program;
