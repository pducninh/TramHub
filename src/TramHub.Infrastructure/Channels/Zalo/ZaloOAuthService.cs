using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Channels.Zalo;

public sealed record ZaloOAuthCompleteResult(bool Ok, string ReturnUrl, string? Message, ZaloOa? Oa = null);

/// <summary>
/// Luồng kết nối Zalo OA tự động 1 chạm bằng OAuth v4 (PKCE):
/// 1 ứng dụng Zalo nền tảng dùng chung cho mọi chủ đầu tư; mỗi chủ đầu tư bấm cấp quyền cho OA riêng của mình.
/// </summary>
public sealed class ZaloOAuthService
{
    private const string PermissionEndpoint = "https://oauth.zaloapp.com/v4/oa/permission";
    private readonly ITimeLimitedDataProtector _stateProtector;
    private readonly ZaloOptions _options;
    private readonly ZaloSecretProtector _secrets;
    private readonly IZaloApi _api;
    private readonly SystemDbFactory _dbf;

    public ZaloOAuthService(IDataProtectionProvider provider, ZaloOptions options, ZaloSecretProtector secrets,
        IZaloApi api, SystemDbFactory dbf)
    {
        _stateProtector = provider.CreateProtector("TramHub.ZaloOAuthState.v1").ToTimeLimitedDataProtector();
        _options = options;
        _secrets = secrets;
        _api = api;
        _dbf = dbf;
    }

    public sealed record OAuthStatePayload(int? TenantId, string UserId, string CodeVerifier, string ReturnUrl);

    /// <summary>Tạo URL cấp quyền OAuth v4 (PKCE) của Zalo; state mã hóa có hạn 10 phút.</summary>
    public string BuildAuthorizeUrl(int? tenantId, string userId, string returnUrl)
    {
        if (!_options.HasPlatformApp)
            throw new InvalidOperationException("Chưa cấu hình Zalo:AppId và Zalo:AppSecret cho ứng dụng nền tảng.");

        var verifier = NewCodeVerifier();
        var challenge = ComputeCodeChallenge(verifier);
        var state = _stateProtector.Protect(
            JsonSerializer.Serialize(new OAuthStatePayload(tenantId, userId, verifier, returnUrl)),
            TimeSpan.FromMinutes(10));

        return $"{PermissionEndpoint}" +
               $"?app_id={Uri.EscapeDataString(_options.AppId!.Trim())}" +
               $"&redirect_uri={Uri.EscapeDataString(_options.OAuthCallbackUrl)}" +
               $"&code_challenge={Uri.EscapeDataString(challenge)}" +
               $"&state={Uri.EscapeDataString(state)}";
    }

    /// <summary>Xử lý callback từ Zalo: kiểm state, đổi authorization_code lấy token, đọc tên/OA ID và lưu vào CSDL.</summary>
    public async Task<ZaloOAuthCompleteResult> CompleteAsync(
        string? code, string? state, string? oaIdHint,
        string currentUserId, int? currentTenantId, bool isSuperAdmin,
        CancellationToken ct = default)
    {
        var fallbackReturn = isSuperAdmin ? "/Platform/ZaloOa" : "/Manage/ZaloOa";
        if (!_options.HasPlatformApp)
            return new ZaloOAuthCompleteResult(false, fallbackReturn, "Ứng dụng Zalo nền tảng chưa được cấu hình (Zalo:AppId / Zalo:AppSecret).");

        if (string.IsNullOrWhiteSpace(state))
            return new ZaloOAuthCompleteResult(false, fallbackReturn, "Thiếu mã xác thực phiên kết nối Zalo. Vui lòng thử lại.");

        OAuthStatePayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<OAuthStatePayload>(_stateProtector.Unprotect(state));
        }
        catch
        {
            return new ZaloOAuthCompleteResult(false, fallbackReturn, "Phiên kết nối Zalo đã hết hạn (quá 10 phút) hoặc không hợp lệ. Vui lòng bấm kết nối lại.");
        }

        var returnUrl = string.IsNullOrWhiteSpace(payload?.ReturnUrl) ? fallbackReturn : payload.ReturnUrl;
        if (payload == null || !string.Equals(payload.UserId, currentUserId, StringComparison.Ordinal))
            return new ZaloOAuthCompleteResult(false, returnUrl, "Phiên kết nối không khớp tài khoản đang đăng nhập.");

        if (!isSuperAdmin && payload.TenantId != currentTenantId)
            return new ZaloOAuthCompleteResult(false, returnUrl, "Không có quyền kết nối OA cho chủ đầu tư khác.");

        if (string.IsNullOrWhiteSpace(code))
            return new ZaloOAuthCompleteResult(false, returnUrl, "Bạn đã hủy hoặc Zalo không trả về mã cấp quyền.");

        var appId = _options.AppId!.Trim();
        var appSecret = _options.AppSecret!.Trim();

        var token = await _api.ExchangeAuthCodeAsync(appId, appSecret, code.Trim(), payload.CodeVerifier, ct);
        if (!token.Ok || string.IsNullOrEmpty(token.AccessToken))
            return new ZaloOAuthCompleteResult(false, returnUrl, $"Không lấy được token từ Zalo: {token.Error}");

        var profile = await _api.GetOaProfileAsync(token.AccessToken, ct);
        var oaId = profile.Ok && !string.IsNullOrEmpty(profile.OaId) ? profile.OaId : oaIdHint?.Trim();
        if (string.IsNullOrEmpty(oaId))
            return new ZaloOAuthCompleteResult(false, returnUrl, $"Không đọc được OA ID từ Zalo: {profile.Message}");

        var oaName = !string.IsNullOrWhiteSpace(profile.Name) ? profile.Name!.Trim() : $"Zalo OA {oaId}";

        await using var db = _dbf.Create();
        var conflict = await db.ZaloOas.AnyAsync(o => o.OaId == oaId && o.TenantId != payload.TenantId, ct);
        if (conflict)
            return new ZaloOAuthCompleteResult(false, returnUrl, $"Zalo OA \"{oaName}\" (ID {oaId}) đã được kết nối với một chủ đầu tư khác.");

        var oa = await db.ZaloOas.FirstOrDefaultAsync(o => o.TenantId == payload.TenantId, ct);
        var isNew = oa == null;
        if (oa == null)
        {
            oa = new ZaloOa { TenantId = payload.TenantId };
            db.ZaloOas.Add(oa);
        }

        oa.Ten = oaName;
        oa.OaId = oaId;
        oa.AppId = appId;
        oa.AppSecretMaHoa = _secrets.Protect(appSecret);
        if (!string.IsNullOrWhiteSpace(_options.OaSecret))
            oa.OaSecretMaHoa = _secrets.Protect(_options.OaSecret);
        oa.AccessTokenMaHoa = _secrets.Protect(token.AccessToken);
        if (!string.IsNullOrWhiteSpace(token.RefreshToken))
            oa.RefreshTokenMaHoa = _secrets.Protect(token.RefreshToken);
        oa.TokenHetHan = DateTime.Now.AddSeconds(Math.Max(token.ExpiresIn, 300));
        oa.DangBat = true;
        oa.LoiCuoi = null;
        oa.LanLoiCuoi = null;

        db.AuditLogs.Add(new AuditLog
        {
            TenantId = payload.TenantId,
            UserId = currentUserId,
            UserName = currentUserId,
            HanhDong = isNew ? "Kết nối Zalo OA (OAuth)" : "Cập nhật Zalo OA (OAuth)",
            ChiTiet = $"{oa.Ten} (OA {oa.OaId})",
        });

        await db.SaveChangesAsync(ct);

        var note = string.IsNullOrWhiteSpace(oa.OaSecretMaHoa)
            ? " Lưu ý: quản trị nền tảng cần khai báo Zalo:OaSecret để nhận tin webhook."
            : "";
        return new ZaloOAuthCompleteResult(true, returnUrl, $"Đã kết nối tự động Zalo OA \"{oa.Ten}\" (ID {oa.OaId}) thành công!{note}", oa);
    }

    public static string NewCodeVerifier() =>
        Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    public static string ComputeCodeChallenge(string codeVerifier) =>
        Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
