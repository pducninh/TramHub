using EVStation.Core.Shared;
using EVStation.Core.Channels.Zalo;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Channels.Zalo;
using EVStation.Web.Infrastructure;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EVStation.Web.Areas.Manage.Controllers;

/// <summary>Chủ đầu tư / nhân viên liên kết Zalo của mình để nhận báo cáo, nhắc việc (nhắn "LK mã" tới OA).</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram)]
public class ZaloCuaToiController : Controller
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ZaloLinkService _links;

    public ZaloCuaToiController(AppDbContext db, ITenantContext tenant, ZaloLinkService links)
    {
        _db = db;
        _tenant = tenant;
        _links = links;
    }

    public async Task<IActionResult> Index()
    {
        var oa = await ZaloOaResolver.ForTenantAsync(_db, _tenant.TenantId!.Value);
        return View(new ZaloCuaToiViewModel
        {
            TenOa = oa?.Ten,
            DaLienKet = await _links.LinkedOaNamesAsync(null, _tenant.UserId),
            MaLienKet = TempData["MaLienKet"] as string,
            PhutHieuLuc = (int)LinkCodeRules.Lifetime.TotalMinutes,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoMa()
    {
        TempData["MaLienKet"] = await _links.CreateCodeAsync(null, _tenant.UserId);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> HuyLienKet()
    {
        var n = await _links.UnlinkUserAsync(_tenant.UserId!);
        TempData["Success"] = n > 0 ? "Đã hủy liên kết Zalo." : "Tài khoản chưa liên kết Zalo.";
        return RedirectToAction(nameof(Index));
    }
}
