using ClosedXML.Excel;

namespace TramHub.Core.Shared;

/// <summary>Số liệu thô của một trạm trong một kỳ (gom từ các module ở tầng Web — Shared không tham chiếu module).</summary>
public sealed class StationMetrics
{
    public int StationId { get; init; }
    public string TenTram { get; init; } = "";
    public string? TinhThanh { get; init; }
    public bool DangHoatDong { get; init; } = true;

    public int SoPhien { get; set; }
    public decimal Kwh { get; set; }
    public decimal DoanhThuSac { get; set; }
    /// <summary>Bán hàng + rửa xe, chỉ phần tiền.</summary>
    public decimal DoanhThuDichVu { get; set; }
    public decimal ThuKhac { get; set; }
    public decimal Chi { get; set; }
    public decimal LaiLo => DoanhThuSac + DoanhThuDichVu + ThuKhac - Chi;

    /// <summary>Phiên sạc có phiếu tích điểm đã xác nhận.</summary>
    public int PhienTichDiem { get; set; }
    public int KhachTichDiem { get; set; }
    public int DiemCong { get; set; }
    /// <summary>Mã quà khách dùng tại trạm (nhân viên xác nhận).</summary>
    public int QuaDaDung { get; set; }
    public int SuCoMoi { get; set; }
    public int SuCoDangMo { get; set; }
    public int SoDanhGia { get; set; }
    public decimal? SaoTrungBinh { get; set; }

    public decimal? TyLeTichDiem => SoPhien == 0 ? null : Math.Round((decimal)PhienTichDiem / SoPhien * 100, 1);
}

public sealed record ChainRow(StationMetrics Ky, StationMetrics? KyTruoc, IReadOnlyList<string> CanhBao)
{
    public decimal? TangDoanhThu => ChainReport.Change(Ky.DoanhThuSac + Ky.DoanhThuDichVu, KyTruoc == null ? null : KyTruoc.DoanhThuSac + KyTruoc.DoanhThuDichVu);
    public decimal? TangKwh => ChainReport.Change(Ky.Kwh, KyTruoc?.Kwh);
}

public sealed record ChainGroup(string TinhThanh, StationMetrics Tong, StationMetrics TongKyTruoc, int SoTram)
{
    public decimal? TangDoanhThu => ChainReport.Change(Tong.DoanhThuSac + Tong.DoanhThuDichVu, TongKyTruoc.DoanhThuSac + TongKyTruoc.DoanhThuDichVu);
}

public sealed record ChainReportResult(
    DateTime Tu, DateTime Den, DateTime TuKyTruoc,
    IReadOnlyList<ChainRow> Rows, IReadOnlyList<ChainGroup> TheoTinh,
    StationMetrics Tong, StationMetrics TongKyTruoc)
{
    public decimal? TangDoanhThu => ChainReport.Change(Tong.DoanhThuSac + Tong.DoanhThuDichVu, TongKyTruoc.DoanhThuSac + TongKyTruoc.DoanhThuDichVu);
    public decimal? TangKwh => ChainReport.Change(Tong.Kwh, TongKyTruoc.Kwh);
    public decimal? TangLaiLo => ChainReport.Change(Tong.LaiLo, TongKyTruoc.LaiLo);
}

/// <summary>Báo cáo hợp nhất cho chuỗi: so sánh trạm, gom theo tỉnh, so với kỳ liền trước, cảnh báo trạm cần chú ý.</summary>
public static class ChainReport
{
    public static readonly int[] KyThang = [1, 3, 6, 12];
    public const string ChuaRoTinh = "Chưa ghi tỉnh";
    public const decimal GiamDangChuY = -20m;
    public const decimal TyLeTichDiemThap = 10m;
    public const int PhienToiThieuDeXetTyLe = 20;
    public const decimal SaoThap = 3.5m;

    /// <summary>Kỳ báo cáo kết thúc ở tháng <paramref name="thang"/> (gồm cả tháng đó), dài <paramref name="soThang"/> tháng; kỳ trước liền kề cùng độ dài.</summary>
    public static (DateTime Tu, DateTime Den, DateTime TuKyTruoc) Period(DateTime thang, int soThang)
    {
        if (!KyThang.Contains(soThang)) soThang = 1;
        var den = new DateTime(thang.Year, thang.Month, 1).AddMonths(1);
        var tu = den.AddMonths(-soThang);
        return (tu, den, tu.AddMonths(-soThang));
    }

    /// <summary>% thay đổi so với kỳ trước; null khi kỳ trước bằng 0 / không có.</summary>
    public static decimal? Change(decimal now, decimal? before) =>
        before is null or 0 ? null : Math.Round((now - before.Value) / Math.Abs(before.Value) * 100, 1);

    /// <summary>
    /// Ghép số liệu: chia thu/chi chung đều cho các trạm qua <see cref="ProfitRules.ByStation"/> (cùng quy tắc sổ thu chi),
    /// sắp trạm theo doanh thu giảm dần, gom theo tỉnh, gắn cảnh báo.
    /// </summary>
    public static ChainReportResult Build(DateTime tu, DateTime den, DateTime tuKyTruoc,
        IReadOnlyList<StationMetrics> ky, IReadOnlyList<CashEntry> soKy,
        IReadOnlyList<StationMetrics> kyTruoc, IReadOnlyList<CashEntry> soKyTruoc)
    {
        ApplyCash(ky, soKy);
        ApplyCash(kyTruoc, soKyTruoc);
        var truoc = kyTruoc.ToDictionary(m => m.StationId);
        var rows = ky
            .Select(m => new ChainRow(m, truoc.GetValueOrDefault(m.StationId), Alerts(m, truoc.GetValueOrDefault(m.StationId))))
            .OrderByDescending(r => r.Ky.DoanhThuSac + r.Ky.DoanhThuDichVu).ThenBy(r => r.Ky.TenTram)
            .ToList();
        var groups = rows.GroupBy(r => string.IsNullOrWhiteSpace(r.Ky.TinhThanh) ? ChuaRoTinh : r.Ky.TinhThanh!)
            .Select(g => new ChainGroup(g.Key, Sum(g.Select(r => r.Ky), g.Key), Sum(g.Select(r => r.KyTruoc).OfType<StationMetrics>(), g.Key), g.Count()))
            .OrderByDescending(g => g.Tong.DoanhThuSac + g.Tong.DoanhThuDichVu)
            .ToList();
        return new ChainReportResult(tu, den, tuKyTruoc, rows, groups,
            Sum(ky, "Toàn chuỗi", soKy), Sum(kyTruoc, "Toàn chuỗi", soKyTruoc));
    }

    private static void ApplyCash(IReadOnlyList<StationMetrics> list, IReadOnlyList<CashEntry> entries)
    {
        var lines = ProfitRules.ByStation(list.ToDictionary(m => m.StationId, m => m.TenTram),
                new Dictionary<int, decimal>(), entries)
            .Where(l => l.StationId != null).ToDictionary(l => l.StationId!.Value);
        foreach (var m in list)
        {
            if (!lines.TryGetValue(m.StationId, out var l)) continue;
            m.ThuKhac = l.ThuKhac;
            m.Chi = l.Chi;
        }
    }

    /// <summary>Cộng số liệu nhiều trạm. Tổng toàn chuỗi lấy thu/chi đúng sổ (không cộng phần chia đều đã làm tròn).</summary>
    public static StationMetrics Sum(IEnumerable<StationMetrics> items, string ten, IReadOnlyList<CashEntry>? soThat = null)
    {
        var list = items.ToList();
        var reviews = list.Where(m => m.SaoTrungBinh != null && m.SoDanhGia > 0).ToList();
        var nReviews = reviews.Sum(m => m.SoDanhGia);
        return new StationMetrics
        {
            TenTram = ten,
            SoPhien = list.Sum(m => m.SoPhien),
            Kwh = list.Sum(m => m.Kwh),
            DoanhThuSac = list.Sum(m => m.DoanhThuSac),
            DoanhThuDichVu = list.Sum(m => m.DoanhThuDichVu),
            ThuKhac = soThat?.Where(e => e.Loai == CashKind.Thu).Sum(e => e.SoTien) ?? list.Sum(m => m.ThuKhac),
            Chi = soThat?.Where(e => e.Loai == CashKind.Chi).Sum(e => e.SoTien) ?? list.Sum(m => m.Chi),
            PhienTichDiem = list.Sum(m => m.PhienTichDiem),
            KhachTichDiem = list.Sum(m => m.KhachTichDiem),
            DiemCong = list.Sum(m => m.DiemCong),
            QuaDaDung = list.Sum(m => m.QuaDaDung),
            SuCoMoi = list.Sum(m => m.SuCoMoi),
            SuCoDangMo = list.Sum(m => m.SuCoDangMo),
            SoDanhGia = list.Sum(m => m.SoDanhGia),
            SaoTrungBinh = nReviews == 0 ? null : Math.Round(reviews.Sum(m => m.SaoTrungBinh!.Value * m.SoDanhGia) / nReviews, 1),
        };
    }

    /// <summary>Điều chủ chuỗi cần xem ở trạm này (ngắn, tiếng Việt đời thường).</summary>
    public static List<string> Alerts(StationMetrics m, StationMetrics? truoc)
    {
        var a = new List<string>();
        if (m.LaiLo < 0 && m.Chi > 0) a.Add("Đang lỗ");
        var tang = Change(m.DoanhThuSac + m.DoanhThuDichVu, truoc == null ? null : truoc.DoanhThuSac + truoc.DoanhThuDichVu);
        if (tang <= GiamDangChuY) a.Add($"Doanh thu giảm {Math.Abs(tang.Value):0.#}%");
        if (m.SoPhien == 0 && truoc?.SoPhien > 0) a.Add("Không có phiên sạc (chưa nhập Excel?)");
        if (m.SoPhien >= PhienToiThieuDeXetTyLe && m.TyLeTichDiem < TyLeTichDiemThap) a.Add($"Ít khách tích điểm ({m.TyLeTichDiem:0.#}%)");
        if (m.SuCoDangMo > 0) a.Add($"{m.SuCoDangMo} sự cố chưa xong");
        if (m.SoDanhGia >= 3 && m.SaoTrungBinh < SaoThap) a.Add($"Đánh giá thấp ({m.SaoTrungBinh:0.0}★)");
        return a;
    }

    public static string Ky(DateTime tu, DateTime den) =>
        den.AddMonths(-1) == tu ? $"tháng {tu:MM/yyyy}" : $"{tu:MM/yyyy} – {den.AddDays(-1):MM/yyyy}";

    public static byte[] ToExcel(ChainReportResult r, string? tenChuDauTu)
    {
        using var wb = new XLWorkbook();
        var head = XLColor.FromHtml("#E8F5EF");
        string[] cols = ["Trạm", "Tỉnh / thành", "Phiên sạc", "kWh", "Doanh thu sạc (đ)", "Dịch vụ (đ)", "Thu khác (đ)", "Chi (đ)", "Lãi / lỗ (đ)",
                         "So kỳ trước (%)", "Tỷ lệ tích điểm (%)", "Khách tích điểm", "Điểm cộng", "Quà đã dùng", "Sự cố mới", "Sự cố chưa xong", "Đánh giá (★)", "Cần chú ý"];

        void Title(IXLWorksheet ws, string t)
        {
            ws.Cell(1, 1).Value = t;
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(2, 1).Value = $"Kỳ: {Ky(r.Tu, r.Den)} · so với {Ky(r.TuKyTruoc, r.Tu)}" + (tenChuDauTu != null ? $" · {tenChuDauTu}" : "");
        }

        void Line(IXLWorksheet ws, int row, StationMetrics m, string? tinh, decimal? tang, string canhBao)
        {
            object?[] v = [m.TenTram, tinh, m.SoPhien, m.Kwh, m.DoanhThuSac, m.DoanhThuDichVu, m.ThuKhac, m.Chi, m.LaiLo,
                           tang, m.TyLeTichDiem, m.KhachTichDiem, m.DiemCong, m.QuaDaDung, m.SuCoMoi, m.SuCoDangMo, m.SaoTrungBinh, canhBao];
            for (var i = 0; i < v.Length; i++) ws.Cell(row, i + 1).Value = XLCellValue.FromObject(v[i]);
        }

        void Format(IXLWorksheet ws, int last)
        {
            ws.Range(4, 1, 4, cols.Length).Style.Font.Bold = true;
            ws.Range(4, 1, 4, cols.Length).Style.Fill.BackgroundColor = head;
            ws.Range(last, 1, last, cols.Length).Style.Font.Bold = true;
            ws.Range(5, 4, last, 4).Style.NumberFormat.Format = "#,##0.00";
            ws.Range(5, 5, last, 9).Style.NumberFormat.Format = "#,##0";
            ws.SheetView.FreezeRows(4);
            ws.Columns().AdjustToContents();
        }

        var s = wb.Worksheets.Add("Theo trạm");
        Title(s, "BÁO CÁO HỢP NHẤT CHUỖI TRẠM");
        for (var i = 0; i < cols.Length; i++) s.Cell(4, i + 1).Value = cols[i];
        var row = 5;
        foreach (var x in r.Rows) Line(s, row++, x.Ky, x.Ky.TinhThanh, x.TangDoanhThu, string.Join("; ", x.CanhBao));
        Line(s, row, r.Tong, null, r.TangDoanhThu, "");
        Format(s, row);

        var p = wb.Worksheets.Add("Theo tỉnh");
        Title(p, "BÁO CÁO HỢP NHẤT THEO TỈNH / THÀNH");
        for (var i = 0; i < cols.Length; i++) p.Cell(4, i + 1).Value = i == 0 ? "Tỉnh / thành" : i == 1 ? "Số trạm" : cols[i];
        row = 5;
        foreach (var g in r.TheoTinh)
        {
            Line(p, row, g.Tong, null, g.TangDoanhThu, "");
            p.Cell(row, 1).Value = g.TinhThanh;
            p.Cell(row, 2).Value = g.SoTram;
            row++;
        }
        Line(p, row, r.Tong, null, r.TangDoanhThu, "");
        p.Cell(row, 2).Value = r.Rows.Count;
        Format(p, row);
        p.Column(18).Delete();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
