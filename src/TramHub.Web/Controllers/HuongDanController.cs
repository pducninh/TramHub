using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Controllers;

/// <summary>
/// Hướng dẫn công khai cho khách, từ lần sạc đầu đến lúc kích hoạt ví: /huong-dan (xem trên điện thoại) và
/// /huong-dan/in (2 trang A4, in hoặc lưu PDF). Hai bản cùng nội dung — đổi luồng gửi phiếu / kích hoạt thì sửa CẢ HAI.
/// Có ?t={slug chủ đầu tư} thì hiện thêm khung giờ ưu đãi, quà, màu và Zalo OA của chủ đầu tư đó.
/// </summary>
[AllowAnonymous]
public class HuongDanController : Controller
{
    private readonly SystemDbFactory _dbf;

    public HuongDanController(SystemDbFactory dbf) => _dbf = dbf;

    [HttpGet("/huong-dan"), EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> Index(string? t, CancellationToken ct) => View(await LoadAsync(t, ct));

    [HttpGet("/huong-dan/in"), EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> In(string? t, CancellationToken ct) => View(await LoadAsync(t, ct));

    private async Task<HuongDanViewModel> LoadAsync(string? t, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var slug = TextNormalizer.Slug(t);
        var tenant = string.IsNullOrEmpty(slug) ? null : await db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Slug == slug && x.DangHoatDong, ct);
        if (tenant != null && !TenantModules.IsEnabled(tenant, SourceModule.Loyalty)) tenant = null;

        var oa = tenant != null
            ? await ZaloOaResolver.ForTenantAsync(db, tenant.Id, ct)
            : await db.ZaloOas.AsNoTracking().FirstOrDefaultAsync(o => o.TenantId == null && o.DangBat, ct);
        var coZalo = ZaloOaResolver.IsConnected(oa);
        var tenOa = coZalo ? oa!.Ten : null;
        var linkZalo = coZalo ? "https://zalo.me/" + oa!.OaId : null;
        if (tenant == null) return new HuongDanViewModel { CoZalo = coZalo, TenOa = tenOa, LinkZalo = linkZalo };

        var rules = await db.PointRateRules.AsNoTracking()
            .Where(r => r.TenantId == tenant.Id && r.DangBat)
            .OrderByDescending(r => r.DiemMoiKwh).ThenBy(r => r.TuGio)
            .ToListAsync(ct);
        var rewards = await db.Rewards.AsNoTracking()
            .Where(r => r.TenantId == tenant.Id && r.DangMo && (r.SoLuongCon == null || r.SoLuongCon > 0))
            .OrderBy(r => r.ThuTu).ThenBy(r => r.SoDiem)
            .Take(8)
            .ToListAsync(ct);

        return new HuongDanViewModel
        {
            TenChuDauTu = tenant.Ten,
            TenantSlug = tenant.Slug,
            KhungGioUuDai = rules,
            Qua = rewards,
            UrlGuiPhieu = "/s/" + tenant.Slug,
            ZaloOaUrl = tenant.ZaloOaUrl,
            MauThuongHieu = tenant.MauThuongHieu,
            CoZalo = coZalo,
            TenOa = tenOa,
            LinkZalo = linkZalo,
        };
    }
}
