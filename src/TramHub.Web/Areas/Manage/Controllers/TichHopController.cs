using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Integrations;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Integrations;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class TichHopViewModel
{
    public List<ApiKey> Keys { get; set; } = new();
    public List<WebhookEndpoint> Endpoints { get; set; } = new();
    public List<WebhookDelivery> GanDay { get; set; } = new();
    public string? KhoaMoi { get; set; }
    public string? KhoaKyMoi { get; set; }
    public string ApiBase { get; set; } = "";
}

/// <summary>API mở + webhook cho chủ đầu tư (gói có tính năng API). Khóa API và khóa ký webhook chỉ hiện MỘT lần khi tạo.</summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu), RequireFeature(PlanFeature.Api)]
public class TichHopController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly SiteOptions _site;
    private readonly WebhookSecretProtector _secrets;

    public TichHopController(AppDbContext db, AuditWriter audit, SiteOptions site, WebhookSecretProtector secrets)
    {
        _db = db;
        _audit = audit;
        _site = site;
        _secrets = secrets;
    }

    public async Task<IActionResult> Index(CancellationToken ct) => View(new TichHopViewModel
    {
        Keys = await _db.ApiKeys.AsNoTracking().OrderByDescending(k => k.Id).ToListAsync(ct),
        Endpoints = await _db.WebhookEndpoints.AsNoTracking().OrderBy(e => e.Id).ToListAsync(ct),
        GanDay = await _db.WebhookDeliveries.AsNoTracking().Include(d => d.Event).Include(d => d.Endpoint)
            .OrderByDescending(d => d.Id).Take(30).ToListAsync(ct),
        KhoaMoi = TempData["KhoaMoi"] as string,
        KhoaKyMoi = TempData["KhoaKyMoi"] as string,
        ApiBase = _site.Url("/api/v1"),
    });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoKhoa(string? ten, CancellationToken ct)
    {
        if (await _db.ApiKeys.CountAsync(k => k.ThuHoiLuc == null, ct) >= IntegrationRules.MaxKeys)
        {
            TempData["Error"] = $"Tối đa {IntegrationRules.MaxKeys} khóa đang dùng. Thu hồi bớt khóa cũ.";
            return RedirectToAction(nameof(Index));
        }
        var (full, prefix, hash) = IntegrationRules.NewKey();
        var name = string.IsNullOrWhiteSpace(ten) ? "Khóa API" : ten.Trim()[..Math.Min(100, ten.Trim().Length)];
        _db.ApiKeys.Add(new ApiKey { Ten = name, Prefix = prefix, KeyHash = hash, NguoiTao = User.Identity?.Name });
        _audit.Add("Tạo khóa API", $"{name} ({prefix})");
        await _db.SaveChangesAsync(ct);
        TempData["KhoaMoi"] = full;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ThuHoi(int id, CancellationToken ct)
    {
        var k = await _db.ApiKeys.FindAsync([id], ct);
        if (k == null) return NotFound();
        k.ThuHoiLuc ??= DateTime.Now;
        _audit.Add("Thu hồi khóa API", $"{k.Ten} ({k.Prefix})");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã thu hồi khóa {k.Ten}. Ứng dụng dùng khóa này sẽ bị từ chối ngay.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ThemWebhook(string? url, List<string>? suKien, CancellationToken ct)
    {
        var events = (suKien ?? []).Where(WebhookEvents.All.Contains).Distinct().ToList();
        string? err = IntegrationRules.ValidateUrl(url, out var uri);
        if (err == null && events.Count == 0) err = "Chọn ít nhất một sự kiện.";
        if (err == null && await _db.WebhookEndpoints.CountAsync(ct) >= IntegrationRules.MaxEndpoints)
            err = $"Tối đa {IntegrationRules.MaxEndpoints} địa chỉ webhook.";
        if (err != null)
        {
            TempData["Error"] = err;
            return RedirectToAction(nameof(Index));
        }
        var secret = IntegrationRules.NewSecret();
        _db.WebhookEndpoints.Add(new WebhookEndpoint { Url = uri!.ToString(), SecretMaHoa = _secrets.Protect(secret), SuKien = string.Join(',', events) });
        _audit.Add("Thêm webhook", $"{uri} – {string.Join(", ", events)}");
        await _db.SaveChangesAsync(ct);
        TempData["KhoaKyMoi"] = secret;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BatTat(int id, CancellationToken ct)
    {
        var e = await _db.WebhookEndpoints.FindAsync([id], ct);
        if (e == null) return NotFound();
        e.DangBat = !e.DangBat;
        if (e.DangBat) e.LoiLienTiep = 0;
        _audit.Add(e.DangBat ? "Bật webhook" : "Tắt webhook", e.Url);
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> XoaWebhook(int id, CancellationToken ct)
    {
        var e = await _db.WebhookEndpoints.FindAsync([id], ct);
        if (e == null) return NotFound();
        _db.WebhookEndpoints.Remove(e);
        _audit.Add("Xóa webhook", e.Url);
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã xóa địa chỉ webhook.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Gửi một sự kiện "thu-nghiem" tới đúng địa chỉ này (tác vụ nền gửi trong vòng ~15 giây).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GuiThu(int id, CancellationToken ct)
    {
        var e = await _db.WebhookEndpoints.FindAsync([id], ct);
        if (e == null) return NotFound();
        var now = DateTime.Now;
        var ev = Webhooks.Enqueue(_db, e.TenantId, WebhookEvents.Thu, new { loiNhan = "Kết nối webhook thành công", thoiGian = now });
        ev.PhatTanLuc = now; // không phát tán cho địa chỉ khác
        _db.WebhookDeliveries.Add(new WebhookDelivery { TenantId = e.TenantId, Event = ev, EndpointId = e.Id, LanThuTiep = now, TaoLuc = now });
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã xếp hàng tin thử. Tải lại trang sau ít giây để xem kết quả.";
        return RedirectToAction(nameof(Index));
    }
}
