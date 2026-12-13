using ClosedXML.Excel;
using TramHub.Core.Loyalty;

namespace TramHub.Tests;

public class ExcelSessionParserTests
{
    private static readonly string[] Headers =
    {
        "Mã Giao Dịch Sạc", "Loại", "Mã Trạm", "Tên Trạm", "Model Trụ", "Thời Gian Bắt Đầu Sạc",
        "Thời Gian Dừng Sạc", "Thời Gian Kết Thúc Sạc", "Tổng Điện Tiêu Thụ (kWh)", "Tổng tiền (VND)"
    };

    /// <summary>Tạo file giống file thật: mọi ô lưu dạng văn bản.</summary>
    private static MemoryStream BuildWorkbook(string[] headers, params string[][] rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Sheet1");
        for (var c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).SetValue(headers[c]);
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                ws.Cell(r + 2, c + 1).SetValue(rows[r][c]);
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    private static string[] Row(string id, string start, string stop, string kwh, string money, string model = "SC_120kW_L_SAS") =>
        new[] { id, "Sạc pin", "C.LDO12762", "HỘ KINH DOANH VŨ THỊ HỒNG THANH", model, start, stop, stop, kwh, money };

    [Fact]
    public void Reads_real_format_with_text_cells()
    {
        using var file = BuildWorkbook(Headers,
            Row("6b09a7fb8c33719925584494", "27/11/2026 22:55:40", "27/11/2026 23:31:22", "35.98", "138811"),
            Row("6b099c9814694a9d8a41f299", "27/11/2026 22:07:04", "27/11/2026 23:02:02", "41.87", "161534", "SC_60kW_V3"));

        var result = ExcelSessionParser.Parse(file);

        Assert.Null(result.FatalError);
        Assert.Empty(result.Errors);
        Assert.Equal(2, result.Rows.Count);
        var r = result.Rows[0];
        Assert.Equal("6b09a7fb8c33719925584494", r.MaPhien);
        Assert.Equal("C.LDO12762", r.MaTram);
        Assert.Equal("SC_120kW_L_SAS", r.Model);
        Assert.Equal(new DateTime(2026, 11, 27, 22, 55, 40), r.BatDau);
        Assert.Equal(new DateTime(2026, 11, 27, 23, 31, 22), r.Dung);
        Assert.Equal(35.98m, r.Kwh);
        Assert.Equal(138811m, r.TongTien);
        Assert.Equal("SC_60kW_V3", result.Rows[1].Model);
        Assert.Empty(result.Warnings); // giờ trong mã phiên khớp
    }

    [Fact]
    public void Reads_columns_by_header_not_position_and_native_types()
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Data");
        ws.Cell(1, 1).SetValue("Báo cáo phiên sạc"); // dòng tiêu đề phụ phía trên
        ws.Cell(3, 1).SetValue("Tổng Điện Tiêu Thụ (kWh)");
        ws.Cell(3, 2).SetValue("Mã Trạm");
        ws.Cell(3, 3).SetValue("Thời Gian Bắt Đầu Sạc");
        ws.Cell(3, 4).SetValue("Mã Giao Dịch Sạc");
        ws.Cell(4, 1).SetValue(17.25);
        ws.Cell(4, 2).SetValue("C.LDO12762");
        ws.Cell(4, 3).SetValue(new DateTime(2026, 11, 27, 17, 57, 33));
        ws.Cell(4, 4).SetValue("6b09621d14694a9d8a4153c5");
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;

        var result = ExcelSessionParser.Parse(ms);

        Assert.Null(result.FatalError);
        var r = Assert.Single(result.Rows);
        Assert.Equal(17.25m, r.Kwh);
        Assert.Equal(new DateTime(2026, 11, 27, 17, 57, 33), r.BatDau);
        Assert.Null(r.TongTien);
        Assert.Contains(result.Warnings, w => w.Message.Contains("Không tìm thấy cột Tổng tiền/Thành tiền"));
    }

    [Fact]
    public void Warns_when_a_row_has_no_readable_total_amount()
    {
        using var file = BuildWorkbook(Headers,
            Row("6b09a7fb8c33719925584494", "27/11/2026 22:55:40", "27/11/2026 23:31:22", "35.98", "không rõ"));

        var result = ExcelSessionParser.Parse(file);

        Assert.Single(result.Rows);
        Assert.Null(result.Rows[0].TongTien);
        Assert.Contains(result.Warnings, w => w.Message.Contains("Dòng 2: ô Tổng tiền trống hoặc không đọc được"));
    }

    [Fact]
    public void Keeps_money_only_row_when_kwh_is_blank()
    {
        using var file = BuildWorkbook(Headers,
            Row("6b09a7fb8c33719925584494", "27/11/2026 22:55:40", "27/11/2026 23:31:22", "", "138811"));

        var result = ExcelSessionParser.Parse(file);

        var row = Assert.Single(result.Rows);
        Assert.Empty(result.Errors);
        Assert.Equal(0m, row.Kwh);
        Assert.True(row.ThieuKwh);
        Assert.Equal(138811m, row.TongTien);
        Assert.Contains(result.Warnings, w => w.Message.Contains("Dòng 2: thiếu kWh"));
    }

    [Fact]
    public void Separates_overstay_fee_row_from_its_duplicate_charging_session()
    {
        var charge = Row("6b09a7fb8c33719925584494", "27/11/2026 22:55:40", "27/11/2026 23:31:22", "35.98", "138811");
        var fee = Row("6b09a7fb8c33719925584494", "27/11/2026 22:55:40", "27/11/2026 23:31:22", "", "45000");
        fee[1] = "Phí sử dụng dịch vụ trạm sạc bổ sung";
        using var file = BuildWorkbook(Headers, charge, fee);

        var result = ExcelSessionParser.Parse(file);

        Assert.Single(result.Rows);
        var penalty = Assert.Single(result.PhatQuaGioRows);
        Assert.Equal("6b09a7fb8c33719925584494", penalty.MaPhien);
        Assert.Equal(45000m, penalty.TienPhatQuaGio);
        Assert.DoesNotContain(result.Warnings, w => w.Message.Contains("mã phiên") && w.Message.Contains("lặp lại"));
    }

    [Fact]
    public void Rejects_kwh_missing_row_when_no_valid_total_is_available()
    {
        using var file = BuildWorkbook(Headers,
            Row("6b09a7fb8c33719925584494", "27/11/2026 22:55:40", "27/11/2026 23:31:22", "", ""));

        var result = ExcelSessionParser.Parse(file);

        Assert.Empty(result.Rows);
        Assert.Contains(result.Errors, e => e.Message.Contains("thiếu số kWh và không có tổng tiền hợp lệ"));
    }

    [Fact]
    public void Missing_required_column_is_fatal()
    {
        var headers = Headers.Where(h => !h.StartsWith("Tổng Điện")).ToArray();
        using var file = BuildWorkbook(headers, new[] { "6b09a7fb8c33719925584494", "Sạc pin", "C.LDO12762" });

        var result = ExcelSessionParser.Parse(file);

        Assert.NotNull(result.FatalError);
        Assert.Contains("Tổng Điện Tiêu Thụ", result.FatalError);
    }

    [Fact]
    public void Not_an_excel_file_is_fatal()
    {
        using var ms = new MemoryStream("không phải excel"u8.ToArray());
        Assert.NotNull(ExcelSessionParser.Parse(ms).FatalError);
    }

    [Fact]
    public void Bad_rows_are_reported_and_good_rows_still_read()
    {
        using var file = BuildWorkbook(Headers,
            Row("abc", "27/11/2026 22:55:40", "27/11/2026 23:31:22", "35.98", "138811"),
            Row("6b09a7fb8c33719925584494", "ngày sai", "27/11/2026 23:31:22", "35.98", "138811"),
            Row("6b09621d14694a9d8a4153c5", "27/11/2026 17:57:33", "27/11/2026 18:15:42", "17,25", "66.550"),
            new[] { "", "", "", "", "", "", "", "", "", "" });

        var result = ExcelSessionParser.Parse(file);

        Assert.Equal(2, result.Errors.Count);
        Assert.Contains(result.Errors, e => e.Message.Contains("mã phiên"));
        Assert.Contains(result.Errors, e => e.Message.Contains("thời gian bắt đầu"));
        var r = Assert.Single(result.Rows);
        Assert.Equal(17.25m, r.Kwh);     // dấu phẩy thập phân
        Assert.Equal(66550m, r.TongTien); // dấu chấm hàng nghìn
    }

    [Fact]
    public void Duplicate_id_in_file_is_kept_once_with_warning()
    {
        using var file = BuildWorkbook(Headers,
            Row("6b09a7fb8c33719925584494", "27/11/2026 22:55:40", "27/11/2026 23:31:22", "35.98", "138811"),
            Row("6B09A7FB8C33719925584494", "27/11/2026 22:55:40", "27/11/2026 23:31:22", "35.98", "138811"));

        var result = ExcelSessionParser.Parse(file);

        Assert.Single(result.Rows);
        Assert.Contains(result.Warnings, w => w.Message.Contains("lặp lại"));
    }

    [Fact]
    public void Warns_when_start_time_differs_from_id()
    {
        using var file = BuildWorkbook(Headers,
            Row("6b09a7fb8c33719925584494", "27/11/2026 20:00:00", "27/11/2026 23:31:22", "35.98", "138811"));

        var result = ExcelSessionParser.Parse(file);

        Assert.Single(result.Rows);
        Assert.Contains(result.Warnings, w => w.Message.Contains("lệch"));
    }
}
