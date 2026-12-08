using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using EVStation.Core.Sessions;
using EVStation.Core.Text;

namespace EVStation.Core.Import;

/// <summary>
/// Đọc file Excel "chi tiết phiên sạc" theo TIÊU ĐỀ cột (không theo vị trí), chịu được
/// số/ngày lưu dạng văn bản. Dòng lỗi được liệt kê, các dòng còn lại vẫn đọc.
/// </summary>
public static partial class ExcelSessionParser
{
    private enum Col { MaPhien, Loai, MaTram, TenTram, Model, BatDau, Dung, KetThuc, Kwh, TongTien }

    private static readonly Col[] Required = { Col.MaPhien, Col.MaTram, Col.BatDau, Col.Kwh };

    private static readonly string[] DateFormats =
    {
        "dd/MM/yyyy HH:mm:ss", "d/M/yyyy H:mm:ss", "dd/MM/yyyy HH:mm", "d/M/yyyy H:mm",
        "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "dd-MM-yyyy HH:mm:ss"
    };

    private static Col? Match(string header)
    {
        var k = TextNormalizer.Key(header);
        if (k.Length == 0) return null;
        if (k.StartsWith("magiaodich") || k is "maphien" or "maphiensac") return Col.MaPhien;
        if (k == "loai") return Col.Loai;
        if (k == "matram") return Col.MaTram;
        if (k == "tentram") return Col.TenTram;
        if (k.StartsWith("model")) return Col.Model;
        if (k.StartsWith("thoigianbatdau")) return Col.BatDau;
        if (k.StartsWith("thoigiandung")) return Col.Dung;
        if (k.StartsWith("thoigianketthuc")) return Col.KetThuc;
        if (k.StartsWith("tongdien") || k.StartsWith("dientieuthu") || k == "kwh") return Col.Kwh;
        if (k.StartsWith("tongtien") || k.StartsWith("thanhtien")) return Col.TongTien;
        return null;
    }

    public static SessionParseResult Parse(Stream stream)
    {
        var result = new SessionParseResult();
        XLWorkbook wb;
        try { wb = new XLWorkbook(stream); }
        catch (Exception)
        {
            result.FatalError = "Không đọc được file. Vui lòng chọn đúng file Excel (.xlsx) xuất từ hệ thống trạm sạc.";
            return result;
        }

        using (wb)
        {
            foreach (var ws in wb.Worksheets)
            {
                var map = FindHeader(ws, out var headerRow);
                if (map == null) continue;

                var missing = Required.Where(c => !map.ContainsKey(c)).ToList();
                if (missing.Count > 0)
                {
                    result.FatalError = "File thiếu cột bắt buộc: " + string.Join(", ", missing.Select(Label)) + ".";
                    return result;
                }

                ReadRows(ws, headerRow, map, result);
                return result;
            }
        }

        result.FatalError = "Không tìm thấy dòng tiêu đề (cột \"Mã Giao Dịch Sạc\") trong file.";
        return result;
    }

    private static Dictionary<Col, int>? FindHeader(IXLWorksheet ws, out int headerRow)
    {
        headerRow = 0;
        var used = ws.RangeUsed();
        if (used == null) return null;
        var lastCol = used.LastColumn().ColumnNumber();
        var maxRow = Math.Min(used.LastRow().RowNumber(), 15);

        for (var r = 1; r <= maxRow; r++)
        {
            var map = new Dictionary<Col, int>();
            for (var c = 1; c <= lastCol; c++)
            {
                var col = Match(ws.Cell(r, c).GetString());
                if (col != null && !map.ContainsKey(col.Value)) map[col.Value] = c;
            }
            if (map.ContainsKey(Col.MaPhien))
            {
                headerRow = r;
                return map;
            }
        }
        return null;
    }

    private static void ReadRows(IXLWorksheet ws, int headerRow, Dictionary<Col, int> map, SessionParseResult result)
    {
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? headerRow;
        var seen = new HashSet<string>();

        for (var r = headerRow + 1; r <= lastRow; r++)
        {
            string Text(Col c) => map.TryGetValue(c, out var i) ? ws.Cell(r, i).GetString().Trim() : string.Empty;
            IXLCell? Cell(Col c) => map.TryGetValue(c, out var i) ? ws.Cell(r, i) : null;

            var rawId = Text(Col.MaPhien);
            if (rawId.Length == 0 && Text(Col.MaTram).Length == 0) continue; // dòng trống

            var errors = new List<string>();
            var id = SessionIdDecoder.Normalize(rawId);
            if (id == null) errors.Add($"mã phiên \"{rawId}\" không đúng định dạng 24 ký tự");

            var maTram = Text(Col.MaTram);
            if (maTram.Length == 0) errors.Add("thiếu mã trạm");

            var batDau = ReadDate(Cell(Col.BatDau));
            if (batDau == null) errors.Add("thời gian bắt đầu sạc không hợp lệ");

            var kwh = ReadNumber(Cell(Col.Kwh));
            if (kwh == null || kwh < 0) errors.Add("số kWh không hợp lệ");

            if (errors.Count > 0)
            {
                result.Errors.Add(new RowIssue(r, "Dòng " + r + ": " + string.Join("; ", errors) + "."));
                continue;
            }

            if (!seen.Add(id!))
            {
                result.Warnings.Add(new RowIssue(r, $"Dòng {r}: mã phiên {id} lặp lại trong file — bỏ qua."));
                continue;
            }

            var row = new SessionRow
            {
                RowNumber = r,
                MaPhien = id!,
                Loai = NullIfEmpty(Text(Col.Loai)),
                MaTram = maTram,
                TenTram = NullIfEmpty(Text(Col.TenTram)),
                Model = NullIfEmpty(Text(Col.Model)),
                BatDau = batDau!.Value,
                Dung = ReadDate(Cell(Col.Dung)),
                KetThuc = ReadDate(Cell(Col.KetThuc)),
                Kwh = Math.Round(kwh!.Value, 3),
                TongTien = ReadMoney(Cell(Col.TongTien)),
            };

            if (SessionIdDecoder.StartTimeMatches(row.MaPhien, row.BatDau) == false)
                result.Warnings.Add(new RowIssue(r,
                    $"Dòng {r}: giờ bắt đầu {row.BatDau:dd/MM/yyyy HH:mm:ss} lệch với giờ trong mã phiên " +
                    $"({SessionIdDecoder.DecodeStartLocal(row.MaPhien):dd/MM/yyyy HH:mm:ss})."));

            result.Rows.Add(row);
        }
    }

    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;

    internal static DateTime? ReadDate(IXLCell? cell)
    {
        if (cell == null || cell.IsEmpty()) return null;
        if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime();
        if (cell.DataType == XLDataType.Number)
        {
            var d = cell.GetDouble();
            return d > 0 && d < 2958465 ? DateTime.FromOADate(d) : null;
        }
        var s = cell.GetString().Trim();
        return DateTime.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var v)
            ? v : null;
    }

    internal static decimal? ReadNumber(IXLCell? cell)
    {
        if (cell == null || cell.IsEmpty()) return null;
        if (cell.DataType == XLDataType.Number) return (decimal)cell.GetDouble();
        var s = cell.GetString().Trim().Replace(" ", "");
        if (s.Contains(',') && !s.Contains('.')) s = s.Replace(',', '.');
        else if (s.Contains(',') && s.Contains('.')) s = s.Replace(",", "");
        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    internal static decimal? ReadMoney(IXLCell? cell)
    {
        if (cell == null || cell.IsEmpty()) return null;
        if (cell.DataType == XLDataType.Number) return Math.Round((decimal)cell.GetDouble(), 0);
        var s = cell.GetString().Trim().Replace(" ", "").Replace("đ", "").Replace("₫", "");
        // 138.811 hoặc 138,811 → dấu phân cách hàng nghìn
        if (ThousandsPattern().IsMatch(s)) s = s.Replace(".", "").Replace(",", "");
        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var v)
            ? Math.Round(v, 0) : null;
    }

    private static string Label(Col c) => c switch
    {
        Col.MaPhien => "Mã Giao Dịch Sạc",
        Col.MaTram => "Mã Trạm",
        Col.BatDau => "Thời Gian Bắt Đầu Sạc",
        Col.Kwh => "Tổng Điện Tiêu Thụ (kWh)",
        _ => c.ToString()
    };

    [GeneratedRegex(@"^\d{1,3}([.,]\d{3})+$")]
    private static partial Regex ThousandsPattern();
}
