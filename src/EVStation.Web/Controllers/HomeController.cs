using System.Diagnostics;
using EVStation.Core.Shared;
using EVStation.Infrastructure.Shared.Directory;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EVStation.Web.Controllers;

public class HomeController : Controller
{
    private readonly IStationDirectory _directory;

    public HomeController(IStationDirectory directory) => _directory = directory;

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
        });
    }

    /// <summary>Lối vào trang làm việc theo vai trò (sau đăng nhập, nút "Trang quản lý").</summary>
    [HttpGet("/quan-ly"), Authorize]
    public IActionResult QuanLy()
    {
        if (User.IsInRole(Roles.SuperAdmin))
            return RedirectToAction("Index", "ChuDauTu", new { area = "Platform" });
        if (User.IsInRole(Roles.ChuDauTu) || User.IsInRole(Roles.NhanVien))
            return RedirectToAction("Index", "Home", new { area = "Manage" });
        return Redirect("~/");
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
