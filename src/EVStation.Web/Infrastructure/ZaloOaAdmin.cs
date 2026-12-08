using EVStation.Core.Entities;
using EVStation.Core.Text;
using EVStation.Core.Zalo;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Zalo;
using EVStation.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Web.Infrastructure;

/// <summary>Phần dùng chung giữa trang Zalo OA của Super Admin (OA chung) và của chủ đầu tư (OA riêng).</summary>
public static class ZaloOaAdmin
{
    public static ZaloOaFormViewModel ToForm(ZaloOa oa, ZaloOptions options) => new()
    {
        Id = oa.Id,
        Ten = oa.Ten,
        OaId = oa.OaId,
        AppId = oa.AppId,
        DangBat = oa.DangBat,
        BaoCaoCuoiNgay = oa.BaoCaoCuoiNgay,
        NhacNhapExcel = oa.NhacNhapExcel,
        CoAppSecret = oa.AppSecretMaHoa != null,
        CoOaSecret = oa.OaSecretMaHoa != null,
        CoAccessToken = oa.AccessTokenMaHoa != null,
        CoRefreshToken = oa.RefreshTokenMaHoa != null,
        LaOaChung = oa.TenantId == null,
        WebhookUrl = WebhookUrl(options),
    };

    public static string WebhookUrl(ZaloOptions options) => options.Url("/zalo/webhook");

    /// <summary>Ghi form vào OA. Khóa bí mật / token để trống = giữ nguyên.</summary>
    public static void Apply(ZaloOaFormViewModel vm, ZaloOa oa, ZaloSecretProtector p)
    {
        oa.Ten = vm.Ten.Trim();
        oa.OaId = vm.OaId.Trim();
        oa.AppId = vm.AppId.Trim();
        oa.DangBat = vm.DangBat;
        oa.BaoCaoCuoiNgay = vm.BaoCaoCuoiNgay;
        oa.NhacNhapExcel = vm.NhacNhapExcel;
        if (!string.IsNullOrWhiteSpace(vm.AppSecret)) oa.AppSecretMaHoa = p.Protect(vm.AppSecret);
        if (!string.IsNullOrWhiteSpace(vm.OaSecret)) oa.OaSecretMaHoa = p.Protect(vm.OaSecret);
        if (!string.IsNullOrWhiteSpace(vm.RefreshToken)) oa.RefreshTokenMaHoa = p.Protect(vm.RefreshToken);
        if (!string.IsNullOrWhiteSpace(vm.AccessToken))
        {
            oa.AccessTokenMaHoa = p.Protect(vm.AccessToken);
            oa.TokenHetHan = null; // không biết tuổi token dán vào — gặp lỗi token thì tự làm mới
        }
    }

    public static async Task<string?> ValidateAsync(AppDbContext db, ZaloOaFormViewModel vm)
    {
        var oaId = vm.OaId.Trim();
        if (await db.ZaloOas.AnyAsync(o => o.OaId == oaId && o.Id != vm.Id))
            return "OA ID này đã được kết nối ở một chủ đầu tư khác.";
        if (vm.Id == null && string.IsNullOrWhiteSpace(vm.AccessToken))
            return "Vui lòng dán access token của OA.";
        if (!vm.CoOaSecret && string.IsNullOrWhiteSpace(vm.OaSecret))
            return "Vui lòng nhập OA Secret Key (mục Webhook của ứng dụng Zalo) — thiếu khóa này hệ thống không nhận tin nhắn để chống giả mạo.";
        return null;
    }

    /// <summary>Gọi thử Zalo lấy thông tin OA (token lỗi thì làm mới rồi thử lại).</summary>
    public static async Task<ZaloApiResult> TestAsync(AppDbContext db, ZaloOa oa, ZaloTokenService tokens, IZaloApi api)
    {
        var token = await tokens.GetAsync(db, oa, false, CancellationToken.None);
        if (token == null) return ZaloApiResult.Fail(-1, "Chưa có access token hoặc không giải mã được (thư mục khóa App_Data/dp-keys đã đổi?). Vui lòng dán lại token.");
        var r = await api.GetOaInfoAsync(token, CancellationToken.None);
        if (!r.Ok && ZaloWindow.IsTokenError(r.Error))
        {
            var fresh = await tokens.GetAsync(db, oa, true, CancellationToken.None);
            if (fresh != null && fresh != token) r = await api.GetOaInfoAsync(fresh, CancellationToken.None);
        }
        return r;
    }

    public static async Task FillStatusAsync(AppDbContext db, ZaloOaStatusViewModel vm, int oaId)
    {
        vm.SoNguoiQuanTam = await db.ZaloFollowers.CountAsync(f => f.ZaloOaId == oaId && f.DangQuanTam);
        vm.SoKhachLienKet = await db.ZaloFollowers.CountAsync(f => f.ZaloOaId == oaId && f.CustomerId != null);
        vm.SoQuanTriLienKet = await db.ZaloFollowers.CountAsync(f => f.ZaloOaId == oaId && f.UserId != null);
        vm.NhatKy = await LogAsync(db, oaId, 60);
    }

    /// <summary>Nhật ký tin đến + tin đi gần nhất của một OA (che SĐT khách).</summary>
    public static async Task<List<ZaloLogRow>> LogAsync(AppDbContext db, int oaId, int take)
    {
        var inbound = await db.ZaloInbounds.AsNoTracking().Where(x => x.ZaloOaId == oaId)
            .OrderByDescending(x => x.Id).Take(take).ToListAsync();
        var outbound = await db.ZaloOutbounds.AsNoTracking().Where(x => x.ZaloOaId == oaId)
            .OrderByDescending(x => x.Id).Take(take).ToListAsync();

        var userIds = inbound.Select(x => x.ZaloUserId).Concat(outbound.Select(x => x.ZaloUserId))
            .Where(x => x != null).Distinct().ToList();
        var who = await db.ZaloFollowers.AsNoTracking().Where(f => f.ZaloOaId == oaId && userIds.Contains(f.ZaloUserId))
            .Select(f => new { f.ZaloUserId, f.TenHienThi, Phone = f.Customer != null ? f.Customer.SoDienThoai : null, f.UserId })
            .ToListAsync();
        string? Name(string? uid)
        {
            if (uid == null) return null;
            var w = who.FirstOrDefault(x => x.ZaloUserId == uid);
            var tail = uid.Length > 6 ? "…" + uid[^6..] : uid;
            if (w == null) return tail;
            if (w.Phone != null) return $"{w.TenHienThi ?? "Khách"} · {Masking.Phone(w.Phone)}";
            if (w.UserId != null) return $"{w.TenHienThi ?? "Quản trị"} (quản trị)";
            return w.TenHienThi ?? tail;
        }

        var rows = inbound.Select(x =>
        {
            var ev = ZaloEvent.Parse(x.NoiDungJson);
            var content = ev switch
            {
                null => x.SuKien,
                { ImageUrl: not null } => "[Ảnh]",
                { InfoPhone: not null } => "[Chia sẻ số điện thoại]",
                { Text: not null } => ev.Text!,
                _ => x.SuKien,
            };
            return new ZaloLogRow(x.NhanLuc, true, x.SuKien, content, x.Loi, Name(x.ZaloUserId), x.XuLyLuc != null && x.Loi == null);
        }).Concat(outbound.Select(x => new ZaloLogRow(x.GuiLuc ?? x.TaoLuc, false, ZaloKinds.Label(x.Loai), x.NoiDung, x.Loi,
            Name(x.ZaloUserId), x.TrangThai == ZaloOutboundStatus.DaGui)));
        return rows.OrderByDescending(r => r.ThoiGian).Take(take).ToList();
    }
}
