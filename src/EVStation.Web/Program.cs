using System.Globalization;
using System.Threading.RateLimiting;
using EVStation.Core.Tenancy;
using EVStation.Infrastructure.Ai;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Services;
using EVStation.Infrastructure.Wallet;
using EVStation.Core.Wallet;
using EVStation.Infrastructure.Zalo;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using EVStation.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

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
    o.Cookie.Name = "EVStation_Admin";
    o.LoginPath = "/TaiKhoan/DangNhap";
    o.LogoutPath = "/TaiKhoan/DangXuat";
    o.AccessDeniedPath = "/TaiKhoan/TuChoi";
    o.ExpireTimeSpan = TimeSpan.FromDays(7);
    o.SlidingExpiration = true;
});

builder.Services.AddAuthorization(o =>
{
    o.AddPolicy(Policies.SuperAdmin, p => p.RequireRole(Roles.SuperAdmin));
    o.AddPolicy(Policies.ChuDauTu, p => p.RequireRole(Roles.ChuDauTu).RequireClaim(AppClaims.TenantId));
    o.AddPolicy(Policies.NhanVienTram, p => p.RequireRole(Roles.ChuDauTu, Roles.NhanVien).RequireClaim(AppClaims.TenantId));
    // Trang nào không khai báo quyền thì mặc định phải đăng nhập.
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

builder.Services.AddScoped<SessionImportService>();
builder.Services.AddScoped<StationScope>();
builder.Services.AddScoped<AuditWriter>();

// ---- Lưu trữ ngoài wwwroot & khóa mã hóa (khóa AI, mã nháp phiếu) ----
var storage = new StorageOptions
{
    Root = Path.GetFullPath(builder.Configuration["Storage:Root"] ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data")),
};
Directory.CreateDirectory(storage.TempDir);
builder.Services.AddSingleton(storage);
builder.Services.AddDataProtection()
    .SetApplicationName("EVStation")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(storage.Root, "dp-keys")));

// ---- GĐ2: AI đọc ảnh, phiếu tích điểm ----
builder.Services.AddScoped<SystemDbFactory>();
builder.Services.AddSingleton<AiKeyProtector>();
builder.Services.AddHttpClient<GeminiVisionProvider>(c => c.Timeout = TimeSpan.FromSeconds(90));
builder.Services.AddHttpClient<OpenAiVisionProvider>(c => c.Timeout = TimeSpan.FromSeconds(90));
builder.Services.AddTransient<IAiVisionProvider>(sp => sp.GetRequiredService<GeminiVisionProvider>());
builder.Services.AddTransient<IAiVisionProvider>(sp => sp.GetRequiredService<OpenAiVisionProvider>());
builder.Services.AddSingleton<IAiVisionProvider, AnthropicVisionProvider>();
builder.Services.AddScoped<IReceiptReader, RotatingReceiptReader>();
builder.Services.AddScoped<ClaimService>();
builder.Services.AddSingleton<ClaimDraftProtector>();

// ---- GĐ3: tài khoản khách, đổi quà ----
builder.Services.AddScoped<CustomerAccountService>();
builder.Services.AddScoped<RedemptionService>();
// Ví điểm dùng chung cho mọi module (Loyalty, POS, rửa xe IoT)
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IWalletService, WalletService>();
builder.Services.AddAuthentication().AddCookie(CustomerAuth.Scheme, o =>
{
    o.Cookie.Name = "EVStation_Khach";
    o.LoginPath = "/Khach/DangNhap";
    o.LogoutPath = "/Khach/DangXuat";
    o.AccessDeniedPath = "/Khach/DangNhap";
    o.ExpireTimeSpan = TimeSpan.FromDays(30);
    o.SlidingExpiration = true;
    o.Events.OnValidatePrincipal = CustomerAuth.ValidateAsync;
});
builder.Services.AddAuthorization(o => o.AddPolicy(CustomerAuth.Policy, p => p
    .AddAuthenticationSchemes(CustomerAuth.Scheme)
    .RequireAuthenticatedUser()
    .RequireClaim(CustomerAuth.CustomerIdClaim)));

// ---- GĐ4: Zalo OA (webhook → hàng đợi → tác vụ nền; OTP; thông báo gom 1 tin/người) ----
var zalo = builder.Configuration.GetSection("Zalo").Get<ZaloOptions>() ?? new ZaloOptions();
builder.Services.AddSingleton(zalo);
builder.Services.AddSingleton<ZaloSecretProtector>();
builder.Services.AddSingleton<ZaloSignal>();
builder.Services.AddHttpClient<IZaloApi, ZaloApiClient>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddScoped<ZaloTokenService>();
builder.Services.AddScoped<ZaloSender>();
builder.Services.AddScoped<ZaloConversationService>();
builder.Services.AddScoped<ZaloOutboxProcessor>();
builder.Services.AddScoped<ZaloDailyJobs>();
builder.Services.AddScoped<ZaloLinkService>();
builder.Services.AddScoped<OtpService>();
builder.Services.AddScoped<ZaloOtpDelivery>();
builder.Services.AddHostedService<ZaloWorker>();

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
    o.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.Response.ContentType = "text/html; charset=utf-8";
        await ctx.HttpContext.Response.WriteAsync(
            "<!DOCTYPE html><meta charset=utf-8><meta name=viewport content='width=device-width'>" +
            "<div style='font-family:sans-serif;padding:2rem;text-align:center'>Bạn thao tác quá nhanh. Vui lòng thử lại sau ít phút.<br><a href='/'>Về trang chủ</a></div>", ct);
    };
});

builder.Services.AddControllersWithViews();
// Xuất tiếng Việt nguyên dạng (mặc định Razor đổi thành &#x...; làm trang nặng gấp đôi).
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));

var app = builder.Build();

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

app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets().AllowAnonymous();

app.MapControllerRoute("areas", "{area:exists}/{controller=Home}/{action=Index}/{id?}").WithStaticAssets();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();

await DbInitializer.InitializeAsync(app.Services);

app.Run();

public partial class Program;
