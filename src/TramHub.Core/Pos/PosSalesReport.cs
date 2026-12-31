using ClosedXML.Excel;

namespace TramHub.Core.Pos;

/// <summary>Một dòng báo cáo (món, nhóm). Doanh thu đã trừ giảm giá, cộng phụ thu của hóa đơn.</summary>
/// <param name="DoanhThuCoVon">Phần doanh thu của các dòng đã biết giá vốn — lãi gộp chỉ tính trên phần này.</param>
public sealed record PosReportItem(string Ten, int SoLuong, decimal DoanhThu, decimal DoanhThuCoVon, decimal GiaVon)
{
    public bool CoVon => DoanhThuCoVon > 0 || GiaVon > 0;
    public decimal LaiGop => DoanhThuCoVon - GiaVon;
    public int? TyLeLai => DoanhThuCoVon > 0 ? (int)Math.Round(LaiGop * 100 / DoanhThuCoVon, MidpointRounding.AwayFromZero) : null;
}

public sealed record PosReportSlot(string Nhan, DateTime Tu, int SoDon, decimal DoanhThu, decimal LaiGop);
public sealed record PosReportStaff(string Ten, int SoDon, decimal TienMat, decimal ChuyenKhoan, decimal DoanhThu, decimal GiamGia);

/// <summary>Khoảng ngày của báo cáo, cả hai đầu đều tính.</summary>
public sealed record PosReportPeriod(string Ky, DateTime Tu, DateTime Den, DateTime TruocTu, DateTime TruocDen)
{
    public int SoNgay => (Den - Tu).Days + 1;
    public string Nhan => Tu == Den ? Tu.ToString("dd/MM/yyyy") : $"{Tu:dd/MM/yyyy} – {Den:dd/MM/yyyy}";
}

public sealed class PosSalesReport
{
    public required PosReportPeriod Ky { get; init; }
    public required PosPeriodTotal Tong { get; init; }
    public required PosPeriodTotal KyTruoc { get; init; }
    public decimal GiamGia { get; init; }
    public decimal PhuThu { get; init; }
    public required PosReportItem ToanBo { get; init; }
    public required List<PosReportSlot> TheoNgay { get; init; }
    public required List<PosReportSlot> TheoGio { get; init; }
    public required List<PosReportItem> TheoMon { get; init; }
    public required List<PosReportItem> TheoNhom { get; init; }
    public required List<PosReportStaff> TheoNguoiThu { get; init; }
    /// <summary>Phần trăm doanh thu đã có giá vốn.</summary>
    public int PhuVon => Tong.DoanhThu <= 0 ? 0 : (int)Math.Floor(ToanBo.DoanhThuCoVon * 100 / Tong.DoanhThu);
}

/// <summary>
/// Báo cáo bán hàng (thuần, có test): chỉ hóa đơn ĐÃ THU, ngày = lúc thu tiền, doanh thu = tổng hóa đơn (gồm phần trả bằng điểm).
/// </summary>
public static class PosSalesReports
{
    public const int MaxNgay = 366;
    /// <summary>Kỳ dài hơn số ngày này thì gộp theo tháng.</summary>
    public const int NgayGopThang = 62;
    public const string KhongNhom = "Khác";

    public static readonly (string Ma, string Ten)[] Kys =
        [("hom-nay", "Hôm nay"), ("hom-qua", "Hôm qua"), ("7-ngay", "7 ngày"), ("thang-nay", "Tháng này"), ("thang-truoc", "Tháng trước")];

    /// <summary>Kỳ chọn sẵn, hoặc từ–đến tùy chọn (đảo ngược thì đổi chỗ, quá dài thì cắt còn <see cref="MaxNgay"/> ngày cuối).</summary>
    public static PosReportPeriod Period(string? ky, DateTime? tu, DateTime? den, DateTime today)
    {
        today = today.Date;
        var dauThang = new DateTime(today.Year, today.Month, 1);
        if (tu != null || den != null)
        {
            var (a, b) = ((tu ?? den)!.Value.Date, (den ?? tu)!.Value.Date);
            if (a > b) (a, b) = (b, a);
            if ((b - a).Days >= MaxNgay) a = b.AddDays(1 - MaxNgay);
            return Lui("tu-chon", a, b);
        }
        return ky switch
        {
            "hom-qua" => Lui(ky, today.AddDays(-1), today.AddDays(-1)),
            "7-ngay" => Lui(ky, today.AddDays(-6), today),
            "thang-truoc" => new(ky, dauThang.AddMonths(-1), dauThang.AddDays(-1), dauThang.AddMonths(-2), dauThang.AddMonths(-1).AddDays(-1)),
            "thang-nay" => new(ky, dauThang, today, dauThang.AddMonths(-1), Min(dauThang.AddMonths(-1).AddDays(today.Day - 1), dauThang.AddDays(-1))),
            _ => Lui("hom-nay", today, today),
        };
        static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
        static PosReportPeriod Lui(string ky, DateTime a, DateTime b) => new(ky, a, b, a.AddDays(-((b - a).Days + 1)), a.AddDays(-1));
    }

    /// <summary>Tiền từng dòng sau khi chia giảm giá / phụ thu của hóa đơn theo tỷ lệ; cộng lại đúng bằng <see cref="PosOrder.TongTien"/>.</summary>
    public static List<(PosOrderLine Dong, decimal Tien)> Net(PosOrder o)
    {
        var hang = PosRules.Total(o.Lines);
        var con = o.TongTien;
        var kq = new List<(PosOrderLine, decimal)>();
        for (var i = 0; i < o.Lines.Count; i++)
        {
            var l = o.Lines[i];
            var tien = i == o.Lines.Count - 1 || hang <= 0 ? con : Math.Round(l.ThanhTien * o.TongTien / hang, 0);
            con -= tien;
            kq.Add((l, tien));
        }
        return kq;
    }

    public static PosSalesReport Build(PosReportPeriod ky, IEnumerable<PosOrder> orders, PosPeriodTotal kyTruoc, IReadOnlyDictionary<int, string?> nhom)
    {
        var paid = orders.Where(o => o.TrangThai == PosOrderStatus.DaThanhToan && o.ThanhToanLuc >= ky.Tu && o.ThanhToanLuc < ky.Den.AddDays(1)).ToList();
        var dong = paid.SelectMany(o => Net(o).Select(x => (Don: o, x.Dong, x.Tien))).ToList();

        PosReportItem Item(string ten, IEnumerable<(PosOrder Don, PosOrderLine Dong, decimal Tien)> xs)
        {
            var list = xs.ToList();
            var co = list.Where(x => x.Dong.GiaVon != null).ToList();
            return new(ten, list.Sum(x => x.Dong.SoLuong), list.Sum(x => x.Tien), co.Sum(x => x.Tien), co.Sum(x => x.Dong.SoLuong * x.Dong.GiaVon!.Value));
        }
        PosReportSlot Slot(string nhan, DateTime tu, Func<DateTime, bool> thuoc)
        {
            var xs = dong.Where(x => thuoc(x.Don.ThanhToanLuc!.Value)).ToList();
            var don = paid.Where(o => thuoc(o.ThanhToanLuc!.Value)).ToList();
            return new(nhan, tu, don.Count, don.Sum(o => o.TongTien), Item("", xs).LaiGop);
        }

        var ngay = new List<PosReportSlot>();
        if (ky.SoNgay <= NgayGopThang)
            for (var d = ky.Tu; d <= ky.Den; d = d.AddDays(1)) { var x = d; ngay.Add(Slot($"{x:dd/MM}", x, t => t.Date == x)); }
        else
            for (var m = new DateTime(ky.Tu.Year, ky.Tu.Month, 1); m <= ky.Den; m = m.AddMonths(1)) { var x = m; ngay.Add(Slot($"Tháng {x:MM/yyyy}", x, t => t.Year == x.Year && t.Month == x.Month)); }

        return new PosSalesReport
        {
            Ky = ky, KyTruoc = kyTruoc,
            Tong = new(paid.Count, paid.Sum(o => o.TongTien), paid.Sum(o => o.TienMat), paid.Sum(o => o.ChuyenKhoan), paid.Sum(o => o.TienTruBangDiem)),
            GiamGia = paid.Sum(o => o.GiamGia), PhuThu = paid.Sum(o => o.PhuThu),
            ToanBo = Item("Tổng", dong),
            TheoNgay = ngay,
            TheoGio = paid.Select(o => o.ThanhToanLuc!.Value.Hour).Distinct().Order().Select(h => Slot($"{h:00}:00 – {h:00}:59", ky.Tu.AddHours(h), t => t.Hour == h)).ToList(),
            // Món đổi tên vẫn gom theo mã, lấy tên mới nhất; món đã xóa gom theo tên.
            TheoMon = dong.GroupBy(x => x.Dong.ProductId is int id ? "#" + id : "@" + x.Dong.TenMon)
                .Select(g => Item(g.MaxBy(x => x.Dong.Id).Dong.TenMon, g)).OrderByDescending(x => x.DoanhThu).ThenBy(x => x.Ten).ToList(),
            TheoNhom = dong.GroupBy(x => (x.Dong.ProductId is int id ? nhom.GetValueOrDefault(id) : null) ?? KhongNhom)
                .Select(g => Item(g.Key, g)).OrderByDescending(x => x.DoanhThu).ToList(),
            TheoNguoiThu = paid.GroupBy(o => o.NguoiThuId ?? "@" + o.NguoiThu)
                .Select(g => new PosReportStaff(g.MaxBy(o => o.ThanhToanLuc)!.NguoiThu ?? "Không rõ", g.Count(), g.Sum(o => o.TienMat), g.Sum(o => o.ChuyenKhoan), g.Sum(o => o.TongTien), g.Sum(o => o.GiamGia)))
                .OrderByDescending(x => x.DoanhThu).ToList(),
        };
    }

    public static byte[] ToExcel(PosSalesReport r, string noiBan)
    {
        using var wb = new XLWorkbook();
        void Trang(string ten, string[] cot, IEnumerable<object?[]> rows)
        {
            var ws = wb.Worksheets.Add(ten);
            for (var c = 0; c < cot.Length; c++) ws.Cell(1, c + 1).Value = cot[c];
            ws.Row(1).Style.Font.Bold = true;
            var i = 2;
            foreach (var row in rows)
            {
                for (var c = 0; c < row.Length; c++)
                {
                    var cell = ws.Cell(i, c + 1);
                    cell.Value = row[c] switch { null => Blank.Value, int n => n, decimal m => m, var o => o.ToString() };
                    if (row[c] is int or decimal) cell.Style.NumberFormat.Format = "#,##0";
                }
                i++;
            }
            ws.SheetView.FreezeRows(1);
            ws.Columns().AdjustToContents(8, 45);
        }
        object?[] Mon(PosReportItem x) => [x.Ten, x.SoLuong, x.DoanhThu, x.CoVon ? x.GiaVon : null, x.CoVon ? x.LaiGop : null, x.TyLeLai];
        string[] cotMon = ["Số lượng", "Doanh thu", "Giá vốn", "Lãi gộp", "Lãi gộp (%)"];

        Trang("Tổng quan", ["Chỉ số", "Giá trị"],
        [
            ["Nơi bán", noiBan], ["Kỳ", r.Ky.Nhan], ["Số đơn đã thu", r.Tong.SoDon], ["Doanh thu", r.Tong.DoanhThu], ["Trung bình một đơn", r.Tong.TrungBinhDon],
            ["Tiền mặt", r.Tong.TienMat], ["Chuyển khoản", r.Tong.ChuyenKhoan], ["Trả bằng điểm", r.Tong.TienDiem], ["Đã giảm giá", r.GiamGia], ["Phụ thu", r.PhuThu],
            ["Giá vốn (món đã nhập giá vốn)", r.ToanBo.GiaVon], ["Lãi gộp (món đã nhập giá vốn)", r.ToanBo.LaiGop], ["Phần doanh thu đã có giá vốn (%)", r.PhuVon],
            ["Doanh thu kỳ trước", r.KyTruoc.DoanhThu],
        ]);
        Trang("Theo món", ["Món", .. cotMon], r.TheoMon.Select(Mon));
        Trang("Theo nhóm", ["Nhóm", .. cotMon], r.TheoNhom.Select(Mon));
        Trang(r.Ky.SoNgay > NgayGopThang ? "Theo tháng" : "Theo ngày", ["Thời gian", "Số đơn", "Doanh thu", "Lãi gộp"], r.TheoNgay.Select(x => new object?[] { x.Nhan, x.SoDon, x.DoanhThu, x.LaiGop }));
        Trang("Theo giờ", ["Giờ", "Số đơn", "Doanh thu", "Lãi gộp"], r.TheoGio.Select(x => new object?[] { x.Nhan, x.SoDon, x.DoanhThu, x.LaiGop }));
        Trang("Theo người thu", ["Người thu", "Số đơn", "Tiền mặt", "Chuyển khoản", "Doanh thu", "Đã giảm giá"], r.TheoNguoiThu.Select(x => new object?[] { x.Ten, x.SoDon, x.TienMat, x.ChuyenKhoan, x.DoanhThu, x.GiamGia }));
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
