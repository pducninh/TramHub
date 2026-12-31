using TramHub.Core.Shared;

namespace TramHub.Core.Pos;

public enum PosVoidKind
{
    /// <summary>Bớt / bỏ món khỏi đơn chưa thu.</summary>
    BotMon = 0,
    HuyDonChuaThu = 1,
    HuyDonDaThu = 2,
    /// <summary>Giảm giá tay hoặc nhập mã giảm giá.</summary>
    GiamGia = 3,
}

/// <summary>
/// Nhật ký bớt món / hủy đơn — để chủ quán soát việc thu tiền rồi hủy đơn. Chỉ thêm, không sửa / xóa; ghi CHỈ qua
/// <c>PosService</c> trong cùng lần lưu với thay đổi của đơn. Không lưu tên / SĐT khách.
/// </summary>
public class PosVoid : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public int? ShopId { get; set; }
    /// <summary>Hóa đơn (không khóa ngoại).</summary>
    public long OrderId { get; set; }
    public string SoHoaDon { get; set; } = string.Empty;
    public PosVoidKind Viec { get; set; }
    /// <summary>Món đã bớt, VD "2× Cà phê sữa".</summary>
    public string Mon { get; set; } = string.Empty;
    public decimal SoTien { get; set; }
    public string LyDo { get; set; } = string.Empty;
    /// <summary>Đã in phiếu tạm tính đưa khách trước khi bớt / hủy — dấu hiệu cần xem kỹ.</summary>
    public bool SauTamTinh { get; set; }
    public string NguoiLam { get; set; } = string.Empty;
    public string? NguoiLamId { get; set; }
    public DateTime Luc { get; set; } = DateTime.Now;
}

/// <summary>Món tạm hết ở MỘT trạm (món bán chung nhiều trạm chỉ hết ở trạm báo). Quá <see cref="Den"/> tự bán lại.</summary>
public class PosSoldOut : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public int ProductId { get; set; }
    public DateTime Den { get; set; }
    public string? NguoiBao { get; set; }

    public PosProduct? Product { get; set; }
}

/// <summary>Người thao tác trên đơn (tên hiện ra + mã tài khoản).</summary>
public sealed record PosActor(string Ten, string? Id = null);

/// <summary>Tổng theo người trong nhật ký bớt / hủy.</summary>
public sealed record PosVoidPerson(string Ten, int SoLan, decimal SoTien, int SauTamTinh);

/// <summary>Quy tắc thuần sửa đơn chưa thu: bớt món, tách hóa đơn, tiền khách đưa, hết món (có test).</summary>
public static class PosEditRules
{
    public const int MaxLyDo = 200;
    /// <summary>Quán bán khuya: "hết hôm nay" kéo dài đến 4 giờ sáng hôm sau.</summary>
    public const int GioSangNgay = 4;

    public static readonly string[] LyDoNhanh = ["Khách đổi ý", "Hết món", "Nhân viên bấm nhầm", "Khách không nhận"];

    /// <summary>Gom lý do chọn nhanh và phần gõ thêm; null = chưa có lý do.</summary>
    public static string? LyDo(string? chon, string? khac = null)
    {
        var s = string.Join(": ", new[] { chon, khac }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));
        return PosTableRules.Clean(s, MaxLyDo);
    }

    public static DateTime HetDen(DateTime now) => now.Hour < GioSangNgay ? now.Date.AddHours(GioSangNgay) : now.Date.AddDays(1).AddHours(GioSangNgay);

    /// <summary>
    /// Phần tiền còn phải trả chia tiền mặt / chuyển khoản. <paramref name="tienMat"/> chỉ dùng khi trả cả hai cách:
    /// phải lớn hơn 0 và nhỏ hơn số còn lại. Null = số tiền mặt chưa hợp lệ.
    /// </summary>
    public static (decimal TienMat, decimal ChuyenKhoan)? Money(decimal conLai, PosMoneyMethod cach, decimal? tienMat) => cach switch
    {
        PosMoneyMethod.TienMat => (conLai, 0),
        PosMoneyMethod.ChuyenKhoan => (0, conLai),
        _ => tienMat is decimal t && t > 0 && t < conLai ? (t, conLai - t) : null,
    };

    /// <summary>
    /// Tách hóa đơn: chuyển số lượng khách chọn (mã dòng → số lượng) sang <paramref name="moi"/>, tính lại tổng và tên người gọi
    /// của cả hai. Trả câu lỗi, null = xong. Mỗi bên phải còn ít nhất một món.
    /// </summary>
    public static string? Split(PosOrder cu, PosOrder moi, IReadOnlyDictionary<long, int> lay)
    {
        var chon = lay.Where(kv => kv.Value > 0).ToList();
        if (chon.Count == 0) return "Chọn món muốn tách ra.";
        if (chon.Any(kv => cu.Lines.FirstOrDefault(l => l.Id == kv.Key) is not { } l || kv.Value > l.SoLuong))
            return "Đơn vừa thay đổi. Tải lại trang rồi chọn lại món.";
        if (chon.Sum(kv => kv.Value) >= cu.Lines.Sum(l => l.SoLuong)) return "Để lại ít nhất một món ở hóa đơn cũ.";
        foreach (var (id, sl) in chon)
        {
            var l = cu.Lines.First(x => x.Id == id);
            moi.Lines.Add(new PosOrderLine
            {
                TenantId = l.TenantId, ProductId = l.ProductId, TenMon = l.TenMon, DonGia = l.DonGia, SoLuong = sl, NguoiGoi = l.NguoiGoi,
                TuyChon = l.TuyChon, GhiChu = l.GhiChu, GiaVon = l.GiaVon,
            });
            if (sl == l.SoLuong) cu.Lines.Remove(l); else l.SoLuong -= sl;
        }
        foreach (var o in new[] { cu, moi })
            if (cu.TenKhach != null || o == moi) o.TenKhach = Names(o) ?? o.TenKhach;
        PosPriceRules.SplitPrice(cu, moi);
        return null;
    }

    private static string? Names(PosOrder o) => PosTableRules.Clean(string.Join(", ", o.Lines.Select(l => l.NguoiGoi)
        .Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.CurrentCultureIgnoreCase)), PosOrder.MaxTenKhachGop);

    public static string Summary(IEnumerable<PosOrderLine> lines)
    {
        var s = string.Join(", ", lines.Select(l => $"{l.SoLuong}× {PosOptionRules.FullName(l)}"));
        return s.Length > 300 ? s[..299] + "…" : s;
    }

    public static string Label(PosVoidKind k) => k switch
    {
        PosVoidKind.BotMon => "Bớt món",
        PosVoidKind.HuyDonChuaThu => "Hủy đơn chưa thu",
        PosVoidKind.GiamGia => "Giảm giá",
        _ => "Hủy đơn đã thu tiền",
    };

    public static List<PosVoidPerson> ByPerson(IEnumerable<PosVoid> xs) =>
        xs.GroupBy(x => x.NguoiLamId ?? "@" + x.NguoiLam)
          .Select(g => new PosVoidPerson(g.OrderByDescending(x => x.Luc).First().NguoiLam, g.Count(), g.Sum(x => x.SoTien), g.Count(x => x.SauTamTinh)))
          .OrderByDescending(p => p.SoTien).ToList();
}
