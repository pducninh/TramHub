using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Html;
using TramHub.Core.Pos;

namespace TramHub.Web.Infrastructure;

/// <summary>Ô ảnh món dùng chung (thực đơn, màn hình bán hàng, gọi món): có ảnh thì ảnh, chưa có thì ô màu + biểu tượng theo nhóm.</summary>
public static class PosMenuHtml
{
    /// <param name="cssClass">Lớp kích thước: <c>thumb-48</c>, <c>thumb-64</c>, <c>thumb-96</c>, <c>thumb-fill</c>…</param>
    /// <param name="large">Dùng bản lớn (xem chi tiết) thay vì bản thu nhỏ.</param>
    /// <param name="eager">Ảnh đầu trang: tải ngay thay vì tải lười.</param>
    public static IHtmlContent Thumb(PosProduct p, string cssClass = "thumb-64", bool large = false, bool eager = false, string? id = null)
    {
        var enc = HtmlEncoder.Default;
        var url = PosPhotoRules.UrlOf(p, thumb: !large);
        var idAttr = id == null ? "" : $" id=\"{enc.Encode(id)}\"";
        if (url != null)
            return new HtmlString($"<span class=\"pos-thumb {enc.Encode(cssClass)}\"{idAttr}><img src=\"{url}\" alt=\"{enc.Encode(p.Ten)}\"" +
                                  (eager ? "" : " loading=\"lazy\"") + " decoding=\"async\" /></span>");
        var tile = PosPhotoRules.Tile(p.Nhom);
        return new HtmlString($"<span class=\"pos-thumb tone-{tile.Tone} {enc.Encode(cssClass)}\"{idAttr} aria-hidden=\"true\"><i class=\"bi {tile.Icon}\"></i></span>");
    }

    /// <summary>Logo quầy / quán (tròn); chưa có logo thì biểu tượng loại quán trên nền màu thương hiệu.</summary>
    /// <param name="icon">Biểu tượng thay logo, VD <c>seller.Icon</c>.</param>
    public static IHtmlContent Logo(string? url, string? alt, string icon = "bi-shop-window", string cssClass = "thumb-48", string? id = null)
    {
        var enc = HtmlEncoder.Default;
        var idAttr = id == null ? "" : $" id=\"{enc.Encode(id)}\"";
        return url != null
            ? new HtmlString($"<span class=\"pos-thumb pos-logo {enc.Encode(cssClass)}\"{idAttr}><img src=\"{enc.Encode(url)}\" alt=\"Logo {enc.Encode(alt ?? "")}\" decoding=\"async\" /></span>")
            : new HtmlString($"<span class=\"pos-thumb pos-logo pos-logo-empty {enc.Encode(cssClass)}\"{idAttr} aria-hidden=\"true\"><i class=\"bi {enc.Encode(icon)}\"></i></span>");
    }
}
