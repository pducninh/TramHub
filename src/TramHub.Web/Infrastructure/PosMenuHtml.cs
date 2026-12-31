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

    /// <summary>Dữ liệu giỏ hàng cho <c>pos-cart.js</c>: món còn bán kèm lựa chọn, và chương trình giá tự áp dụng.</summary>
    public static IHtmlContent CartData(IEnumerable<PosProduct> menu, IEnumerable<PosPromotion> km)
    {
        // Bộ mã hóa mặc định của System.Text.Json đã đổi < > & thành \u003C… nên nhúng thẳng vào <script> an toàn.
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            mon = menu.Where(p => !p.HetMon).ToDictionary(p => p.Id.ToString(), p => new
            {
                ten = p.Ten, gia = (long)p.Gia,
                nhom = PosOptionRules.Groups(p).Select(g => new
                {
                    id = g.Id, ten = g.Ten, nhieu = g.ChonNhieu, batBuoc = g.BatBuoc,
                    xs = PosOptionRules.Open(g).Select(o => new { id = o.Id, ten = o.Ten, gia = (long)o.GiaThem }),
                }),
            }),
            km = km.OrderBy(p => p.Id).Select(p => new { ten = p.Ten, phu = p.LaPhuThu, pt = p.PhanTram ?? 0, st = (long)(p.SoTien ?? 0), max = (long)(p.ToiDa ?? 0), min = (long)p.DonToiThieu }),
        });
        return new HtmlString($"<script type=\"application/json\" id=\"pos-data\">{json}</script>");
    }

    /// <summary>Các dòng Tiền hàng / Giảm giá / Phụ thu của hóa đơn, chỉ hiện khi có giảm hoặc phụ thu.</summary>
    public static IEnumerable<(string Ten, string Tien, string Lop)> PriceRows(PosOrder o)
    {
        if (o.GiamGia <= 0 && o.PhuThu <= 0) yield break;
        yield return ("Tiền hàng", PosRules.Money(o.TienHang), "");
        if (o.GiamGia > 0) yield return ("Giảm giá" + (o.LyDoGiam != null ? $" ({o.LyDoGiam})" : ""), "−" + PosRules.Money(o.GiamGia), "text-success");
        if (o.PhuThu > 0) yield return (o.TenPhuThu ?? "Phụ thu", "+" + PosRules.Money(o.PhuThu), "");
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
