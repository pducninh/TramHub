using System.Diagnostics;
using EVStation.Core.Tenancy;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EVStation.Web.Controllers;

[AllowAnonymous]
public class HomeController : Controller
{
    public IActionResult Index()
    {
        if (User.IsInRole(Roles.SuperAdmin))
            return RedirectToAction("Index", "ChuDauTu", new { area = "Platform" });
        if (User.IsInRole(Roles.ChuDauTu) || User.IsInRole(Roles.NhanVien))
            return RedirectToAction("Index", "Home", new { area = "Manage" });
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
