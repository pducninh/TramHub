using System.Text;
using System.Xml.Linq;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared.Discovery;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TramHub.Web.Controllers;

/// <summary>robots.txt + sitemap.xml cho tên miền công khai (Site:PublicUrl). Chỉ liệt kê trang công khai.</summary>
[AllowAnonymous]
public class SeoController : Controller
{
    private readonly IStationDirectory _directory;
    private readonly SiteOptions _site;
    private readonly SystemDbFactory _dbf;

    public SeoController(IStationDirectory directory, SiteOptions site, SystemDbFactory dbf)
    {
        _directory = directory;
        _site = site;
        _dbf = dbf;
    }

    /// <summary>Ứng dụng web (PWA) cho chủ trạm / nhân viên: cài lên màn hình điện thoại, mở thẳng trang quản lý.</summary>
    [HttpGet("/manifest.webmanifest"), ResponseCache(Duration = 3600)]
    public IActionResult Manifest() => new JsonResult(new
    {
        name = $"{_site.Ten} – Quản lý trạm",
        short_name = _site.Ten,
        start_url = "/quan-ly",
        scope = "/",
        display = "standalone",
        background_color = "#ffffff",
        theme_color = "#0b6e4f",
        lang = "vi",
        icons = new[]
        {
            new { src = "/img/app/icon-192.png", sizes = "192x192", type = "image/png", purpose = "any maskable" },
            new { src = "/img/app/icon-512.png", sizes = "512x512", type = "image/png", purpose = "any maskable" },
        },
    }) { ContentType = "application/manifest+json; charset=utf-8" };

    [HttpGet("/robots.txt"), ResponseCache(Duration = 3600)]
    public ContentResult Robots() => Content(
        "User-agent: *\n" +
        "Allow: /\n" +
        "Disallow: /Manage/\nDisallow: /Platform/\nDisallow: /TaiKhoan/\nDisallow: /Khach/\nDisallow: /quan-ly\nDisallow: /tram/tim\nDisallow: /zalo/\n" +
        $"Sitemap: {_site.Url("/sitemap.xml")}\n",
        "text/plain", Encoding.UTF8);

    [HttpGet("/sitemap.xml"), ResponseCache(Duration = 3600)]
    public async Task<IActionResult> Sitemap(CancellationToken ct)
    {
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var all = await _directory.AllAsync(ct);
        var urls = new List<string> { "/", "/tram", "/TichDiem", "/huong-dan", "/huong-dan/tai-xe", "/bang-gia", "/dang-ky", "/dieu-khoan", "/quyen-rieng-tu" };
        urls.AddRange(all.Select(s => s.TinhThanh).Where(t => t != null).Distinct().Select(t => "/tram?tinh=" + Uri.EscapeDataString(t!)));
        urls.AddRange(all.Select(s => "/tram/" + Uri.EscapeDataString(s.MaTram)));
        await using (var db = _dbf.Create())
            urls.AddRange((await ProgramTermsQueries.SlugsAsync(db, ct: ct)).Order().Select(s => TheLeViewModel.Link(s)!));
        var doc = new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XElement(ns + "urlset", urls.Select(u => new XElement(ns + "url", new XElement(ns + "loc", _site.Url(u))))));
        return Content(doc.Declaration + "\n" + doc.Root, "application/xml", Encoding.UTF8);
    }
}
