using System.Text;
using System.Xml.Linq;
using TramHub.Infrastructure.Shared.Discovery;
using TramHub.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TramHub.Web.Controllers;

/// <summary>robots.txt + sitemap.xml cho tên miền công khai (Site:PublicUrl). Chỉ liệt kê trang công khai.</summary>
[AllowAnonymous]
public class SeoController : Controller
{
    private readonly IStationDirectory _directory;
    private readonly SiteOptions _site;

    public SeoController(IStationDirectory directory, SiteOptions site)
    {
        _directory = directory;
        _site = site;
    }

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
        var urls = new List<string> { "/", "/tram", "/TichDiem", "/huong-dan", "/bang-gia", "/dang-ky", "/dieu-khoan", "/quyen-rieng-tu" };
        urls.AddRange(all.Select(s => s.TinhThanh).Where(t => t != null).Distinct().Select(t => "/tram?tinh=" + Uri.EscapeDataString(t!)));
        urls.AddRange(all.Select(s => "/tram/" + Uri.EscapeDataString(s.MaTram)));
        var doc = new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XElement(ns + "urlset", urls.Select(u => new XElement(ns + "url", new XElement(ns + "loc", _site.Url(u))))));
        return Content(doc.Declaration + "\n" + doc.Root, "application/xml", Encoding.UTF8);
    }
}
