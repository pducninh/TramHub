using TramHub.Core.Shared;

namespace TramHub.Core.Pos;

/// <summary>
/// Chương trình giảm giá hoặc phụ thu của quầy / quán, tính trên cả hóa đơn. Không có <see cref="Ma"/> = tự áp dụng
/// (giờ vàng, phụ thu Tết); có mã = nhân viên nhập mã khách đưa.
/// </summary>
public class PosPromotion : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    /// <summary>Quán áp dụng; null = quầy của chủ trạm.</summary>
    public int? ShopId { get; set; }
    /// <summary>Chỉ một trạm; null = mọi trạm (với quán luôn null).</summary>
    public int? StationId { get; set; }

    public string Ten { get; set; } = string.Empty;
    public bool LaPhuThu { get; set; }
    public string? Ma { get; set; }

    /// <summary>Đúng một trong hai: phần trăm (1–100) hoặc số tiền.</summary>
    public int? PhanTram { get; set; }
    public decimal? SoTien { get; set; }
    /// <summary>Trần số tiền giảm khi giảm theo phần trăm.</summary>
    public decimal? ToiDa { get; set; }
    public decimal DonToiThieu { get; set; }

    public DateTime? TuNgay { get; set; }
    /// <summary>Ngày cuối còn áp dụng.</summary>
    public DateTime? DenNgay { get; set; }
    /// <summary>Khung giờ, phút trong ngày; cả hai null = cả ngày. Từ &gt; Đến = qua nửa đêm.</summary>
    public int? TuPhut { get; set; }
    public int? DenPhut { get; set; }
    /// <summary>Các thứ áp dụng (bit theo <see cref="DayOfWeek"/>); 0 = mọi ngày.</summary>
    public int Thu { get; set; }
    /// <summary>Số hóa đơn tối đa được dùng mã; null = không giới hạn.</summary>
    public int? SoLuot { get; set; }

    public bool DangBat { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public PosShop? Shop { get; set; }
    public Station? Station { get; set; }
}

/// <summary>
/// Quy tắc thuần tính tiền hóa đơn (có test): <c>TongTien = tiền hàng − GiamGia + PhuThu</c>. Mọi nơi đổi món của đơn
/// phải gọi <see cref="Reprice"/>; không tự gán <c>TongTien</c>.
/// </summary>
public static class PosPriceRules
{
    public const int MaxTen = 80;
    public const int MaxMa = 20;
    /// <summary>Giảm / phụ thu theo phần trăm làm tròn xuống bội số này cho dễ trả tiền mặt.</summary>
    public const decimal LamTron = 500;
    public static readonly string[] LyDoNhanh = ["Khách quen", "Món lỗi / chờ lâu", "Nhân viên mua"];

    public static decimal Percent(decimal tien, int phanTram) => Math.Floor(tien * Math.Clamp(phanTram, 0, 100) / 100m / LamTron) * LamTron;

    /// <summary>Mã viết hoa, chỉ chữ không dấu và số; null = không hợp lệ.</summary>
    public static string? NormalizeCode(string? ma)
    {
        var s = ma?.Trim().ToUpperInvariant().Replace(" ", "");
        return s is { Length: >= 3 and <= MaxMa } && s.All(char.IsAsciiLetterOrDigit) ? s : null;
    }

    public static bool IsActive(PosPromotion p, DateTime at)
    {
        if (!p.DangBat) return false;
        var ngay = at.Date;
        if (p.TuPhut is int tu && p.DenPhut is int den)
        {
            var m = at.Hour * 60 + at.Minute;
            if (tu <= den ? m < tu || m >= den : m < tu && m >= den) return false;
            if (tu > den && m < den) ngay = ngay.AddDays(-1);   // sau nửa đêm: vẫn thuộc khung của ngày hôm trước
        }
        return !(p.TuNgay > ngay) && !(p.DenNgay?.Date < ngay) && (p.Thu == 0 || (p.Thu & (1 << (int)ngay.DayOfWeek)) != 0);
    }

    /// <summary>Số tiền giảm / phụ thu trên <paramref name="tien"/>; 0 nếu chưa đủ đơn tối thiểu.</summary>
    public static decimal Amount(PosPromotion p, decimal tien)
    {
        if (tien <= 0 || tien < p.DonToiThieu) return 0;
        var x = p.PhanTram is int pt ? Percent(tien, pt) : p.SoTien ?? 0;
        if (p.PhanTram != null && p.ToiDa is decimal t) x = Math.Min(x, t);
        return p.LaPhuThu ? x : Math.Min(x, tien);
    }

    /// <summary>
    /// Tính lại hóa đơn chưa thu. Thứ tự: giảm tay (hoặc phần giảm đã chốt khi gộp / tách) → mã đã nhập → chương trình tự áp
    /// giảm nhiều nhất. Chương trình xét theo giờ GỌI món. Phụ thu lấy MỘT chương trình cao nhất, tính trên tiền đã giảm.
    /// </summary>
    public static void Reprice(PosOrder o, IReadOnlyCollection<PosPromotion> ct)
    {
        var hang = PosRules.Total(o.Lines);
        var mo = ct.Where(p => p.ShopId == o.ShopId && (p.StationId == null || p.StationId == o.StationId) && IsActive(p, o.TaoLuc)).ToList();
        if (o.GiamPhanTram is int pt) o.GiamGia = Percent(hang, pt);
        else if (o.GiamSoTien is decimal st) o.GiamGia = Math.Min(st, hang);
        else
        {
            var ap = mo.FirstOrDefault(p => p.Id == o.KhuyenMaiId && p.Ma != null && !p.LaPhuThu && Amount(p, hang) > 0)
                     ?? mo.Where(p => p.Ma == null && !p.LaPhuThu && Amount(p, hang) > 0).OrderByDescending(p => Amount(p, hang)).ThenBy(p => p.Id).FirstOrDefault();
            o.KhuyenMaiId = ap?.Id;
            o.GiamGia = ap == null ? 0 : Amount(ap, hang);
            o.LyDoGiam = ap?.Ten;
        }
        var con = hang - o.GiamGia;
        var phu = mo.Where(p => p.Ma == null && p.LaPhuThu && Amount(p, con) > 0).OrderByDescending(p => Amount(p, con)).ThenBy(p => p.Id).FirstOrDefault();
        o.PhuThu = phu == null ? 0 : Amount(phu, con);
        o.TenPhuThu = phu?.Ten;
        o.TongTien = con + o.PhuThu;
    }

    /// <summary>Chốt phần giảm hiện có thành số tiền cố định — khi gộp / tách để tổng tiền không đổi.</summary>
    public static void Freeze(PosOrder o, decimal giamGia, string? lyDo)
    {
        o.GiamPhanTram = null;
        o.GiamSoTien = giamGia > 0 ? giamGia : null;
        o.GiamGia = giamGia;
        o.LyDoGiam = giamGia > 0 ? lyDo : null;
    }

    /// <summary>Chia giảm giá, phụ thu của <paramref name="cu"/> cho hai hóa đơn theo tiền hàng mỗi bên; tổng hai bên bằng đúng tổng cũ.</summary>
    public static void SplitPrice(PosOrder cu, PosOrder moi)
    {
        decimal hangCu = PosRules.Total(cu.Lines), hangMoi = PosRules.Total(moi.Lines), tong = hangCu + hangMoi;
        decimal Phan(decimal x)
        {
            if (x <= 0 || tong <= 0) return 0;
            var chinhXac = Math.Floor(x * hangMoi / tong);
            var tron = Math.Floor(chinhXac / LamTron) * LamTron;
            return x - tron <= hangCu ? tron : chinhXac;
        }
        var (giam, phu) = (Phan(cu.GiamGia), Phan(cu.PhuThu));
        if (cu.GiamGia > 0)
        {
            Freeze(moi, giam, cu.LyDoGiam);
            Freeze(cu, cu.GiamGia - giam, cu.LyDoGiam);
        }
        moi.PhuThu = phu;
        moi.TenPhuThu = phu > 0 ? cu.TenPhuThu : null;
        cu.PhuThu -= phu;
        moi.TongTien = hangMoi - moi.GiamGia + moi.PhuThu;
        cu.TongTien = hangCu - cu.GiamGia + cu.PhuThu;
    }

    /// <summary>Kiểm chương trình trước khi lưu; null = hợp lệ.</summary>
    public static string? Validate(PosPromotion p)
    {
        if (string.IsNullOrWhiteSpace(p.Ten)) return "Nhập tên chương trình.";
        if ((p.PhanTram == null) == (p.SoTien == null)) return "Nhập phần trăm hoặc số tiền.";
        if (p.PhanTram is < 1 or > 100) return "Phần trăm từ 1 đến 100.";
        if (p.SoTien is < 500 or > 10_000_000) return "Số tiền từ 500 đ đến 10.000.000 đ.";
        if (p.LaPhuThu && p.Ma != null) return "Phụ thu tự tính vào hóa đơn, không dùng mã.";
        if (p.DenNgay < p.TuNgay) return "Ngày kết thúc phải sau ngày bắt đầu.";
        if ((p.TuPhut == null) != (p.DenPhut == null)) return "Nhập cả giờ bắt đầu và giờ kết thúc.";
        if (p.TuPhut != null && p.TuPhut == p.DenPhut) return "Giờ bắt đầu và kết thúc đang trùng nhau.";
        if (p.SoLuot is < 1) return "Số lượt dùng phải từ 1.";
        return null;
    }

    private static readonly string[] TenThu = ["CN", "T2", "T3", "T4", "T5", "T6", "T7"];

    /// <summary>Mức: "Giảm 20%, tối đa 30.000 đ" / "Phụ thu 10%".</summary>
    public static string Level(PosPromotion p) =>
        (p.LaPhuThu ? "Phụ thu " : "Giảm ") + (p.PhanTram is int pt ? $"{pt}%" : PosRules.Money(p.SoTien ?? 0))
        + (p.PhanTram != null && p.ToiDa is decimal t ? $", tối đa {PosRules.Money(t)}" : "")
        + (p.DonToiThieu > 0 ? $", đơn từ {PosRules.Money(p.DonToiThieu)}" : "");

    /// <summary>Khi nào: "14:00–16:00 · T2, T3 · đến 05/01".</summary>
    public static string When(PosPromotion p)
    {
        static string Gio(int m) => $"{m / 60:00}:{m % 60:00}";
        var xs = new List<string>();
        if (p.TuPhut is int a && p.DenPhut is int b) xs.Add($"{Gio(a)}–{Gio(b)}");
        if (p.Thu != 0) xs.Add(string.Join(", ", new[] { 1, 2, 3, 4, 5, 6, 0 }.Where(d => (p.Thu & (1 << d)) != 0).Select(d => TenThu[d])));
        if (p.TuNgay is DateTime tu) xs.Add($"từ {tu:dd/MM/yyyy}");
        if (p.DenNgay is DateTime den) xs.Add($"đến {den:dd/MM/yyyy}");
        return xs.Count == 0 ? "Mọi lúc" : string.Join(" · ", xs);
    }
}
