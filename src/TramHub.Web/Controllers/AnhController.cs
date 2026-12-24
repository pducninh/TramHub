using System.Text.RegularExpressions;
using TramHub.Core.Pos;
using TramHub.Core.Shared.Media;
using TramHub.Infrastructure.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TramHub.Web.Controllers;

/// <summary>
/// Phát ảnh công khai lưu ngoài wwwroot (ảnh trạm, ảnh món). Tên tệp ngẫu nhiên 32 ký tự và không bao giờ đổi nội dung
/// → cho trình duyệt / CDN lưu 1 năm. Ảnh phiếu sạc (dữ liệu cá nhân) KHÔNG đi qua đây.
/// </summary>
[AllowAnonymous]
public partial class AnhController : Controller
{
    private readonly StorageOptions _storage;

    public AnhController(StorageOptions storage) => _storage = storage;

    [GeneratedRegex(@"^([a-f0-9]{32})(_t)?\.jpg$")]
    private static partial Regex FileRegex();

    [HttpGet("/anh/tram/{stationId:int}/{file}")]
    [ResponseCache(Duration = 31536000, Location = ResponseCacheLocation.Any)]
    public IActionResult Tram(int stationId, string file)
    {
        var m = FileRegex().Match(file ?? "");
        if (!m.Success || !StationPhotoRules.IsValidName(m.Groups[1].Value)) return NotFound();
        return Serve(StationPhotoRules.RelativePath(stationId, m.Groups[1].Value, m.Groups[2].Success));
    }

    /// <summary>Ảnh bán hàng: ảnh món + logo quầy / quán (thực đơn gọi món, màn hình bán hàng, hóa đơn).</summary>
    [HttpGet("/anh/pos/{tenantId:int}/{file}")]
    [ResponseCache(Duration = 31536000, Location = ResponseCacheLocation.Any)]
    public IActionResult Mon(int tenantId, string file)
    {
        var m = FileRegex().Match(file ?? "");
        if (!m.Success || !PosPhotoRules.IsValidName(m.Groups[1].Value)) return NotFound();
        return Serve(PosPhotoRules.RelativePath(tenantId, m.Groups[1].Value, m.Groups[2].Success));
    }

    private IActionResult Serve(string relative)
    {
        var path = _storage.Resolve(relative);
        if (!System.IO.File.Exists(path)) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(path, "image/jpeg", enableRangeProcessing: false);
    }
}
