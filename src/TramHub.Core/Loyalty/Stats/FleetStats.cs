using ClosedXML.Excel;
using TramHub.Core.Shared.Fleet;

namespace TramHub.Core.Loyalty;

/// <summary>Doanh nghiệp (đã nạp biển số) dùng cho thống kê.</summary>
public sealed record FleetCompanyInfo(int Id, string Ten, decimal HeSoDiem, bool DangHoatDong, IReadOnlyList<string> BienSo, int SoTaiXe);

public sealed record FleetCompanyStat(
    int Id,
    string Ten,
    decimal HeSoDiem,
    bool DangHoatDong,
    int XeDangKy,
    int TaiXeDangKy,
    int XeHoatDong,
    int Phien,
    decimal Kwh,
    decimal TongTien,
    string? GioHaySac,
    double TyTrongKwhPhanTram)
{
    public double PhienMoiXe => XeHoatDong == 0 ? 0 : Math.Round((double)Phien / XeHoatDong, 1);
}

public sealed record FleetIdleVehicle(string BienSo, int CompanyId, string TenDoanhNghiep, DateTime? LanCuoi, int? SoNgay);

public sealed record FleetCandidate(string? BienSo, int CustomerId, string SoDienThoai, string? HoTen, int SoPhien, decimal Kwh, DateTime LanCuoi, string? GioHaySac);

public sealed class FleetStatsReport
{
    public int SoDoanhNghiep { get; init; }
    public int SoXeDangKy { get; init; }
    public int SoTaiXeDangKy { get; init; }
    public int SoXeHoatDong { get; init; }
    public int Phien { get; init; }
    public decimal Kwh { get; init; }
    public decimal TongTien { get; init; }

    public int TongPhienTram { get; init; }
    public decimal TongKwhTram { get; init; }
    public decimal TongTienTram { get; init; }
    public double TyTrongPhienPhanTram => TongPhienTram == 0 ? 0 : Math.Round(100d * Phien / TongPhienTram, 1);
    public double TyTrongKwhPhanTram => TongKwhTram == 0 ? 0 : Math.Round((double)(100m * Kwh / TongKwhTram), 1);
    public double TyTrongTienPhanTram => TongTienTram == 0 ? 0 : Math.Round((double)(100m * TongTien / TongTienTram), 1);

    public List<FleetCompanyStat> TheoDoanhNghiep { get; init; } = new();
    public int[] PhienTheoGioDoanhNghiep { get; init; } = new int[24];
    public int[] PhienTheoGioKhachLe { get; init; } = new int[24];
    public List<FleetIdleVehicle> XeVangLau { get; init; } = new();
    public List<FleetCandidate> GoiY { get; init; } = new();
    public int NguongGoiY { get; init; }
    public List<InsightNote> NhanXet { get; init; } = new();
}

/// <summary>
/// Thống kê khách doanh nghiệp. Lượt sạc thuộc doanh nghiệp khi phiếu đã xác minh có biển số thuộc doanh nghiệp
/// hoặc SĐT khách nằm trong danh sách tài xế. Tính theo danh sách HIỆN TẠI (thêm doanh nghiệp sau vẫn thấy lịch sử).
/// Chỉ đo được lượt sạc có gửi phiếu tích điểm — Excel V-Green không có biển số.
/// </summary>
public static class FleetStats
{
    public static FleetStatsReport Build(
        DateTime tuNgay,
        DateTime denNgay,
        IReadOnlyList<FleetCompanyInfo> companies,
        FleetIndex index,
        IReadOnlyList<LoyaltyClaimRow> claimsTrongKy,
        int tongPhienTram,
        decimal tongKwhTram,
        decimal tongTienTram,
        IReadOnlyDictionary<string, DateTime> lanCuoiTheoBienSo)
    {
        var from = tuNgay.Date;
        var to = denNgay.Date < from ? from : denNgay.Date;
        var days = (int)(to - from).TotalDays + 1;
        var claims = claimsTrongKy.Where(c => c.Ngay.Date >= from && c.Ngay.Date <= to).ToList();

        var tagged = claims.Select(c => (Row: c, CompanyId: index.Resolve(c.BienSo, c.SoDienThoai))).ToList();
        var fleetRows = tagged.Where(x => x.CompanyId != null).ToList();
        var others = tagged.Where(x => x.CompanyId == null).Select(x => x.Row).ToList();

        static string VehicleKey(LoyaltyClaimRow r) => r.BienSo ?? $"kh:{r.CustomerId}";

        var gioDn = new int[24];
        var gioLe = new int[24];
        foreach (var x in fleetRows) gioDn[x.Row.BatDau.Hour]++;
        foreach (var r in others) gioLe[r.BatDau.Hour]++;

        var fleetKwh = fleetRows.Sum(x => x.Row.Kwh);
        var byCompany = fleetRows.GroupBy(x => x.CompanyId!.Value).ToDictionary(g => g.Key, g => g.Select(x => x.Row).ToList());
        var theoDn = companies.Select(c =>
            {
                var rows = byCompany.GetValueOrDefault(c.Id) ?? [];
                var kwh = rows.Sum(r => r.Kwh);
                return new FleetCompanyStat(
                    c.Id, c.Ten, c.HeSoDiem, c.DangHoatDong,
                    c.BienSo.Count, c.SoTaiXe,
                    rows.Select(VehicleKey).Distinct().Count(),
                    rows.Count, kwh, rows.Sum(r => r.TongTien),
                    PeakHours(rows.Select(r => r.BatDau.Hour)),
                    tongKwhTram == 0 ? 0 : Math.Round((double)(100m * kwh / tongKwhTram), 1));
            })
            .OrderByDescending(x => x.Kwh).ThenBy(x => x.Ten)
            .ToList();

        var idle = new List<FleetIdleVehicle>();
        foreach (var c in companies.Where(c => c.DangHoatDong))
            foreach (var plate in c.BienSo)
            {
                if (lanCuoiTheoBienSo.TryGetValue(plate, out var last))
                {
                    var gap = (int)(to - last.Date).TotalDays;
                    if (gap >= FleetRules.SoNgayVangCanhBao) idle.Add(new(plate, c.Id, c.Ten, last, gap));
                }
                else idle.Add(new(plate, c.Id, c.Ten, null, null));
            }
        idle = idle.OrderBy(x => x.LanCuoi == null).ThenByDescending(x => x.SoNgay).Take(50).ToList();

        // Gợi ý: xe / khách lẻ sạc nhiều trong kỳ (có thể là xe dịch vụ) chưa thuộc doanh nghiệp nào.
        var nguong = FleetRules.NguongGoiY(days);
        var goiY = others
            .GroupBy(VehicleKey)
            .Where(g => g.Count() >= nguong)
            .Select(g =>
            {
                var last = g.OrderByDescending(r => r.Ngay).First();
                return new FleetCandidate(last.BienSo, last.CustomerId, last.SoDienThoai, last.HoTen, g.Count(), g.Sum(r => r.Kwh), last.Ngay,
                    PeakHours(g.Select(r => r.BatDau.Hour)));
            })
            .OrderByDescending(x => x.SoPhien).ThenByDescending(x => x.Kwh)
            .Take(20)
            .ToList();

        var report = new FleetStatsReport
        {
            SoDoanhNghiep = companies.Count(c => c.DangHoatDong),
            SoXeDangKy = companies.Sum(c => c.BienSo.Count),
            SoTaiXeDangKy = companies.Sum(c => c.SoTaiXe),
            SoXeHoatDong = fleetRows.Select(x => VehicleKey(x.Row)).Distinct().Count(),
            Phien = fleetRows.Count,
            Kwh = fleetKwh,
            TongTien = fleetRows.Sum(x => x.Row.TongTien),
            TongPhienTram = tongPhienTram,
            TongKwhTram = tongKwhTram,
            TongTienTram = tongTienTram,
            TheoDoanhNghiep = theoDn,
            PhienTheoGioDoanhNghiep = gioDn,
            PhienTheoGioKhachLe = gioLe,
            XeVangLau = idle,
            GoiY = goiY,
            NguongGoiY = nguong,
        };
        report.NhanXet.AddRange(Insights(report));
        return report;
    }

    /// <summary>Cụm 2 giờ hay sạc nhất: "17h–19h"; không đủ dữ liệu → null.</summary>
    public static string? PeakHours(IEnumerable<int> hours)
    {
        var counts = new int[24];
        var n = 0;
        foreach (var h in hours) { counts[h]++; n++; }
        if (n == 0) return null;
        var best = 0;
        var bestSum = -1;
        for (var h = 0; h < 24; h++)
        {
            var s = counts[h] + counts[(h + 1) % 24];
            if (s > bestSum) { bestSum = s; best = h; }
        }
        return $"{best}h–{(best + 2) % 24}h";
    }

    private static IEnumerable<InsightNote> Insights(FleetStatsReport r)
    {
        if (r.SoDoanhNghiep == 0)
        {
            if (r.GoiY.Count > 0)
                yield return new("cao", $"Có {r.GoiY.Count} xe sạc từ {r.NguongGoiY} lần trở lên trong kỳ — nhiều khả năng là xe dịch vụ. Liên hệ để mời ký chương trình doanh nghiệp.");
            else
                yield return new("tb", "Chưa có doanh nghiệp nào. Thêm doanh nghiệp và dán danh sách biển số xe / SĐT tài xế để bắt đầu theo dõi.");
            yield break;
        }
        if (r.TyTrongKwhPhanTram >= 30)
            yield return new("tot", $"Xe doanh nghiệp chiếm {r.TyTrongKwhPhanTram:0.#}% sản lượng — nhóm khách quan trọng nhất. Giữ chân bằng báo cáo tháng và thưởng theo bậc sản lượng.");
        var peakFleet = Array.IndexOf(r.PhienTheoGioDoanhNghiep, r.PhienTheoGioDoanhNghiep.Max());
        if (r.Phien >= 10 && peakFleet is >= 17 and <= 19)
            yield return new("tb", "Xe doanh nghiệp dồn vào giờ cao điểm tối (17h–20h). Có thể tặng hệ số điểm cao hơn vào giờ vắng để giãn tải trụ và giữ chỗ cho khách lẻ.");
        var idle = r.XeVangLau.Count(x => x.LanCuoi != null);
        if (idle > 0)
            yield return new("cao", $"{idle} xe doanh nghiệp đã hơn {FleetRules.SoNgayVangCanhBao} ngày không sạc tại trạm — kiểm tra với doanh nghiệp (đổi trạm, đổi xe hay ngưng hoạt động).");
        var never = r.XeVangLau.Count(x => x.LanCuoi == null);
        if (never > 0)
            yield return new("tb", $"{never} xe đã đăng ký nhưng chưa từng có phiếu tích điểm — nhắc tài xế gửi ảnh phiếu sạc (hoặc nhắn Zalo \"xe + biển số\" một lần).");
        if (r.GoiY.Count > 0)
            yield return new("tb", $"{r.GoiY.Count} xe khách lẻ sạc nhiều (≥ {r.NguongGoiY} lần) — có thể là xe dịch vụ, xem mục Gợi ý.");
    }

    /// <summary>
    /// Báo cáo tháng gửi doanh nghiệp: tổng hợp theo XE + chi tiết lượt sạc. KHÔNG có SĐT / tên tài xế (quyền riêng tư).
    /// </summary>
    public static byte[] ExportCompanyReport(
        string tenDoanhNghiep,
        string? tenChuDauTu,
        DateTime tuNgay,
        DateTime denNgay,
        IReadOnlyList<LoyaltyClaimRow> rows,
        IReadOnlyList<string> bienSoDangKy,
        IReadOnlyDictionary<int, string> tenTram)
    {
        using var wb = new XLWorkbook();
        const string noPlate = "(không ghi biển số)";
        string Plate(LoyaltyClaimRow r) => r.BienSo != null ? VehiclePlate.Format(r.BienSo) : noPlate;

        var ws = wb.Worksheets.Add("Tổng hợp theo xe");
        ws.Cell(1, 1).Value = $"BÁO CÁO SẠC ĐIỆN – {tenDoanhNghiep.ToUpperInvariant()}";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(2, 1).Value = $"Kỳ: {tuNgay:dd/MM/yyyy} – {denNgay:dd/MM/yyyy}" + (tenChuDauTu != null ? $" · Đơn vị cung cấp: {tenChuDauTu}" : "");
        ws.Cell(3, 1).Value = "Số liệu theo các lượt sạc tài xế đã gửi phiếu tích điểm và được đối soát với dữ liệu trạm.";
        ws.Cell(3, 1).Style.Font.Italic = true;

        var headers = new[] { "Biển số", "Số lần sạc", "Tổng kWh", "Tổng tiền (đ)", "TB kWh/lần", "Lần sạc gần nhất" };
        for (var i = 0; i < headers.Length; i++) ws.Cell(5, i + 1).Value = headers[i];
        ws.Range(5, 1, 5, headers.Length).Style.Font.Bold = true;
        ws.Range(5, 1, 5, headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#E8F5EF");

        var byPlate = rows.GroupBy(r => r.BienSo ?? "").ToDictionary(g => g.Key, g => g.ToList());
        var plates = bienSoDangKy.Concat(byPlate.Keys.Where(k => k.Length > 0)).Distinct().ToList();
        var line = 6;
        foreach (var p in plates.OrderByDescending(p => byPlate.GetValueOrDefault(p)?.Sum(r => r.Kwh) ?? 0).ThenBy(p => p))
        {
            var list = byPlate.GetValueOrDefault(p) ?? [];
            ws.Cell(line, 1).Value = VehiclePlate.Format(p);
            ws.Cell(line, 2).Value = list.Count;
            ws.Cell(line, 3).Value = list.Sum(r => r.Kwh);
            ws.Cell(line, 4).Value = list.Sum(r => r.TongTien);
            ws.Cell(line, 5).Value = list.Count == 0 ? 0 : Math.Round(list.Sum(r => r.Kwh) / list.Count, 2);
            if (list.Count > 0) ws.Cell(line, 6).Value = list.Max(r => r.Ngay).ToString("dd/MM/yyyy");
            else ws.Cell(line, 6).Value = "Chưa sạc trong kỳ";
            line++;
        }
        if (byPlate.TryGetValue("", out var noPlateRows))
        {
            ws.Cell(line, 1).Value = noPlate;
            ws.Cell(line, 2).Value = noPlateRows.Count;
            ws.Cell(line, 3).Value = noPlateRows.Sum(r => r.Kwh);
            ws.Cell(line, 4).Value = noPlateRows.Sum(r => r.TongTien);
            line++;
        }
        ws.Cell(line, 1).Value = "TỔNG";
        ws.Cell(line, 2).Value = rows.Count;
        ws.Cell(line, 3).Value = rows.Sum(r => r.Kwh);
        ws.Cell(line, 4).Value = rows.Sum(r => r.TongTien);
        ws.Range(line, 1, line, headers.Length).Style.Font.Bold = true;
        ws.Range(6, 3, line, 3).Style.NumberFormat.Format = "#,##0.00";
        ws.Range(6, 4, line, 4).Style.NumberFormat.Format = "#,##0";
        ws.Columns().AdjustToContents();

        var d = wb.Worksheets.Add("Chi tiết lượt sạc");
        var dh = new[] { "Ngày", "Giờ cắm", "Giờ dừng", "Biển số", "Trạm", "kWh", "Tiền (đ)" };
        for (var i = 0; i < dh.Length; i++) d.Cell(1, i + 1).Value = dh[i];
        d.Range(1, 1, 1, dh.Length).Style.Font.Bold = true;
        d.Range(1, 1, 1, dh.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#E8F5EF");
        var r2 = 2;
        foreach (var r in rows.OrderBy(r => r.BatDau))
        {
            d.Cell(r2, 1).Value = r.Ngay.ToString("dd/MM/yyyy");
            d.Cell(r2, 2).Value = r.BatDau.ToString("HH:mm");
            d.Cell(r2, 3).Value = (r.Dung ?? r.KetThuc)?.ToString("HH:mm") ?? "";
            d.Cell(r2, 4).Value = Plate(r);
            d.Cell(r2, 5).Value = tenTram.GetValueOrDefault(r.StationId, "");
            d.Cell(r2, 6).Value = r.Kwh;
            d.Cell(r2, 7).Value = r.TongTien;
            r2++;
        }
        d.Range(2, 6, Math.Max(2, r2), 6).Style.NumberFormat.Format = "#,##0.00";
        d.Range(2, 7, Math.Max(2, r2), 7).Style.NumberFormat.Format = "#,##0";
        d.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
