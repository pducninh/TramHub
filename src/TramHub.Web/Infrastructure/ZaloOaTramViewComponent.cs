using Microsoft.AspNetCore.Mvc;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;

namespace TramHub.Web.Infrastructure;

/// <summary>
/// Khung "Tích điểm qua Zalo" ở cuối trang gửi phiếu: nút mở Zalo + mã QR của OA.
/// Không hiện khi trang đang mở ngay trong Zalo (khách đã ở đó rồi) hoặc trạm chưa có OA.
/// </summary>
public sealed class ZaloOaTramViewComponent : ViewComponent
{
    private readonly SystemDbFactory _dbf;

    public ZaloOaTramViewComponent(SystemDbFactory dbf) => _dbf = dbf;

    public async Task<IViewComponentResult> InvokeAsync(string? maTram, string? tenantSlug)
    {
        if (Request.Headers.UserAgent.ToString().Contains("Zalo", StringComparison.OrdinalIgnoreCase)) return Content("");
        await using var db = _dbf.Create();
        var oa = await ZaloOaResolver.ForPublicAsync(db, maTram, tenantSlug, HttpContext.RequestAborted);
        return oa == null ? Content("") : View(oa);
    }
}
