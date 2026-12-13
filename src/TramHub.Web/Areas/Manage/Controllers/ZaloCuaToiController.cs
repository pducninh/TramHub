using TramHub.Core.Shared;
using TramHub.Core.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>Chủ đầu tư / nhân viên liên kết Zalo của mình để nhận báo cáo, nhắc việc (nhắn "LK mã" tới OA).</summary>
// Liên kết Zalo vẫn làm được khi gói hết hạn / tạm ngưng: để nhận tin nhắc gia hạn.
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), AllowWhenReadOnly]
public class ZaloCuaToiController : Controller
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ZaloLinkService _links;
    private readonly ZaloSender _sender;

    public ZaloCuaToiController(AppDbContext db, ITenantContext tenant, ZaloLinkService links, ZaloSender sender)
    {
        _db = db;
        _tenant = tenant;
        _links = links;
        _sender = sender;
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

    /// <summary>Gửi 1 tin nhắn thử trực tiếp tới Zalo đã liên kết của chủ trạm/nhân viên để xác nhận nhận được báo cáo.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GuiThu(CancellationToken ct)
    {
        var oa = await ZaloOaResolver.ForTenantAsync(_db, _tenant.TenantId!.Value, ct);
        if (oa == null)
        {
            TempData["Error"] = "Chưa có Zalo OA nào đang bật (OA riêng hoặc OA chung nền tảng).";
            return RedirectToAction(nameof(Index));
        }
        var follower = await _db.ZaloFollowers
            .Where(f => f.ZaloOaId == oa.Id && f.UserId == _tenant.UserId)
            .OrderByDescending(f => f.TuongTacCuoi)
            .FirstOrDefaultAsync(ct);
        if (follower == null)
        {
            TempData["Error"] = $"Tài khoản của bạn chưa liên kết với OA \"{oa.Ten}\". Hãy bấm \"Tạo mã liên kết\" rồi nhắn \"LK ...\" vào OA trước.";
            return RedirectToAction(nameof(Index));
        }

        var msg = $"✅ Kiểm tra kết nối thành công ({DateTime.Now:HH:mm dd/MM/yyyy})!\n" +
                  $"Zalo của bạn đã sẵn sàng nhận báo cáo cuối ngày (21h), nhắc nhập Excel (8h) và cảnh báo phiếu cần xem lại.\n" +
                  $"Nhắn \"6\" hoặc \"bc\" bất cứ lúc nào để xem báo cáo ngay.";
        var r = await _sender.ReplyAsync(_db, oa, follower, msg, "thu-nghiem", ct);
        if (r.Ok)
        {
            TempData["Success"] = $"Đã gửi tin nhắn thử thành công qua OA \"{oa.Ten}\"! Kiểm tra Zalo trên điện thoại của bạn.";
        }
        else if (ZaloWindow.IsOutOfWindowError(r.Error))
        {
            TempData["Error"] = $"Chưa gửi được vì bạn đã quá 7 ngày chưa nhắn tin cho OA \"{oa.Ten}\". Hãy nhắn 1 tin bất kỳ vào OA trước rồi bấm Gửi thử lại.";
        }
        else
        {
            TempData["Error"] = $"Zalo báo lỗi khi gửi thử: {r.Message} (mã {r.Error}).";
        }
        return RedirectToAction(nameof(Index));
    }
}
