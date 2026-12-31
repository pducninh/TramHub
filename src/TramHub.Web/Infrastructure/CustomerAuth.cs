using System.Security.Claims;
using System.Text.Json;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Shared;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using QRCoder;

namespace TramHub.Web.Infrastructure;

/// <summary>Đăng nhập của khách hàng — cookie riêng, tách hẳn tài khoản quản trị.</summary>
public static class CustomerAuth
{
    public const string Scheme = "Khach";
    public const string Policy = "Khach";
    public const string CustomerIdClaim = "evs:customer";
    public const string StampClaim = "evs:stamp";

    public static ClaimsPrincipal Principal(Customer c) => new(new ClaimsIdentity(new[]
    {
        new Claim(CustomerIdClaim, c.Id.ToString()),
        new Claim(StampClaim, c.BaoMatStamp),
        new Claim(ClaimTypes.Name, c.SoDienThoai),
        new Claim(AppClaims.HoTen, c.HoTen ?? c.SoDienThoai),
    }, Scheme));

    public static int? CustomerId(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirst(CustomerIdClaim)?.Value, out var id) ? id : null;

    /// <summary>Khách bị khóa / đổi mật khẩu → phiên cũ hết hiệu lực.</summary>
    public static async Task ValidateAsync(CookieValidatePrincipalContext ctx)
    {
        var id = CustomerId(ctx.Principal!);
        var stamp = ctx.Principal!.FindFirst(StampClaim)?.Value;
        var svc = ctx.HttpContext.RequestServices.GetRequiredService<CustomerAccountService>();
        if (id == null || !await svc.StampValidAsync(id.Value, stamp))
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(Scheme);
        }
    }
}

public static class RateLimits
{
    public const string Upload = "upload";
    public const string Login = "login";
    /// <summary>Tra cứu công khai (tìm trạm) — chặn quét dữ liệu hàng loạt.</summary>
    public const string Public = "public";
    /// <summary>API thiết bị rửa xe IoT (ESP32 poll/ack/done).</summary>
    public const string Iot = "iot";
    public const string ChonMay = "chon-may-rua-xe";
    /// <summary>SePay báo tiền rửa xe (mọi chủ trạm chung vài IP của SePay → chia theo từng chủ trạm).</summary>
    public const string TienVe = "tien-ve";
    /// <summary>Khách đặt món tại xe (mức riêng, rộng hơn đăng nhập vì khách 4G hay chung IP).</summary>
    public const string GoiMon = "goi-mon";
    /// <summary>Mở thực đơn theo bàn / tự cập nhật trạng thái đơn — cả quán chung Wi-Fi là chung một IP nên mức rộng.</summary>
    public const string XemDon = "xem-don";
}

/// <summary>Bản nháp phiếu giữa bước "gửi ảnh" và bước "xác nhận" — mã hóa, hạn 30 phút, không lưu CSDL.</summary>
public sealed class ClaimDraft
{
    public string Phone { get; set; } = string.Empty;
    public string TempFile { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public int? StationId { get; set; }
    public string? TenantSlug { get; set; }
    public int? TenantScope { get; set; }
    public string? AiJson { get; set; }
    public string? AiProvider { get; set; }
    public string? AiModel { get; set; }
    public bool AiOk { get; set; }
    public ReceiptData Receipt { get; set; } = new();
}

public sealed class ClaimDraftProtector
{
    private readonly ITimeLimitedDataProtector _p;

    public ClaimDraftProtector(IDataProtectionProvider provider) =>
        _p = provider.CreateProtector("TramHub.ClaimDraft.v1").ToTimeLimitedDataProtector();

    public string Protect(ClaimDraft d) => _p.Protect(JsonSerializer.Serialize(d), TimeSpan.FromMinutes(30));

    public ClaimDraft? Unprotect(string? token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        try { return JsonSerializer.Deserialize<ClaimDraft>(_p.Unprotect(token)); }
        catch { return null; }
    }
}

public static class QrImage
{
    /// <summary>Ảnh QR dạng data URI (PNG) để nhúng thẳng vào trang.</summary>
    public static string DataUri(string text, int pixelsPerModule = 8)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(pixelsPerModule);
        return "data:image/png;base64," + Convert.ToBase64String(png);
    }

    /// <summary>Ảnh QR dạng PNG (trả thẳng cho thẻ img).</summary>
    public static byte[] Png(string text, int pixelsPerModule = 8)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(pixelsPerModule);
    }
}
