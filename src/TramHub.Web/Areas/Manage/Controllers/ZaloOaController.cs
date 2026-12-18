using TramHub.Core.Shared.Billing;
using System.Security.Claims;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Core.Shared.Text;
using TramHub.Core.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>
/// Zalo OA riêng của chủ đầu tư. Chưa kết nối thì dùng OA chung của nền tảng (nếu có).
/// Bảng ZaloOas không lọc theo chủ đầu tư → MỌI truy vấn ở đây phải lọc TenantId của người đăng nhập.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu)]
public class ZaloOaController : Controller
{
    private const string FormView = "~/Views/Shared/ZaloOa/Form.cshtml";
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ZaloSecretProtector _secrets;
    private readonly ZaloTokenService _tokens;
    private readonly ZaloOAuthService _oauth;
    private readonly IZaloApi _api;
    private readonly ZaloOptions _options;
    private readonly SiteOptions _site;
    private readonly AuditWriter _audit;

    public ZaloOaController(AppDbContext db, ITenantContext tenant, ZaloSecretProtector secrets, ZaloTokenService tokens,
        ZaloOAuthService oauth, IZaloApi api, ZaloOptions options, SiteOptions site, AuditWriter audit)
    {
        _db = db;
        _tenant = tenant;
        _secrets = secrets;
        _tokens = tokens;
        _oauth = oauth;
        _api = api;
        _options = options;
        _site = site;
        _audit = audit;
    }

    private int Me => _tenant.TenantId!.Value;

    private Task<ZaloOa?> MineAsync() => _db.ZaloOas.FirstOrDefaultAsync(o => o.TenantId == Me);

    [HttpGet("/Admin/ZaloOa")]
    public IActionResult AdminAlias() => RedirectToAction(nameof(Index));

    public async Task<IActionResult> Index()
    {
        var tenant = await _db.Tenants.AsNoTracking().FirstAsync(t => t.Id == Me);
        var slug = string.IsNullOrWhiteSpace(tenant.Slug) ? TextNormalizer.Slug(tenant.Ten) : tenant.Slug;
        if (string.IsNullOrEmpty(slug)) slug = $"tram-{tenant.Id}";

        var urlTichDiem = _site.Url($"s/{slug}");
        var urlRewards = _site.Url($"s/{slug}/rewards");
        var urlCarWash = _site.Url($"s/{slug}/carwash");
        var pointRateRules = await _db.PointRateRules.AsNoTracking()
            .Include(r => r.Station)
            .Where(r => r.TenantId == Me && r.DangBat)
            .ToListAsync();

        var oa = await MineAsync();
        var vm = new ZaloOaStatusViewModel
        {
            Oa = oa,
            WebhookUrl = ZaloOaAdmin.WebhookUrl(_options),
            TenChuDauTu = tenant.Ten,
            TenantSlug = slug,
            ZaloOaUrl = tenant.ZaloOaUrl,
            ZaloOaQrDataUri = string.IsNullOrWhiteSpace(tenant.ZaloOaUrl) ? null : QrImage.DataUri(tenant.ZaloOaUrl, 7),
            MauThuongHieu = tenant.MauThuongHieu,
            UrlTichDiem = urlTichDiem,
            UrlRewards = urlRewards,
            UrlCarWash = urlCarWash,
            EnableLoyalty = TenantModules.IsAvailable(tenant, SourceModule.Loyalty),
            EnablePos = TenantModules.IsAvailable(tenant, SourceModule.Pos),
            EnableCarWashIoT = TenantModules.IsAvailable(tenant, SourceModule.CarWash),
            DaCauHinhAppNenTang = _options.HasPlatformApp,
            OAuthCallbackUrl = _options.OAuthCallbackUrl,
            TinNhanChaoMung =
                $"Chào mừng Quý khách đến với {tenant.Ten}!\n" +
                $"⚡ Sạc xe tích điểm theo giờ sạc và cấu hình của trạm.\n" +
                $"{ZaloText.PointRateDescription(pointRateRules)}\n\n" +
                $"👉 Chọn nút Menu bên dưới hoặc bấm nhanh:\n" +
                $"• Tích điểm sạc: {urlTichDiem}\n" +
                $"• {(TenantModules.IsAvailable(tenant, SourceModule.Pos) ? "Đổi quà & Gọi món" : "Đổi quà")}: {urlRewards}\n" +
                $"• Rửa xe tự động: {urlCarWash}\n\n" +
                $"Chúc Quý khách vạn dặm bình an!",
        };
        if (oa == null)
            vm.TenOaChung = await _db.ZaloOas.Where(o => o.TenantId == null && o.DangBat).Select(o => o.Ten).FirstOrDefaultAsync();
        var shown = oa ?? await _db.ZaloOas.FirstOrDefaultAsync(o => o.TenantId == null && o.DangBat);
        if (oa != null) await ZaloOaAdmin.FillStatusAsync(_db, vm, oa.Id);
        if (shown != null)
        {
            // OA chung: chỉ đếm khách / quản trị của chủ đầu tư này, không hiện nhật ký của chủ đầu tư khác.
            if (oa == null)
            {
                var myUsers = _db.Users.Where(u => u.TenantId == Me).Select(u => u.Id);
                vm.SoQuanTriLienKet = await _db.ZaloFollowers.CountAsync(f => f.ZaloOaId == shown.Id && f.UserId != null && myUsers.Contains(f.UserId));
            }
        }
        vm.SoThongBaoCho = await _db.ZaloOutbounds.CountAsync(o => o.TenantId == Me && o.TrangThai == ZaloOutboundStatus.ChoGui);
        return View(vm);
    }

    /// <summary>Cập nhật đường dẫn ngắn (slug) dùng cho 3 nút Menu Zalo OA.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateSlug(string? slug)
    {
        var normalized = TextNormalizer.Slug(slug);
        if (string.IsNullOrEmpty(normalized))
        {
            TempData["Error"] = "Đường dẫn ngắn chỉ gồm chữ thường không dấu, số và dấu gạch ngang (VD: hong-thanh).";
            return RedirectToAction(nameof(Index));
        }
        if (await _db.Tenants.AnyAsync(t => t.Id != Me && t.Slug == normalized))
        {
            TempData["Error"] = $"Đường dẫn \"{normalized}\" đã được trạm khác sử dụng. Vui lòng chọn tên khác.";
            return RedirectToAction(nameof(Index));
        }
        var tenant = await _db.Tenants.FirstAsync(t => t.Id == Me);
        var cu = tenant.Slug;
        tenant.Slug = normalized;
        _audit.Add("Đổi đường dẫn Menu Zalo OA", $"{cu} → {normalized}");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã cập nhật đường dẫn Menu Zalo OA thành /s/{normalized}.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Lưu link / OA ID Zalo OA của chủ đầu tư để tạo mã QR và hiển thị cho khách.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateZaloOaUrl(string? zaloOaUrl)
    {
        var normalized = TextNormalizer.ZaloOaUrl(zaloOaUrl);
        if (!string.IsNullOrWhiteSpace(zaloOaUrl) && normalized == null)
        {
            TempData["Error"] = "Link Zalo OA không hợp lệ. Nhập OA ID (chỉ gồm chữ số) hoặc link https://zalo.me/...";
            return RedirectToAction(nameof(Index));
        }
        var tenant = await _db.Tenants.FirstAsync(t => t.Id == Me);
        tenant.ZaloOaUrl = normalized;
        _audit.Add("Cập nhật link Zalo OA chủ đầu tư", normalized ?? "(xóa)");
        await _db.SaveChangesAsync();
        TempData["Success"] = normalized != null
            ? "Đã lưu link & tạo mã QR Zalo OA của chủ đầu tư."
            : "Đã xóa link Zalo OA của chủ đầu tư.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Màu thương hiệu trên trang khách của chủ đầu tư (/s/{slug}, /goi-mon). Trống = dùng màu nền tảng.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateBrandColor(string? mau)
    {
        var raw = BrandColor.Normalize(mau);
        if (!string.IsNullOrWhiteSpace(mau) && raw == null)
        {
            TempData["Error"] = "Mã màu không hợp lệ. Chọn màu trong bảng màu hoặc nhập dạng #0b6e4f.";
            return RedirectToAction(nameof(Index));
        }
        var readable = BrandColor.Readable(raw);
        var tenant = await _db.Tenants.FirstAsync(t => t.Id == Me);
        tenant.MauThuongHieu = readable;
        _audit.Add("Đổi màu thương hiệu trang khách", readable ?? "(màu mặc định)");
        await _db.SaveChangesAsync();
        TempData["Success"] = readable == null
            ? "Trang khách đã về màu mặc định."
            : readable != raw
                ? $"Đã lưu màu {readable}. Màu bạn chọn hơi nhạt nên hệ thống làm đậm thêm để khách đọc chữ rõ."
                : $"Đã lưu màu {readable} cho trang khách.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Bắt đầu luồng OAuth v4 (1 chạm) — chuyển chủ trạm sang trang cấp quyền của Zalo.</summary>
    [HttpPost, ValidateAntiForgeryToken, RequireFeature(PlanFeature.ZaloOaRieng)]
    public IActionResult ConnectOAuth()
    {
        if (!_options.HasPlatformApp)
        {
            TempData["Error"] = "Nền tảng chưa cấu hình Zalo:AppId và Zalo:AppSecret để kết nối tự động.";
            return RedirectToAction(nameof(Index));
        }
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        var url = _oauth.BuildAuthorizeUrl(Me, userId, Url.Action(nameof(Index)) ?? "/Manage/ZaloOa");
        return Redirect(url);
    }

    // OA riêng thương hiệu trạm chỉ có ở gói có tính năng này (gói khác dùng OA chung của nền tảng).
    [HttpGet, RequireFeature(PlanFeature.ZaloOaRieng)]
    public async Task<IActionResult> Create()
    {
        if (await MineAsync() != null) return RedirectToAction(nameof(Edit));
        return View(FormView, new ZaloOaFormViewModel { WebhookUrl = ZaloOaAdmin.WebhookUrl(_options) });
    }

    [HttpPost, ValidateAntiForgeryToken, RequireFeature(PlanFeature.ZaloOaRieng)]
    public async Task<IActionResult> Create(ZaloOaFormViewModel vm)
    {
        vm.Id = null;
        vm.WebhookUrl = ZaloOaAdmin.WebhookUrl(_options);
        if (await MineAsync() != null) return RedirectToAction(nameof(Edit));
        if (!ModelState.IsValid) return View(FormView, vm);
        if (await ZaloOaAdmin.ValidateAsync(_db, vm) is { } err)
        {
            ModelState.AddModelError(string.Empty, err);
            return View(FormView, vm);
        }
        var oa = new ZaloOa { TenantId = Me };
        ZaloOaAdmin.Apply(vm, oa, _secrets);
        _db.ZaloOas.Add(oa);
        _audit.Add("Kết nối Zalo OA", $"{oa.Ten} (OA {oa.OaId})");
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu kết nối Zalo OA. Bấm \"Kiểm tra kết nối\" để thử.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet, RequireFeature(PlanFeature.ZaloOaRieng)]
    public async Task<IActionResult> Edit()
    {
        var oa = await MineAsync();
        if (oa == null) return RedirectToAction(nameof(Create));
        return View(FormView, ZaloOaAdmin.ToForm(oa, _options));
    }

    [HttpPost, ValidateAntiForgeryToken, RequireFeature(PlanFeature.ZaloOaRieng)]
    public async Task<IActionResult> Edit(ZaloOaFormViewModel vm)
    {
        var oa = await MineAsync();
        if (oa == null) return RedirectToAction(nameof(Create));
        vm.Id = oa.Id;
        vm.WebhookUrl = ZaloOaAdmin.WebhookUrl(_options);
        vm.CoAppSecret = oa.AppSecretMaHoa != null;
        vm.CoOaSecret = oa.OaSecretMaHoa != null;
        vm.CoAccessToken = oa.AccessTokenMaHoa != null;
        vm.CoRefreshToken = oa.RefreshTokenMaHoa != null;
        if (!ModelState.IsValid) return View(FormView, vm);
        if (await ZaloOaAdmin.ValidateAsync(_db, vm) is { } err)
        {
            ModelState.AddModelError(string.Empty, err);
            return View(FormView, vm);
        }
        ZaloOaAdmin.Apply(vm, oa, _secrets);
        _audit.Add("Sửa kết nối Zalo OA", $"{oa.Ten} (OA {oa.OaId})");
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu kết nối Zalo OA.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Test()
    {
        var oa = await MineAsync();
        if (oa == null) return RedirectToAction(nameof(Index));
        var r = await ZaloOaAdmin.TestAsync(_db, oa, _tokens, _api);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? $"Kết nối thành công: {r.Message}." : $"Zalo báo lỗi: {r.Message} (mã {r.Error}).";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle()
    {
        var oa = await MineAsync();
        if (oa == null) return RedirectToAction(nameof(Index));
        oa.DangBat = !oa.DangBat;
        _audit.Add(oa.DangBat ? "Bật Zalo OA" : "Tắt Zalo OA", oa.Ten);
        await _db.SaveChangesAsync();
        TempData["Success"] = oa.DangBat ? "Đã bật Zalo OA." : "Đã tắt Zalo OA — hệ thống không nhắn tin cho khách của bạn nữa.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Gỡ kết nối OA riêng (xóa cả danh sách người quan tâm & liên kết) — quay về OA chung của nền tảng.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete()
    {
        var oa = await MineAsync();
        if (oa == null) return RedirectToAction(nameof(Index));
        _db.ZaloOas.Remove(oa);
        _audit.Add("Gỡ kết nối Zalo OA", $"{oa.Ten} (OA {oa.OaId})");
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã gỡ kết nối Zalo OA.";
        return RedirectToAction(nameof(Index));
    }
}
