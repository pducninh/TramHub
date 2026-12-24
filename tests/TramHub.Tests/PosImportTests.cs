using ClosedXML.Excel;
using TramHub.Core.Pos;
using Xunit;

namespace TramHub.Tests;

public class PosImportTests
{
    private static MemoryStream Book(params object?[][] rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Sheet1");
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                ws.Cell(r + 1, c + 1).Value = rows[r][c] switch { null => Blank.Value, int n => n, double d => d, var o => o.ToString() };
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public void Template_reads_back_as_three_valid_rows()
    {
        var r = PosImport.Parse(new MemoryStream(PosImport.Template()));
        Assert.Null(r.FatalError);
        Assert.Equal(3, r.HopLe);
        var first = r.Rows[0];
        Assert.Equal("Cà phê sữa đá", first.Ten);
        Assert.Equal(25000, first.Gia);
        Assert.Equal("Cà phê", first.Nhom);
        Assert.True(first.NoiBat);
        Assert.Null(r.Rows[2].NoiBat); // ô trống = không đổi
    }

    [Fact]
    public void Columns_are_found_by_header_text_in_any_order_and_bad_rows_are_listed()
    {
        var r = PosImport.Parse(Book(
            ["Thực đơn quán"],                          // dòng tiêu đề phụ phía trên
            ["Đơn giá", "Tên hàng", "Ghi chú"],
            ["35.000 đ", "Trà đào", "Mát lạnh"],
            [null, "Bạc xỉu", null],                     // thiếu giá
            [500, "Kẹo", null],                          // giá quá thấp
            [null, null, null],                          // dòng trống bỏ qua
            [20000, "", null]));                         // thiếu tên
        Assert.Null(r.FatalError);
        Assert.Equal(4, r.Rows.Count);
        Assert.Equal(35000, r.Rows[0].Gia);
        Assert.Equal("Mát lạnh", r.Rows[0].MoTa);
        Assert.Contains("thiếu giá", r.Rows[1].Loi, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("không hợp lệ", r.Rows[2].Loi);
        Assert.Contains("thiếu tên", r.Rows[3].Loi, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(4, r.Rows[1].Dong);
    }

    [Fact]
    public void Missing_header_or_garbage_file_gives_friendly_error()
    {
        Assert.NotNull(PosImport.Parse(Book(["A", "B"], ["x", "y"])).FatalError);
        Assert.NotNull(PosImport.Parse(new MemoryStream([1, 2, 3])).FatalError);
    }

    [Fact]
    public void Yes_no_column_accepts_common_spellings()
    {
        Assert.True(PosImport.YesNo("Có", "x"));
        Assert.True(PosImport.YesNo("x", "x"));
        Assert.False(PosImport.YesNo("không", "x"));
        Assert.Null(PosImport.YesNo("", "x"));
        var loi = new List<string>();
        Assert.Null(PosImport.YesNo("có lẽ", "Nổi bật", loi));
        Assert.Single(loi);
    }

    [Fact]
    public void Plan_updates_same_name_ignoring_accents_and_flags_duplicates_in_file()
    {
        var existing = new[] { new PosProduct { Id = 7, Ten = "Cà Phê Sữa", Gia = 20000, Nhom = "Cà phê", MoTa = "cũ", NoiBat = true } };
        PosImportRow Row(int dong, string ten, decimal gia) => new(dong, ten, null, gia, null, null, null, null);
        var rows = new[] { Row(2, "ca phe sua", 25000), Row(3, "Trà đá", 5000), Row(4, "TRÀ ĐÁ", 6000) };

        var plan = PosImport.Plan(rows, existing, capNhat: true);
        Assert.Equal(PosImportAction.CapNhat, plan[0].Action);
        Assert.Equal(7, plan[0].ProductId);
        Assert.Equal(PosImportAction.Them, plan[1].Action);
        Assert.Equal(PosImportAction.Loi, plan[2].Action);

        Assert.Equal(PosImportAction.BoQua, PosImport.Plan(rows, existing, capNhat: false)[0].Action);

        // Cập nhật: ô trống giữ nguyên nhóm / mô tả / nổi bật.
        var p = existing[0];
        PosImport.Apply(rows[0], p, isNew: false);
        Assert.Equal(25000, p.Gia);
        Assert.Equal("Cà phê", p.Nhom);
        Assert.Equal("cũ", p.MoTa);
        Assert.True(p.NoiBat);
        Assert.Equal("Cà Phê Sữa", p.Ten);
    }
}
