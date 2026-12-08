using System.Text.RegularExpressions;
using EVStation.Core.Shared.Media;
using EVStation.Infrastructure.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EVStation.Web.Controllers;

/// <summary>
/// Phát ảnh công khai lưu ngoài wwwroot (ảnh trạm). Tên tệp ngẫu nhiên 32 ký tự và không bao giờ đổi nội dung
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
        var path = _storage.Resolve(StationPhotoRules.RelativePath(stationId, m.Groups[1].Value, m.Groups[2].Success));
        if (!System.IO.File.Exists(path)) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(path, "image/jpeg", enableRangeProcessing: false);
    }
}
