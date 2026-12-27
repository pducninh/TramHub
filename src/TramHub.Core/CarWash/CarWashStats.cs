using ClosedXML.Excel;

namespace TramHub.Core.CarWash;

/// <summary>Dữ liệu gọn của 1 lượt rửa dùng cho thống kê (không phụ thuộc EF Core).</summary>
public sealed record CarWashStatRow(
    DateTime TaoLuc,
    string MaLuot,
    CarWashSessionStatus TrangThai,
    CarWashPaymentMethod HinhThucThanhToan,
    decimal SoTien,
    int SoDiem,
    long? LedgerId,
    int ThoiLuongGiay,
    int BayId,
    string TenKhoang,
    string TenTram,
    string TenGoi,
    string? KhachHoacNguoiBat,
    string? LyDoLoi,
    decimal DienDuKienKwh = 0m,
    decimal ChiPhiDienVnd = 0m,
    decimal ChiPhiVatTuVnd = 0m,
    int? CustomerId = null,
    string? CustomerPhone = null,
    string? CustomerName = null,
    string? BienSo = null,
    string? TenKhuyenMai = null,
    decimal SoTienGiam = 0m)
{
    public decimal TongChiPhiVnd => ChiPhiDienVnd + ChiPhiVatTuVnd;
}

public sealed record CarWashDayStat(
    DateTime Ngay,
    int SoLuot,
    decimal DoanhThu,
    int SoDiem,
    int SoLoi,
    decimal DienKwh,
    decimal ChiPhi,
    decimal LoiNhuanGop);

public sealed record CarWashPaymentStat(
    CarWashPaymentMethod HinhThuc,
    string Nhan,
    int SoLuot,
    decimal DoanhThu,
    int SoDiem,
    decimal ChiPhi,
    decimal LoiNhuanGop,
    double TyTrongPhanTram);

public sealed record CarWashBayStat(
    int BayId,
    string TenKhoang,
    string TenTram,
    int SoLuotThanhCong,
    decimal DoanhThu,
    int SoDiem,
    decimal DienKwh,
    decimal ChiPhi,
    decimal LoiNhuanGop,
    int SoLoi,
    double TyLeThanhCongPhanTram);

public sealed record CarWashPackageStat(
    string TenGoi,
    int SoLuot,
    decimal DoanhThu,
    int SoDiem,
    decimal DienKwh,
    decimal ChiPhi,
    decimal LoiNhuanGop,
    double TyTrongPhanTram);

public sealed record CarWashTopCustomerStat(
    int CustomerId,
    string SoDienThoai,
    string? HoTen,
    string? BienSo,
    int SoLuot,
    int SoLuotMienPhi,
    decimal TongTienChi,
    int TongDiemDung,
    DateTime LanCuoiLuc);

public sealed record CarWashPromoStat(
    string TenKhuyenMai,
    int SoLuotApDung,
    decimal TongTienGiam,
    decimal TongChiPhiVon);

public sealed class CarWashStatsReport
{
    public DateTime TuNgay { get; init; }
    public DateTime DenNgay { get; init; }

    /// <summary>Tổng lượt chạy thành công có thu phí / trừ điểm / khuyến mãi (không tính bật thử).</summary>
    public int TongLuotKhach { get; init; }

    /// <summary>Tổng lượt bật thử của nhân viên / chủ trạm.</summary>
    public int TongLuotBatThu { get; init; }

    public int TongThoiLuongGiay { get; init; }
    public decimal TongDoanhThu { get; init; }
    public decimal DoanhThuTienMat { get; init; }
    public decimal DoanhThuVietQr { get; init; }

    /// <summary>Khách trả bằng tiền đã nạp trước (doanh thu tính lúc rửa, không tính lúc nạp).</summary>
    public decimal DoanhThuViTien { get; init; }
    public int TongDiemDaTru { get; init; }

    /// <summary>Tổng số tiền đã giảm qua các chương trình khuyến mãi trên lượt chạy thành công.</summary>
    public decimal TongTienGiamKhuyenMai { get; init; }

    /// <summary>Chi phí & lợi nhuận gộp ước tính (chỉ tính trên các lượt máy thực sự chạy thành công / đang chạy).</summary>
    public decimal TongDienKwh { get; init; }
    public decimal TongChiPhiDien { get; init; }
    public decimal TongChiPhiVatTu { get; init; }
    public decimal TongChiPhi => TongChiPhiDien + TongChiPhiVatTu;

    /// <summary>Phần chi phí thực (điện + vật tư) phát sinh từ các lượt khách đổi 100% điểm hoặc miễn phí khuyến mãi.</summary>
    public decimal ChiPhiLuotDoiDiem { get; init; }

    /// <summary>Lợi nhuận gộp ước tính = Tổng doanh thu tiền thực thu − Tổng chi phí trực tiếp.</summary>
    public decimal LoiNhuanGop => TongDoanhThu - TongChiPhi;

    public double BienLoiNhuanPhanTram =>
        TongDoanhThu <= 0 ? 0d : Math.Round((double)(100m * LoiNhuanGop / TongDoanhThu), 1);

    public int SoLuotLoiHoacQuaHan { get; init; }
    public double TyLeLoiPhanTram { get; init; }

    public List<CarWashDayStat> TheoNgay { get; init; } = new();
    public List<CarWashPaymentStat> TheoHinhThuc { get; init; } = new();
    public List<CarWashBayStat> TheoKhoang { get; init; } = new();
    public List<CarWashPackageStat> TheoGoi { get; init; } = new();
    public List<CarWashTopCustomerStat> TopKhachHang { get; init; } = new();
    public List<CarWashPromoStat> TheoKhuyenMai { get; init; } = new();
}

/// <summary>Tổng hợp thống kê doanh thu, chi phí, lợi nhuận, Top 10 khách hàng, khuyến mãi và xuất Excel.</summary>
public static class CarWashStats
{
    private static bool IsSuccess(CarWashSessionStatus s) =>
        s is CarWashSessionStatus.HoanThanh or CarWashSessionStatus.DangRua;

    private static bool IsFault(CarWashSessionStatus s) =>
        s is CarWashSessionStatus.ThatBai or CarWashSessionStatus.QuaHan;

    public static CarWashStatsReport Build(IEnumerable<CarWashStatRow> rows, DateTime tuNgay, DateTime denNgay)
    {
        var from = tuNgay.Date;
        var to = denNgay.Date < from ? from : denNgay.Date;
        var list = rows.Where(r => r.TaoLuc.Date >= from && r.TaoLuc.Date <= to).ToList();

        var okAll = list.Where(r => IsSuccess(r.TrangThai)).ToList();
        var okCustomer = okAll.Where(r => r.HinhThucThanhToan != CarWashPaymentMethod.BatThu).ToList();
        var okTest = okAll.Count - okCustomer.Count;
        var faults = list.Where(r => IsFault(r.TrangThai)).ToList();

        var tongDoanhThu = okCustomer.Sum(r => r.SoTien);
        var doanhThuTienMat = okCustomer
            .Where(r => r.HinhThucThanhToan is CarWashPaymentMethod.TienMat or CarWashPaymentMethod.HonHopTienMat)
            .Sum(r => r.SoTien);
        var doanhThuQr = okCustomer
            .Where(r => r.HinhThucThanhToan is CarWashPaymentMethod.ChuyenKhoanQr or CarWashPaymentMethod.HonHopQr)
            .Sum(r => r.SoTien);
        var tongDiem = list.Where(r => r.LedgerId != null).Sum(r => r.SoDiem);
        var tongGiay = okAll.Sum(r => r.ThoiLuongGiay);
        var tongTienGiam = okCustomer.Sum(r => r.SoTienGiam);

        var tongDienKwh = okAll.Sum(r => r.DienDuKienKwh);
        var tongChiPhiDien = okAll.Sum(r => r.ChiPhiDienVnd);
        var tongChiPhiVatTu = okAll.Sum(r => r.ChiPhiVatTuVnd);
        var chiPhiDoiDiem = okCustomer
            .Where(r => r.HinhThucThanhToan is CarWashPaymentMethod.Diem or CarWashPaymentMethod.KhuyenMaiMienPhi)
            .Sum(r => r.TongChiPhiVnd);

        var attempts = okAll.Count + faults.Count;
        var tyLeLoi = attempts == 0 ? 0d : Math.Round(100.0 * faults.Count / attempts, 1);

        var totalDays = (int)(to - from).TotalDays + 1;
        var byDay = list.GroupBy(r => r.TaoLuc.Date).ToDictionary(g => g.Key, g => g.ToList());
        var theoNgay = new List<CarWashDayStat>(totalDays);
        for (var i = 0; i < totalDays; i++)
        {
            var d = from.AddDays(i);
            if (byDay.TryGetValue(d, out var dayRows))
            {
                var dayOkAll = dayRows.Where(r => IsSuccess(r.TrangThai)).ToList();
                var dayOkCust = dayOkAll.Where(r => r.HinhThucThanhToan != CarWashPaymentMethod.BatThu).ToList();
                var dayRev = dayOkCust.Sum(x => x.SoTien);
                var dayCost = dayOkAll.Sum(x => x.TongChiPhiVnd);
                var dayKwh = dayOkAll.Sum(x => x.DienDuKienKwh);
                var dayPts = dayRows.Where(r => r.LedgerId != null).Sum(r => r.SoDiem);
                var dayFault = dayRows.Count(r => IsFault(r.TrangThai));
                theoNgay.Add(new CarWashDayStat(d, dayOkCust.Count, dayRev, dayPts, dayFault, dayKwh, dayCost, dayRev - dayCost));
            }
            else
            {
                theoNgay.Add(new CarWashDayStat(d, 0, 0, 0, 0, 0, 0, 0));
            }
        }

        var theoHinhThuc = okAll
            .GroupBy(r => r.HinhThucThanhToan)
            .Select(g =>
            {
                var rev = g.Sum(x => x.SoTien);
                var cost = g.Sum(x => x.TongChiPhiVnd);
                return new CarWashPaymentStat(
                    g.Key,
                    CarWashRules.PaymentMethodLabel(g.Key),
                    g.Count(),
                    rev,
                    g.Where(x => x.LedgerId != null).Sum(x => x.SoDiem),
                    cost,
                    rev - cost,
                    okAll.Count == 0 ? 0d : Math.Round(100.0 * g.Count() / okAll.Count, 1));
            })
            .OrderByDescending(x => x.SoLuot)
            .ThenByDescending(x => x.DoanhThu)
            .ToList();

        var theoKhoang = list
            .Where(r => IsSuccess(r.TrangThai) || IsFault(r.TrangThai))
            .GroupBy(r => new { r.BayId, r.TenKhoang, r.TenTram })
            .Select(g =>
            {
                var okAny = g.Where(x => IsSuccess(x.TrangThai)).ToList();
                var ok = okAny.Where(x => x.HinhThucThanhToan != CarWashPaymentMethod.BatThu).ToList();
                var err = g.Count(x => IsFault(x.TrangThai));
                var total = okAny.Count + err;
                var rate = total == 0 ? 100d : Math.Round(100.0 * okAny.Count / total, 1);
                var rev = ok.Sum(x => x.SoTien);
                var cost = okAny.Sum(x => x.TongChiPhiVnd);
                return new CarWashBayStat(
                    g.Key.BayId, g.Key.TenKhoang, g.Key.TenTram,
                    ok.Count, rev,
                    g.Where(x => x.LedgerId != null).Sum(x => x.SoDiem),
                    okAny.Sum(x => x.DienDuKienKwh), cost, rev - cost, err, rate);
            })
            .OrderByDescending(x => x.LoiNhuanGop)
            .ThenByDescending(x => x.DoanhThu)
            .ToList();

        var theoGoi = okCustomer
            .GroupBy(r => r.TenGoi)
            .Select(g =>
            {
                var rev = g.Sum(x => x.SoTien);
                var cost = g.Sum(x => x.TongChiPhiVnd);
                return new CarWashPackageStat(
                    g.Key, g.Count(), rev,
                    g.Where(x => x.LedgerId != null).Sum(x => x.SoDiem),
                    g.Sum(x => x.DienDuKienKwh), cost, rev - cost,
                    okCustomer.Count == 0 ? 0d : Math.Round(100.0 * g.Count() / okCustomer.Count, 1));
            })
            .OrderByDescending(x => x.SoLuot)
            .ThenByDescending(x => x.DoanhThu)
            .ToList();

        // Top 10 khách hàng rửa xe thường xuyên nhất
        var topKhach = okCustomer
            .Where(r => r.CustomerId != null)
            .GroupBy(r => r.CustomerId!.Value)
            .Select(g =>
            {
                var latest = g.OrderByDescending(x => x.TaoLuc).First();
                return new CarWashTopCustomerStat(
                    g.Key,
                    latest.CustomerPhone ?? "—",
                    latest.CustomerName,
                    latest.BienSo,
                    g.Count(),
                    g.Count(x => x.HinhThucThanhToan == CarWashPaymentMethod.KhuyenMaiMienPhi),
                    g.Sum(x => x.SoTien),
                    g.Where(x => x.LedgerId != null).Sum(x => x.SoDiem),
                    latest.TaoLuc);
            })
            .OrderByDescending(x => x.SoLuot)
            .ThenByDescending(x => x.TongTienChi)
            .ThenByDescending(x => x.TongDiemDung)
            .Take(10)
            .ToList();

        // Thống kê theo chương trình khuyến mãi
        var theoKhuyenMai = okCustomer
            .Where(r => !string.IsNullOrWhiteSpace(r.TenKhuyenMai))
            .GroupBy(r => r.TenKhuyenMai!)
            .Select(g => new CarWashPromoStat(
                g.Key,
                g.Count(),
                g.Sum(x => x.SoTienGiam),
                g.Sum(x => x.TongChiPhiVnd)))
            .OrderByDescending(x => x.SoLuotApDung)
            .ThenByDescending(x => x.TongTienGiam)
            .ToList();

        return new CarWashStatsReport
        {
            TuNgay = from,
            DenNgay = to,
            TongLuotKhach = okCustomer.Count,
            TongLuotBatThu = okTest,
            TongThoiLuongGiay = tongGiay,
            TongDoanhThu = tongDoanhThu,
            DoanhThuTienMat = doanhThuTienMat,
            DoanhThuViTien = okCustomer.Where(r => r.HinhThucThanhToan == CarWashPaymentMethod.ViTien).Sum(r => r.SoTien),
            DoanhThuVietQr = doanhThuQr,
            TongDiemDaTru = tongDiem,
            TongTienGiamKhuyenMai = tongTienGiam,
            TongDienKwh = tongDienKwh,
            TongChiPhiDien = tongChiPhiDien,
            TongChiPhiVatTu = tongChiPhiVatTu,
            ChiPhiLuotDoiDiem = chiPhiDoiDiem,
            SoLuotLoiHoacQuaHan = faults.Count,
            TyLeLoiPhanTram = tyLeLoi,
            TheoNgay = theoNgay,
            TheoHinhThuc = theoHinhThuc,
            TheoKhoang = theoKhoang,
            TheoGoi = theoGoi,
            TopKhachHang = topKhach,
            TheoKhuyenMai = theoKhuyenMai,
        };
    }

    public static string FormatTotalRunTime(int seconds)
    {
        if (seconds <= 0) return "0 phút";
        var hours = seconds / 3600;
        var mins = (seconds % 3600) / 60;
        if (hours == 0) return CarWashRules.FormatDuration(seconds);
        return mins == 0 ? $"{hours} giờ" : $"{hours} giờ {mins} phút";
    }

    /// <summary>Xuất file Excel (.xlsx) gồm 4 sheet: Tổng quan, Khoang & Gói, Top 10 Khách & KM, Chi tiết lượt rửa.</summary>
    public static byte[] ExportExcel(CarWashStatsReport report, IReadOnlyList<CarWashStatRow> rows, string? tenTram = null)
    {
        using var wb = new XLWorkbook();

        // Sheet 1: Tổng quan & theo ngày
        var ws1 = wb.Worksheets.Add("Tổng quan");
        ws1.Cell(1, 1).Value = "BÁO CÁO DOANH THU & LỢI NHUẬN RỬA XE TỰ ĐỘNG";
        ws1.Cell(1, 1).Style.Font.Bold = true;
        ws1.Cell(1, 1).Style.Font.FontSize = 14;
        ws1.Cell(2, 1).Value = $"Kỳ báo cáo: {report.TuNgay:dd/MM/yyyy} – {report.DenNgay:dd/MM/yyyy}" +
                               (string.IsNullOrEmpty(tenTram) ? " (Tất cả trạm)" : $" · Trạm: {tenTram}");

        var kpis = new (string Label, object Val, bool Bold, string? Fmt)[]
        {
            ("Tổng lượt khách hoàn thành", report.TongLuotKhach, true, "#,##0"),
            ("Tổng lượt bật thử", report.TongLuotBatThu, false, "#,##0"),
            ("Tổng doanh thu tiền (VNĐ)", report.TongDoanhThu, true, "#,##0"),
            ("  - Tiền mặt (VNĐ)", report.DoanhThuTienMat, false, "#,##0"),
            ("  - Ví tiền nạp trước (VNĐ)", report.DoanhThuViTien, false, "#,##0"),
            ("  - Chuyển khoản VietQR (VNĐ)", report.DoanhThuVietQr, false, "#,##0"),
            ("Tổng giảm giá khuyến mãi (VNĐ)", report.TongTienGiamKhuyenMai, false, "#,##0"),
            ("Tổng điện dự kiến tiêu thụ (kWh)", report.TongDienKwh, false, "#,##0.##"),
            ("Tổng chi phí ước tính (VNĐ)", report.TongChiPhi, true, "#,##0"),
            ("  - Chi phí điện (VNĐ)", report.TongChiPhiDien, false, "#,##0"),
            ("  - Chi phí nước & hóa chất (VNĐ)", report.TongChiPhiVatTu, false, "#,##0"),
            ("  - Trong đó chi phí lượt đổi điểm / miễn phí (VNĐ)", report.ChiPhiLuotDoiDiem, false, "#,##0"),
            ("Lợi nhuận gộp ước tính (VNĐ)", report.LoiNhuanGop, true, "#,##0"),
            ("Biên lợi nhuận gộp (%)", report.BienLoiNhuanPhanTram, false, "0.0"),
            ("Tổng điểm đã trừ", report.TongDiemDaTru, false, "#,##0"),
            ("Tổng thời lượng máy chạy", FormatTotalRunTime(report.TongThoiLuongGiay), false, null),
            ("Số lượt lỗi / quá hạn", report.SoLuotLoiHoacQuaHan, false, "#,##0"),
            ("Tỷ lệ lỗi (%)", report.TyLeLoiPhanTram, false, "0.0"),
        };
        for (var i = 0; i < kpis.Length; i++)
        {
            ws1.Cell(4 + i, 1).Value = kpis[i].Label;
            ws1.Cell(4 + i, 1).Style.Font.Bold = kpis[i].Bold;
            ws1.Cell(4 + i, 2).Value = XLCellValue.FromObject(kpis[i].Val);
            ws1.Cell(4 + i, 2).Style.Font.Bold = kpis[i].Bold;
            if (kpis[i].Fmt != null) ws1.Cell(4 + i, 2).Style.NumberFormat.Format = kpis[i].Fmt!;
        }

        var dayHeader = 4 + kpis.Length + 2;
        string[] h1 = ["Ngày", "Số lượt khách", "Doanh thu (VNĐ)", "Điện (kWh)", "Chi phí (VNĐ)", "Lợi nhuận gộp (VNĐ)", "Điểm đã trừ", "Lỗi / Quá hạn"];
        for (var c = 0; c < h1.Length; c++)
        {
            var cell = ws1.Cell(dayHeader, c + 1);
            cell.Value = h1[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
        }
        for (var i = 0; i < report.TheoNgay.Count; i++)
        {
            var d = report.TheoNgay[i];
            var r = dayHeader + 1 + i;
            ws1.Cell(r, 1).Value = d.Ngay.ToString("dd/MM/yyyy");
            ws1.Cell(r, 2).Value = d.SoLuot;
            ws1.Cell(r, 3).Value = d.DoanhThu;
            ws1.Cell(r, 3).Style.NumberFormat.Format = "#,##0";
            ws1.Cell(r, 4).Value = d.DienKwh;
            ws1.Cell(r, 4).Style.NumberFormat.Format = "#,##0.##";
            ws1.Cell(r, 5).Value = d.ChiPhi;
            ws1.Cell(r, 5).Style.NumberFormat.Format = "#,##0";
            ws1.Cell(r, 6).Value = d.LoiNhuanGop;
            ws1.Cell(r, 6).Style.NumberFormat.Format = "#,##0";
            ws1.Cell(r, 7).Value = d.SoDiem;
            ws1.Cell(r, 8).Value = d.SoLoi;
        }
        ws1.Columns().AdjustToContents();

        // Sheet 2: Theo khoang & gói
        var ws2 = wb.Worksheets.Add("Khoang & Gói");
        ws2.Cell(1, 1).Value = "THEO KHOANG RỬA";
        ws2.Cell(1, 1).Style.Font.Bold = true;
        string[] hBay = ["Khoang", "Trạm", "Lượt khách", "Doanh thu (VNĐ)", "Điện (kWh)", "Chi phí (VNĐ)", "Lợi nhuận gộp (VNĐ)", "Điểm đã trừ", "Lỗi", "Ổn định (%)"];
        for (var c = 0; c < hBay.Length; c++)
        {
            ws2.Cell(2, c + 1).Value = hBay[c];
            ws2.Cell(2, c + 1).Style.Font.Bold = true;
            ws2.Cell(2, c + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }
        var rowIdx = 3;
        foreach (var b in report.TheoKhoang)
        {
            ws2.Cell(rowIdx, 1).Value = b.TenKhoang;
            ws2.Cell(rowIdx, 2).Value = b.TenTram;
            ws2.Cell(rowIdx, 3).Value = b.SoLuotThanhCong;
            ws2.Cell(rowIdx, 4).Value = b.DoanhThu;
            ws2.Cell(rowIdx, 4).Style.NumberFormat.Format = "#,##0";
            ws2.Cell(rowIdx, 5).Value = b.DienKwh;
            ws2.Cell(rowIdx, 5).Style.NumberFormat.Format = "#,##0.##";
            ws2.Cell(rowIdx, 6).Value = b.ChiPhi;
            ws2.Cell(rowIdx, 6).Style.NumberFormat.Format = "#,##0";
            ws2.Cell(rowIdx, 7).Value = b.LoiNhuanGop;
            ws2.Cell(rowIdx, 7).Style.NumberFormat.Format = "#,##0";
            ws2.Cell(rowIdx, 8).Value = b.SoDiem;
            ws2.Cell(rowIdx, 9).Value = b.SoLoi;
            ws2.Cell(rowIdx, 10).Value = b.TyLeThanhCongPhanTram;
            rowIdx++;
        }

        rowIdx += 1;
        ws2.Cell(rowIdx, 1).Value = "THEO GÓI RỬA";
        ws2.Cell(rowIdx, 1).Style.Font.Bold = true;
        rowIdx++;
        string[] hPkg = ["Tên gói", "Số lượt", "Tỷ trọng (%)", "Doanh thu (VNĐ)", "Điện (kWh)", "Chi phí (VNĐ)", "Lợi nhuận gộp (VNĐ)", "Điểm đã trừ"];
        for (var c = 0; c < hPkg.Length; c++)
        {
            ws2.Cell(rowIdx, c + 1).Value = hPkg[c];
            ws2.Cell(rowIdx, c + 1).Style.Font.Bold = true;
            ws2.Cell(rowIdx, c + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }
        rowIdx++;
        foreach (var p in report.TheoGoi)
        {
            ws2.Cell(rowIdx, 1).Value = p.TenGoi;
            ws2.Cell(rowIdx, 2).Value = p.SoLuot;
            ws2.Cell(rowIdx, 3).Value = p.TyTrongPhanTram;
            ws2.Cell(rowIdx, 4).Value = p.DoanhThu;
            ws2.Cell(rowIdx, 4).Style.NumberFormat.Format = "#,##0";
            ws2.Cell(rowIdx, 5).Value = p.DienKwh;
            ws2.Cell(rowIdx, 5).Style.NumberFormat.Format = "#,##0.##";
            ws2.Cell(rowIdx, 6).Value = p.ChiPhi;
            ws2.Cell(rowIdx, 6).Style.NumberFormat.Format = "#,##0";
            ws2.Cell(rowIdx, 7).Value = p.LoiNhuanGop;
            ws2.Cell(rowIdx, 7).Style.NumberFormat.Format = "#,##0";
            ws2.Cell(rowIdx, 8).Value = p.SoDiem;
            rowIdx++;
        }
        ws2.Columns().AdjustToContents();

        // Sheet 3: Top 10 Khách hàng & Khuyến mãi
        var wsTop = wb.Worksheets.Add("Top 10 & Khuyến mãi");
        wsTop.Cell(1, 1).Value = "TOP 10 KHÁCH HÀNG RỬA XE THƯỜNG XUYÊN";
        wsTop.Cell(1, 1).Style.Font.Bold = true;
        string[] hTop = ["Hạng", "SĐT", "Họ tên", "Biển số", "Số lượt", "Lượt miễn phí", "Tổng tiền chi (VNĐ)", "Tổng điểm dùng", "Lần gần nhất"];
        for (var c = 0; c < hTop.Length; c++)
        {
            wsTop.Cell(2, c + 1).Value = hTop[c];
            wsTop.Cell(2, c + 1).Style.Font.Bold = true;
            wsTop.Cell(2, c + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }
        var tr = 3;
        for (var i = 0; i < report.TopKhachHang.Count; i++)
        {
            var k = report.TopKhachHang[i];
            wsTop.Cell(tr, 1).Value = i + 1;
            wsTop.Cell(tr, 2).Value = k.SoDienThoai;
            wsTop.Cell(tr, 3).Value = k.HoTen ?? "";
            wsTop.Cell(tr, 4).Value = k.BienSo ?? "";
            wsTop.Cell(tr, 5).Value = k.SoLuot;
            wsTop.Cell(tr, 6).Value = k.SoLuotMienPhi;
            wsTop.Cell(tr, 7).Value = k.TongTienChi;
            wsTop.Cell(tr, 7).Style.NumberFormat.Format = "#,##0";
            wsTop.Cell(tr, 8).Value = k.TongDiemDung;
            wsTop.Cell(tr, 9).Value = k.LanCuoiLuc.ToString("dd/MM/yyyy HH:mm");
            tr++;
        }

        tr += 1;
        wsTop.Cell(tr, 1).Value = "HIỆU QUẢ CHƯƠNG TRÌNH KHUYẾN MÃI";
        wsTop.Cell(tr, 1).Style.Font.Bold = true;
        tr++;
        string[] hPromo = ["Chương trình khuyến mãi", "Số lượt áp dụng", "Tổng tiền giảm (VNĐ)", "Tổng chi phí vốn (VNĐ)"];
        for (var c = 0; c < hPromo.Length; c++)
        {
            wsTop.Cell(tr, c + 1).Value = hPromo[c];
            wsTop.Cell(tr, c + 1).Style.Font.Bold = true;
            wsTop.Cell(tr, c + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }
        tr++;
        foreach (var pm in report.TheoKhuyenMai)
        {
            wsTop.Cell(tr, 1).Value = pm.TenKhuyenMai;
            wsTop.Cell(tr, 2).Value = pm.SoLuotApDung;
            wsTop.Cell(tr, 3).Value = pm.TongTienGiam;
            wsTop.Cell(tr, 3).Style.NumberFormat.Format = "#,##0";
            wsTop.Cell(tr, 4).Value = pm.TongChiPhiVon;
            wsTop.Cell(tr, 4).Style.NumberFormat.Format = "#,##0";
            tr++;
        }
        wsTop.Columns().AdjustToContents();

        // Sheet 4: Chi tiết lượt rửa
        var ws3 = wb.Worksheets.Add("Chi tiết");
        string[] hDet = ["Thời gian", "Mã lượt", "Trạm", "Khoang", "Gói rửa", "Khuyến mãi", "Giảm giá (VNĐ)", "Thanh toán", "Tiền thu (VNĐ)", "Điện (kWh)", "Chi phí điện", "Nước/Hóa chất", "Lợi nhuận gộp", "Điểm đã trừ", "Trạng thái", "Khách / Người bật", "Ghi chú lỗi"];
        for (var c = 0; c < hDet.Length; c++)
        {
            ws3.Cell(1, c + 1).Value = hDet[c];
            ws3.Cell(1, c + 1).Style.Font.Bold = true;
            ws3.Cell(1, c + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }
        for (var i = 0; i < rows.Count; i++)
        {
            var x = rows[i];
            var r = i + 2;
            var ran = IsSuccess(x.TrangThai);
            var rev = ran ? x.SoTien : 0m;
            var eCost = ran ? x.ChiPhiDienVnd : 0m;
            var mCost = ran ? x.ChiPhiVatTuVnd : 0m;
            ws3.Cell(r, 1).Value = x.TaoLuc.ToString("dd/MM/yyyy HH:mm:ss");
            ws3.Cell(r, 2).Value = x.MaLuot;
            ws3.Cell(r, 3).Value = x.TenTram;
            ws3.Cell(r, 4).Value = x.TenKhoang;
            ws3.Cell(r, 5).Value = x.TenGoi;
            ws3.Cell(r, 6).Value = x.TenKhuyenMai ?? "";
            ws3.Cell(r, 7).Value = ran ? x.SoTienGiam : 0m;
            ws3.Cell(r, 7).Style.NumberFormat.Format = "#,##0";
            ws3.Cell(r, 8).Value = CarWashRules.PaymentMethodLabel(x.HinhThucThanhToan);
            ws3.Cell(r, 9).Value = rev;
            ws3.Cell(r, 9).Style.NumberFormat.Format = "#,##0";
            ws3.Cell(r, 10).Value = ran ? x.DienDuKienKwh : 0m;
            ws3.Cell(r, 10).Style.NumberFormat.Format = "#,##0.##";
            ws3.Cell(r, 11).Value = eCost;
            ws3.Cell(r, 11).Style.NumberFormat.Format = "#,##0";
            ws3.Cell(r, 12).Value = mCost;
            ws3.Cell(r, 12).Style.NumberFormat.Format = "#,##0";
            ws3.Cell(r, 13).Value = rev - (eCost + mCost);
            ws3.Cell(r, 13).Style.NumberFormat.Format = "#,##0";
            ws3.Cell(r, 14).Value = x.LedgerId != null ? x.SoDiem : 0;
            ws3.Cell(r, 15).Value = CarWashRules.StatusLabel(x.TrangThai);
            ws3.Cell(r, 16).Value = x.KhachHoacNguoiBat ?? "";
            ws3.Cell(r, 17).Value = x.LyDoLoi ?? "";
        }
        ws3.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
