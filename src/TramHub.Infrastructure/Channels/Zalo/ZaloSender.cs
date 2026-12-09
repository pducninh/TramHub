using System.Collections.Concurrent;
using TramHub.Core.Channels.Zalo;
using TramHub.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace TramHub.Infrastructure.Channels.Zalo;

public sealed class ZaloOptions
{
    /// <summary>Địa chỉ công khai của trang (VD https://tramhub.vn) — dùng cho link trong tin Zalo và OAuth callback.</summary>
    public string PublicUrl { get; set; } = "http://localhost:5062";

    /// <summary>ID ứng dụng Zalo của nền tảng (dùng cho kết nối 1 chạm OAuth v4 nhiều OA).</summary>
    public string? AppId { get; set; }

    /// <summary>Khóa bí mật của ứng dụng Zalo nền tảng (lưu ở cấu hình máy chủ / biến môi trường).</summary>
    public string? AppSecret { get; set; }

    /// <summary>OA Secret Key (mục Webhook của ứng dụng Zalo nền tảng) — tự gắn cho các OA nối qua OAuth.</summary>
    public string? OaSecret { get; set; }

    /// <summary>Tác vụ nền xử lý Zalo (tắt khi kiểm thử).</summary>
    public bool WorkerEnabled { get; set; } = true;

    public bool HasPlatformApp => !string.IsNullOrWhiteSpace(AppId) && !string.IsNullOrWhiteSpace(AppSecret);

    public string OAuthCallbackUrl => Url("/oa/callback");

    public string Url(string path) => PublicUrl.TrimEnd('/') + "/" + path.TrimStart('/');
}

/// <summary>Mã hóa khóa bí mật / token Zalo (Data Protection, khóa ở App_Data/dp-keys).</summary>
public sealed class ZaloSecretProtector
{
    private readonly IDataProtector _p;
    public ZaloSecretProtector(IDataProtectionProvider provider) => _p = provider.CreateProtector("TramHub.Zalo.v1");
    public string? Protect(string? s) => string.IsNullOrWhiteSpace(s) ? null : _p.Protect(s.Trim());

    public string? Unprotect(string? cipher)
    {
        if (string.IsNullOrEmpty(cipher)) return null;
        try { return _p.Unprotect(cipher); }
        catch { return null; }
    }
}

/// <summary>Báo tác vụ nền có sự kiện Zalo mới cần xử lý ngay.</summary>
public sealed class ZaloSignal
{
    private readonly SemaphoreSlim _s = new(0);
    public void Notify() { if (_s.CurrentCount == 0) _s.Release(); }
    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken ct) => _s.WaitAsync(timeout, ct);
}

public static class ZaloOaResolver
{
    /// <summary>
    /// OA dùng để nhắn khách / chủ đầu tư của một chủ đầu tư: OA riêng (nếu đã khai báo — tắt thì không gửi),
    /// chưa có OA riêng thì dùng OA chung của nền tảng.
    /// </summary>
    public static async Task<ZaloOa?> ForTenantAsync(AppDbContext db, int tenantId, CancellationToken ct = default)
    {
        var own = await db.ZaloOas.FirstOrDefaultAsync(o => o.TenantId == tenantId, ct);
        if (own != null) return own.DangBat ? own : null;
        return await db.ZaloOas.FirstOrDefaultAsync(o => o.TenantId == null && o.DangBat, ct);
    }

    /// <summary>Các chủ đầu tư một OA phục vụ: OA riêng → đúng chủ đầu tư đó; OA chung → null (mọi chủ đầu tư).</summary>
    public static int? TenantScope(ZaloOa oa) => oa.TenantId;
}

public sealed class ZaloTokenService
{
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> Locks = new();
    private readonly IZaloApi _api;
    private readonly ZaloSecretProtector _secrets;
    private readonly ILogger<ZaloTokenService> _log;

    public ZaloTokenService(IZaloApi api, ZaloSecretProtector secrets, ILogger<ZaloTokenService> log)
    {
        _api = api;
        _secrets = secrets;
        _log = log;
    }

    /// <summary>Access token còn hạn của OA (oa phải được theo dõi bởi db) — sắp hết hạn thì tự làm mới.</summary>
    public async Task<string?> GetAsync(AppDbContext db, ZaloOa oa, bool forceRefresh, CancellationToken ct)
    {
        var current = _secrets.Unprotect(oa.AccessTokenMaHoa);
        if (!forceRefresh && current != null && (oa.TokenHetHan == null || oa.TokenHetHan > DateTime.Now.AddMinutes(5)))
            return current;

        var gate = Locks.GetOrAdd(oa.Id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            var appSecret = _secrets.Unprotect(oa.AppSecretMaHoa);
            var refresh = _secrets.Unprotect(oa.RefreshTokenMaHoa);
            if (appSecret == null || refresh == null) return current; // không làm mới được → dùng token đang có

            var r = await _api.RefreshTokenAsync(oa.AppId, appSecret, refresh, ct);
            if (!r.Ok)
            {
                oa.LoiCuoi = Trim("Làm mới token: " + r.Error);
                oa.LanLoiCuoi = DateTime.Now;
                await db.SaveChangesAsync(CancellationToken.None);
                _log.LogWarning("Làm mới token OA #{Id} lỗi: {Error}", oa.Id, r.Error);
                return current;
            }
            oa.AccessTokenMaHoa = _secrets.Protect(r.AccessToken);
            if (!string.IsNullOrEmpty(r.RefreshToken)) oa.RefreshTokenMaHoa = _secrets.Protect(r.RefreshToken);
            oa.TokenHetHan = DateTime.Now.AddSeconds(r.ExpiresIn);
            await db.SaveChangesAsync(CancellationToken.None);
            return r.AccessToken;
        }
        finally
        {
            gate.Release();
        }
    }

    private static string Trim(string s) => s.Length > 500 ? s[..500] : s;
}

/// <summary>Gửi tin qua một OA: lấy token, token lỗi thì làm mới và thử lại 1 lần, ghi lỗi lên OA.</summary>
public sealed class ZaloSender
{
    private readonly IZaloApi _api;
    private readonly ZaloTokenService _tokens;
    private readonly ZaloOptions _options;

    public ZaloSender(IZaloApi api, ZaloTokenService tokens, ZaloOptions options)
    {
        _api = api;
        _tokens = tokens;
        _options = options;
    }

    public IZaloApi Api => _api;

    public async Task<ZaloApiResult> DeliverAsync(AppDbContext db, ZaloOa oa, Func<string, Task<ZaloApiResult>> call, CancellationToken ct)
    {
        var token = await _tokens.GetAsync(db, oa, false, ct);
        if (token == null) return Record(oa, ZaloApiResult.Fail(-1, "OA chưa có access token."));
        var r = await call(token);
        if (!r.Ok && ZaloWindow.IsTokenError(r.Error))
        {
            var fresh = await _tokens.GetAsync(db, oa, true, ct);
            if (fresh != null && fresh != token) r = await call(fresh);
        }
        return Record(oa, r);
    }

    private static ZaloApiResult Record(ZaloOa oa, ZaloApiResult r)
    {
        if (r.Ok) oa.LanGuiCuoi = DateTime.Now;
        else if (!ZaloWindow.IsOutOfWindowError(r.Error))
        {
            oa.LoiCuoi = $"{r.Message} (mã {r.Error})";
            if (oa.LoiCuoi.Length > 500) oa.LoiCuoi = oa.LoiCuoi[..500];
            oa.LanLoiCuoi = DateTime.Now;
        }
        return r;
    }

    /// <summary>Trả lời tin nhắn (ghi nhật ký tin đi). Gọi SaveChanges.</summary>
    /// <param name="logText">Nội dung ghi nhật ký thay cho tin thật (VD che mã OTP).</param>
    public async Task<ZaloApiResult> ReplyAsync(AppDbContext db, ZaloOa oa, ZaloFollower f, string text, string loai = "tra-loi", CancellationToken ct = default, string? logText = null)
    {
        var r = await DeliverAsync(db, oa, t => _api.SendTextAsync(t, f.ZaloUserId, text, ct), ct);
        Log(db, oa, f, loai, logText ?? text, r);
        await db.SaveChangesAsync(ct);
        return r;
    }

    public async Task<ZaloApiResult> ReplyImageAsync(AppDbContext db, ZaloOa oa, ZaloFollower f, byte[] png, string caption, CancellationToken ct = default)
    {
        var r = await DeliverAsync(db, oa, t => _api.SendImageAsync(t, f.ZaloUserId, png, caption, ct), ct);
        Log(db, oa, f, "anh", "[Ảnh] " + caption, r);
        await db.SaveChangesAsync(ct);
        return r;
    }

    /// <summary>Mời người dùng bấm chia sẻ số điện thoại (Zalo gửi về SĐT đã xác minh của tài khoản).</summary>
    public async Task<ZaloApiResult> AskPhoneAsync(AppDbContext db, ZaloOa oa, ZaloFollower f, CancellationToken ct = default)
    {
        var r = await DeliverAsync(db, oa, t => _api.RequestUserInfoAsync(t, f.ZaloUserId,
            "Liên kết số điện thoại tích điểm",
            "Bấm Chia sẻ để Zalo gửi số điện thoại của bạn — dùng để tích điểm, xem điểm và nhận mã đăng nhập.",
            _options.Url("/img/zalo-chia-se.png"), ct), ct);
        Log(db, oa, f, "xin-sdt", "[Mời chia sẻ số điện thoại]", r);
        await db.SaveChangesAsync(ct);
        return r;
    }

    private static void Log(AppDbContext db, ZaloOa oa, ZaloFollower f, string loai, string text, ZaloApiResult r) =>
        db.ZaloOutbounds.Add(new ZaloOutbound
        {
            DoiTuong = ZaloRecipientKind.TrucTiep,
            TenantId = oa.TenantId,
            CustomerId = f.CustomerId,
            ZaloOaId = oa.Id,
            ZaloUserId = f.ZaloUserId,
            Loai = loai,
            NoiDung = text.Length > 4000 ? text[..4000] : text,
            TrangThai = r.Ok ? ZaloOutboundStatus.DaGui : ZaloOutboundStatus.Loi,
            Loi = r.Ok ? null : $"{r.Message} (mã {r.Error})",
            SoLanThu = 1,
            GuiLuc = DateTime.Now,
        });
}

/// <summary>Xếp hàng thông báo Zalo (tác vụ nền gom thành 1 tin / người rồi gửi). Không gọi SaveChanges.</summary>
public static class ZaloNotify
{
    public static void Customer(AppDbContext db, int tenantId, int customerId, string loai, string text) =>
        db.ZaloOutbounds.Add(new ZaloOutbound
        {
            DoiTuong = ZaloRecipientKind.Khach, TenantId = tenantId, CustomerId = customerId, Loai = loai, NoiDung = text,
        });

    public static void Owners(AppDbContext db, int tenantId, string loai, string text) =>
        db.ZaloOutbounds.Add(new ZaloOutbound
        {
            DoiTuong = ZaloRecipientKind.ChuDauTu, TenantId = tenantId, Loai = loai, NoiDung = text,
        });
}
