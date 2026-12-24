using System.Diagnostics;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Discovery;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Discovery;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace TramHub.Web.Controllers;

public class HomeController : Controller
{
    private readonly IStationDirectory _directory;
    private readonly StorageOptions _storage;
    private readonly ILogger<HomeController> _log;

    public HomeController(IStationDirectory directory, StorageOptions storage, ILogger<HomeController> log)
    {
        _directory = directory;
        _storage = storage;
        _log = log;
    }

    /// <summary>Trang chào tramhub.vn: giới thiệu + tìm trạm. Ai vào cũng thấy (kể cả người đã đăng nhập quản trị).</summary>
    [AllowAnonymous]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var all = await _directory.AllAsync(ct);
        return View(new LandingViewModel
        {
            TongQuan = StationDirectory.Summarize(all),
            TheoTinh = ProvinceStats.Of(all),
            Tram = all.Take(30).ToList(),
            SoTramTichDiem = all.Count(s => s.DichVu.Contains(StationService.TichDiem)),
        });
    }

    /// <summary>Lối vào trang làm việc theo vai trò (sau đăng nhập, nút "Trang quản lý").</summary>
    [HttpGet("/quan-ly"), Authorize]
    public IActionResult QuanLy()
    {
        if (User.IsInRole(Roles.SuperAdmin))
            return RedirectToAction("Index", "TongQuan", new { area = "Platform" });
        // Nhân viên quán: chủ quán (quản lý quán) vào Trang quán; nhân viên thường vào thẳng màn hình bán hàng
        // (Trang quán tự chuyển về bán hàng nếu người này không quản lý quán nào).
        if (User.IsInRole(Roles.NhanVienQuan) && !User.IsInRole(Roles.NhanVien) && !User.IsInRole(Roles.ChuDauTu))
            return RedirectToAction("Index", "QuanCuaToi", new { area = "Manage" });
        if (User.IsInRole(Roles.ChuDauTu) || User.IsInRole(Roles.NhanVien))
            return RedirectToAction("Index", "Home", new { area = "Manage" });
        return Redirect("~/");
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        var reqId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        var feat = HttpContext.Features.Get<IExceptionHandlerPathFeature>();
        if (feat?.Error != null)
        {
            _log.LogError(feat.Error, "Lỗi hệ thống tại {Path} (RequestId {ReqId})", feat.Path, reqId);
            FileErrorLog.Write(_storage.Root, $"error-{DateTime.Now:yyyyMMdd}.log", $"{feat.Path} | ReqId={reqId}", feat.Error);
        }
        return View(new ErrorViewModel { RequestId = reqId });
    }
}
