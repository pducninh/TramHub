using ClosedXML.Excel;
using TramHub.Core.Shared.Text;

namespace TramHub.Core.Pos;

/// <summary>Một dòng món đọc từ Excel. Ô để trống ở cột không bắt buộc = giữ nguyên (khi cập nhật) / mặc định (khi thêm).</summary>
public record PosImportRow(int Dong, string Ten, string? Nhom, decimal Gia, string? MoTa, bool? NoiBat, int? ThuTu, bool? DangBan, string? Loi = null, decimal? GiaVon = null)
{
    public bool HopLe => Loi == null;
}

public class PosImportResult
{
    public string? FatalError { get; set; }
    public List<PosImportRow> Rows { get; } = new();
    public int HopLe => Rows.Count(r => r.HopLe);
    public int Loi => Rows.Count(r => !r.HopLe);
}

public enum PosImportAction { Them, CapNhat, BoQua, Loi }

public record PosImportPlanRow(PosImportRow Row, PosImportAction Action, int? ProductId, string? GhiChu);

/// <summary>
/// Nhập thực đơn từ Excel (kiểu KiotViet): đọc cột theo TIÊU ĐỀ, không theo vị trí; dòng lỗi được liệt kê,
/// dòng khác vẫn nhập. Món trùng tên (không phân biệt dấu / hoa thường) ở CÙNG nơi bán = cập nhật.
/// </summary>
public static class PosImport
{
    public const int MaxRows = 500;
    public const long MaxFileBytes = 5 * 1024 * 1024;
    public const decimal MinGia = 1000, MaxGia = 10_000_000;

    private enum Col { Ten, Nhom, Gia, MoTa, NoiBat, ThuTu, DangBan, GiaVon }

    private static readonly (Col Col, string Header, string Note)[] Columns =
    {
        (Col.Ten, "Tên món", "Bắt buộc, tối đa 120 ký tự"),
        (Col.Nhom, "Nhóm", "VD: Cà phê, Trà, Nước, Đồ ăn"),
        (Col.Gia, "Giá bán", "Bắt buộc, 1.000 – 10.000.000 đ"),
        (Col.MoTa, "Mô tả", "Khách thấy, tối đa 200 ký tự"),
        (Col.NoiBat, "Nổi bật", "Có / Không"),
        (Col.ThuTu, "Thứ tự", "Số nhỏ đứng trước"),
        (Col.DangBan, "Đang bán", "Có / Không (trống = Có)"),
        (Col.GiaVon, "Giá vốn", "Tiền vốn một phần, để tính lãi. Khách không thấy"),
    };

    private static Col? Match(string header)
    {
        var k = TextNormalizer.Key(header);
        if (k.Length == 0) return null;
        if (k is "tenmon" or "ten" or "tenhang" or "tenmathang" or "tensanpham" or "mathang") return Col.Ten;
        if (k is "nhom" or "nhommon" or "nhomhang" or "loai" or "danhmuc") return Col.Nhom;
        if (k is "giavon" or "von" or "gianhap" or "tienvon") return Col.GiaVon;   // trước "gia…" để không nhầm với giá bán
        if (k.StartsWith("gia") || k == "dongia") return Col.Gia;
        if (k.StartsWith("mota") || k == "ghichu") return Col.MoTa;
        if (k.StartsWith("noibat") || k == "banchay") return Col.NoiBat;
        if (k is "thutu" or "stt" or "sapxep") return Col.ThuTu;
        if (k.StartsWith("dangban") || k == "trangthai") return Col.DangBan;
        return null;
    }

    /// <summary>Tệp mẫu: trang "Thực đơn" (tiêu đề + 3 dòng ví dụ) và trang "Hướng dẫn".</summary>
    public static byte[] Template()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Thực đơn");
        for (var i = 0; i < Columns.Length; i++)
        {
            var c = ws.Cell(1, i + 1);
            c.Value = Columns[i].Header;
            c.Style.Font.Bold = true;
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8F5E9");
            c.CreateComment().AddText(Columns[i].Note);
        }
        object[][] samples =
        {
            ["Cà phê sữa đá", "Cà phê", 25000, "Phin truyền thống, sữa đặc", "Có", 1, "Có", 9000],
            ["Trà đào cam sả", "Trà", 35000, "", "Không", 2, "Có"],
            ["Bánh mì ốp la", "Đồ ăn", 30000, "2 trứng, pa tê", "", "", ""],
        };
        for (var r = 0; r < samples.Length; r++)
            for (var c = 0; c < samples[r].Length; c++)
                ws.Cell(r + 2, c + 1).Value = samples[r][c] switch { int n => n, var o => o.ToString() };
        ws.Column(8).Style.NumberFormat.Format = "#,##0";
        ws.Column(3).Style.NumberFormat.Format = "#,##0";
        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(8, 45);

        var help = wb.Worksheets.Add("Hướng dẫn");
        help.Cell(1, 1).Value = "Cột";
        help.Cell(1, 2).Value = "Cách điền";
        help.Row(1).Style.Font.Bold = true;
        for (var i = 0; i < Columns.Length; i++)
        {
            help.Cell(i + 2, 1).Value = Columns[i].Header;
            help.Cell(i + 2, 2).Value = Columns[i].Note;
        }
        var n0 = Columns.Length + 3;
        help.Cell(n0, 1).Value = "Lưu ý";
        help.Cell(n0, 1).Style.Font.Bold = true;
        help.Cell(n0 + 1, 1).Value = "• Xóa 3 dòng ví dụ rồi điền món của bạn, mỗi món một dòng (tối đa " + MaxRows + " món / lần).";
        help.Cell(n0 + 2, 1).Value = "• Món trùng tên với món đã có ở cùng nơi bán sẽ được CẬP NHẬT giá / nhóm / mô tả (nếu chọn).";
        help.Cell(n0 + 3, 1).Value = "• Ô để trống khi cập nhật = giữ nguyên. Ảnh món thêm sau trên trang Thực đơn.";
        help.Column(1).Width = 14;
        help.Column(2).Width = 50;
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public static PosImportResult Parse(Stream stream)
    {
        var result = new PosImportResult();
        XLWorkbook wb;
        try { wb = new XLWorkbook(stream); }
        catch (Exception)
        {
            result.FatalError = "Không đọc được file. Hãy chọn file Excel (.xlsx) — có thể tải file mẫu rồi điền vào.";
            return result;
        }

        using (wb)
        {
            foreach (var ws in wb.Worksheets)
            {
                var used = ws.RangeUsed();
                if (used == null) continue;
                var lastRow = used.LastRow().RowNumber();
                var lastCol = Math.Min(used.LastColumn().ColumnNumber(), 40);
                // Dòng tiêu đề: một trong 10 dòng đầu có cột "Tên món" và "Giá".
                for (var h = 1; h <= Math.Min(lastRow, 10); h++)
                {
                    var map = new Dictionary<Col, int>();
                    for (var c = 1; c <= lastCol; c++)
                        if (Match(ws.Cell(h, c).GetString()) is Col col && !map.ContainsKey(col)) map[col] = c;
                    if (!map.ContainsKey(Col.Ten) || !map.ContainsKey(Col.Gia)) continue;
                    ReadRows(ws, h, lastRow, map, result);
                    return result;
                }
            }
        }
        result.FatalError = "Không thấy dòng tiêu đề có cột \"Tên món\" và \"Giá bán\". Hãy dùng file mẫu.";
        return result;
    }

    private static void ReadRows(IXLWorksheet ws, int header, int lastRow, Dictionary<Col, int> map, PosImportResult result)
    {
        for (var r = header + 1; r <= lastRow; r++)
        {
            string Text(Col c) => map.TryGetValue(c, out var i) ? ws.Cell(r, i).GetFormattedString().Trim() : "";
            IXLCell? Cell(Col c) => map.TryGetValue(c, out var i) ? ws.Cell(r, i) : null;

            var ten = Text(Col.Ten);
            var giaText = Text(Col.Gia);
            if (ten.Length == 0 && giaText.Length == 0 && Text(Col.Nhom).Length == 0) continue; // dòng trống

            if (result.Rows.Count >= MaxRows)
            {
                result.FatalError = $"File có hơn {MaxRows} món — hãy chia thành nhiều file.";
                result.Rows.Clear();
                return;
            }

            var loi = new List<string>();
            if (ten.Length == 0) loi.Add("thiếu tên món");
            else if (ten.Length > 120) loi.Add("tên dài quá 120 ký tự");

            decimal gia = 0;
            var giaCell = Cell(Col.Gia)!;
            if (giaCell.DataType == XLDataType.Number) gia = Math.Round((decimal)giaCell.GetDouble(), 0);
            else if (PosRules.ParseVnd(giaText) is decimal g) gia = g;
            if (giaText.Length == 0) loi.Add("thiếu giá");
            else if (gia < MinGia || gia > MaxGia) loi.Add($"giá \"{giaText}\" không hợp lệ (1.000 – 10.000.000 đ)");

            var nhom = Text(Col.Nhom);
            if (nhom.Length > 50) loi.Add("nhóm dài quá 50 ký tự");
            var moTa = Text(Col.MoTa);
            if (moTa.Length > PosPhotoRules.MaxMoTa) loi.Add($"mô tả dài quá {PosPhotoRules.MaxMoTa} ký tự");

            var noiBat = YesNo(Text(Col.NoiBat), "Nổi bật", loi);
            var dangBan = YesNo(Text(Col.DangBan), "Đang bán", loi);
            int? thuTu = null;
            var tt = Text(Col.ThuTu);
            if (tt.Length > 0)
            {
                if (int.TryParse(tt.Replace(".", "").Replace(",", ""), out var n) && n is >= 0 and <= 100_000) thuTu = n;
                else loi.Add($"thứ tự \"{tt}\" phải là số");
            }

            decimal? von = null;
            var vonText = Text(Col.GiaVon);
            if (vonText.Length > 0)
            {
                von = Cell(Col.GiaVon)! is { DataType: XLDataType.Number } vc ? Math.Round((decimal)vc.GetDouble(), 0) : PosRules.ParseVnd(vonText);
                if (von is null or < 0 or > MaxGia) loi.Add($"giá vốn \"{vonText}\" không hợp lệ");
            }

            result.Rows.Add(new PosImportRow(r, ten, nhom.Length == 0 ? null : nhom, gia,
                moTa.Length == 0 ? null : PosPhotoRules.CleanMoTa(moTa), noiBat, thuTu, dangBan,
                loi.Count == 0 ? null : Capitalize(string.Join("; ", loi)) + ".", von));
        }
        if (result.Rows.Count == 0) result.FatalError = "File chưa có món nào dưới dòng tiêu đề.";
    }

    /// <summary>"Có / x / 1 / yes / true" = có; "Không / 0 / no / false" = không; trống = không đổi.</summary>
    public static bool? YesNo(string? s, string label, List<string>? loi = null)
    {
        var k = TextNormalizer.Key(s);
        if (k.Length == 0) return null;
        if (k is "co" or "x" or "1" or "yes" or "y" or "true" or "dung" or "c") return true;
        if (k is "khong" or "k" or "0" or "no" or "n" or "false" or "sai") return false;
        loi?.Add($"cột {label} chỉ ghi Có hoặc Không");
        return null;
    }

    /// <summary>Khóa so trùng tên món: bỏ dấu, hoa thường, khoảng trắng.</summary>
    public static string NameKey(string? ten) => TextNormalizer.Key(ten);

    /// <summary>
    /// Lập kế hoạch nhập: món trùng tên với <paramref name="existing"/> (đã lọc đúng nơi bán) → cập nhật (hoặc bỏ qua
    /// nếu không cho cập nhật); tên lặp lại trong file → dòng sau báo lỗi.
    /// </summary>
    public static List<PosImportPlanRow> Plan(IEnumerable<PosImportRow> rows, IEnumerable<PosProduct> existing, bool capNhat)
    {
        var byName = new Dictionary<string, PosProduct>();
        foreach (var p in existing.OrderBy(p => p.Id))
            byName.TryAdd(NameKey(p.Ten), p);
        var seen = new Dictionary<string, int>();
        var plan = new List<PosImportPlanRow>();
        foreach (var row in rows)
        {
            if (!row.HopLe) { plan.Add(new(row, PosImportAction.Loi, null, row.Loi)); continue; }
            var key = NameKey(row.Ten);
            if (seen.TryGetValue(key, out var first))
            {
                plan.Add(new(row, PosImportAction.Loi, null, $"Trùng tên với dòng {first} trong file."));
                continue;
            }
            seen[key] = row.Dong;
            if (byName.TryGetValue(key, out var p))
                plan.Add(capNhat
                    ? new(row, PosImportAction.CapNhat, p.Id, p.Gia != row.Gia ? $"Giá {PosRules.Money(p.Gia)} → {PosRules.Money(row.Gia)}" : null)
                    : new(row, PosImportAction.BoQua, p.Id, "Đã có món này."));
            else plan.Add(new(row, PosImportAction.Them, null, null));
        }
        return plan;
    }

    /// <summary>Ghi một dòng vào món (món mới hoặc món đã có). Ô trống ở cột không bắt buộc = giữ nguyên.</summary>
    public static void Apply(PosImportRow row, PosProduct p, bool isNew)
    {
        if (isNew) p.Ten = row.Ten.Trim(); // cập nhật: giữ tên đang có (file có thể gõ không dấu)
        p.Gia = row.Gia;
        if (row.Nhom != null || isNew) p.Nhom = row.Nhom;
        if (row.MoTa != null) p.MoTa = row.MoTa;
        if (row.NoiBat is bool nb) p.NoiBat = nb;
        if (row.ThuTu is int tt) p.ThuTu = tt;
        if (row.DangBan is bool db) p.DangBan = db;
        if (row.GiaVon is decimal gv) p.GiaVon = gv;
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];
}
