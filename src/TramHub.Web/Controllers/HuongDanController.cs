using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Web.Models;

namespace TramHub.Web.Controllers;

/// <summary>
/// Trang công khai /huong-dan: 4 bước lấy ảnh phiên sạc trên app VinFast để tích điểm.
/// Có ?t={slug chủ đầu tư} thì hiện thêm khung giờ ưu đãi và danh mục quà của chủ đầu tư đó (đọc thẳng từ cấu hình).
/// Dùng cho menu Zalo (mục 5), chân trang và link trong tin nhắn khi ảnh không đọc được.
/// </summary>
[AllowAnonymous]
public class HuongDanController : Controller
{
    private readonly SystemDbFactory _dbf;

    public HuongDanController(SystemDbFactory dbf) => _dbf = dbf;

    [HttpGet("/huong-dan")]
    public async Task<IActionResult> Index(string? t, CancellationToken ct)
    {
        var slug = TextNormalizer.Slug(t);
        if (string.IsNullOrEmpty(slug)) return View(new HuongDanViewModel());

        await using var db = _dbf.Create();
        var tenant = await db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Slug == slug && x.DangHoatDong, ct);
        if (tenant == null || !TenantModules.IsEnabled(tenant, SourceModule.Loyalty))
            return View(new HuongDanViewModel());

        var rules = await db.PointRateRules.AsNoTracking()
            .Where(r => r.TenantId == tenant.Id && r.DangBat)
            .OrderByDescending(r => r.DiemMoiKwh).ThenBy(r => r.TuGio)
            .ToListAsync(ct);
        var rewards = await db.Rewards.AsNoTracking()
            .Where(r => r.TenantId == tenant.Id && r.DangMo && (r.SoLuongCon == null || r.SoLuongCon > 0))
            .OrderBy(r => r.ThuTu).ThenBy(r => r.SoDiem)
            .Take(8)
            .ToListAsync(ct);

        return View(new HuongDanViewModel
        {
            TenChuDauTu = tenant.Ten,
            TenantSlug = tenant.Slug,
            KhungGioUuDai = rules,
            Qua = rewards,
            UrlGuiPhieu = "/s/" + tenant.Slug,
            ZaloOaUrl = tenant.ZaloOaUrl,
        });
    }
}
