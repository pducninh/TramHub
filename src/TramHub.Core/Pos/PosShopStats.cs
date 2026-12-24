namespace TramHub.Core.Pos;

/// <summary>Tổng một kỳ của quầy / quán (chỉ hóa đơn ĐÃ THU).</summary>
public sealed record PosPeriodTotal(int SoDon, decimal DoanhThu, decimal TienMat, decimal ChuyenKhoan, decimal TienDiem)
{
    public static readonly PosPeriodTotal Empty = new(0, 0, 0, 0, 0);
    public decimal TrungBinhDon => SoDon == 0 ? 0 : Math.Round(DoanhThu / SoDon, 0);
}

public sealed record PosDayTotal(DateTime Ngay, int SoDon, decimal DoanhThu);

public sealed record PosTopItem(int? ProductId, string TenMon, int SoLuong, decimal DoanhThu);

public sealed record PosShopDashboard(
    PosPeriodTotal HomNay, PosPeriodTotal HomQua, PosPeriodTotal BayNgay, PosPeriodTotal ThangNay,
    IReadOnlyList<PosDayTotal> TheoNgay, IReadOnlyList<PosTopItem> BanChay);

/// <summary>
/// Số liệu trang quán (thuần, có test): ngày của hóa đơn = lúc THU TIỀN (<see cref="PosOrder.ThanhToanLuc"/>),
/// doanh thu = tổng hóa đơn (gồm phần trả bằng điểm), bán chạy = tháng này theo số lượng.
/// </summary>
public static class PosShopStats
{
    public const int SoNgay = 7;
    public const int SoMonBanChay = 5;

    /// <summary>Mốc đầu cần tải hóa đơn: sớm hơn giữa đầu tháng và 7 ngày gần nhất.</summary>
    public static DateTime LoadFrom(DateTime today)
    {
        var d = today.Date;
        var month = new DateTime(d.Year, d.Month, 1);
        var week = d.AddDays(-(SoNgay - 1));
        return month < week ? month : week;
    }

    public static PosShopDashboard Build(IEnumerable<PosOrder> orders, DateTime today)
    {
        var d = today.Date;
        var paid = orders.Where(o => o.TrangThai == PosOrderStatus.DaThanhToan && o.ThanhToanLuc != null).ToList();
        PosPeriodTotal Sum(DateTime from, DateTime toExclusive)
        {
            var xs = paid.Where(o => o.ThanhToanLuc >= from && o.ThanhToanLuc < toExclusive).ToList();
            return xs.Count == 0 ? PosPeriodTotal.Empty : new PosPeriodTotal(xs.Count, xs.Sum(o => o.TongTien), xs.Sum(o => o.TienMat),
                xs.Sum(o => o.ChuyenKhoan), xs.Sum(o => o.TienTruBangDiem));
        }

        var month = new DateTime(d.Year, d.Month, 1);
        var days = Enumerable.Range(0, SoNgay).Select(i => d.AddDays(i - (SoNgay - 1)))
            .Select(day => { var t = Sum(day, day.AddDays(1)); return new PosDayTotal(day, t.SoDon, t.DoanhThu); }).ToList();
        var top = paid.Where(o => o.ThanhToanLuc >= month && o.ThanhToanLuc < d.AddDays(1))
            .SelectMany(o => o.Lines)
            .GroupBy(l => l.ProductId is int id ? "#" + id : "@" + l.TenMon)
            .Select(g => new PosTopItem(g.First().ProductId, g.OrderByDescending(l => l.Id).First().TenMon, g.Sum(l => l.SoLuong), g.Sum(l => l.ThanhTien)))
            .OrderByDescending(x => x.SoLuong).ThenByDescending(x => x.DoanhThu).ThenBy(x => x.TenMon)
            .Take(SoMonBanChay).ToList();

        return new PosShopDashboard(
            Sum(d, d.AddDays(1)), Sum(d.AddDays(-1), d), Sum(d.AddDays(-(SoNgay - 1)), d.AddDays(1)), Sum(month, d.AddDays(1)),
            days, top);
    }

    /// <summary>So với hôm qua: "+12%" / "−5%" / null khi hôm qua chưa bán.</summary>
    public static string? Change(decimal now, decimal before)
    {
        if (before <= 0) return null;
        var pct = (int)Math.Round((now - before) * 100 / before, MidpointRounding.AwayFromZero);
        return pct switch { > 0 => $"+{pct}%", < 0 => $"−{-pct}%", _ => "0%" };
    }
}
