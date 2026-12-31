using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Đợt 3 bán hàng: kho hàng đếm được, giá vốn, báo cáo bán hàng.</summary>
public class PosStockTests
{
    private const int Chu = 1;
    private static readonly PosActor Lan = new("Lan", "u1");
    private readonly SystemDbFactory _dbf = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);

    private PosService Service() => new(new WalletService(_dbf, TimeProvider.System), NullLogger<PosService>.Instance);

    private async Task<(AppDbContext Db, Station St, int Nuoc, int CaPhe)> SeedAsync()
    {
        var db = _dbf.Create();
        db.Tenants.Add(new Tenant { Id = Chu, Ten = "Chủ A", DangHoatDong = true, EnablePos = true });
        var st = new Station { TenantId = Chu, MaTram = "T1", TenTram = "Trạm 1" };
        var nuoc = new PosProduct { TenantId = Chu, Ten = "Nước suối", Gia = 10000 };
        var cf = new PosProduct { TenantId = Chu, Ten = "Cà phê", Gia = 20000, GiaVon = 8000 };
        db.AddRange(st, nuoc, cf);
        await db.SaveChangesAsync();
        return (db, st, nuoc.Id, cf.Id);
    }

    private Task<ServiceResult<PosPurchase>> Nhap(AppDbContext db, Station st, int mon, int sl, decimal tien, bool so = true) =>
        PosInventory.PurchaseAsync(db, Chu, st.Id, null, [new(mon, sl, tien)], "Đại lý", so, "Lan");

    private static async Task<int> Ton(AppDbContext db, int mon) => await db.PosStocks.AsNoTracking().Where(s => s.ProductId == mon).SumAsync(s => s.Ton);
    private static async Task<decimal?> Von(AppDbContext db, int mon) => await db.PosProducts.AsNoTracking().Where(p => p.Id == mon).Select(p => p.GiaVon).FirstAsync();

    [Theory]
    [InlineData("24", 24)]
    [InlineData(" 1.200 ", 1200)]
    [InlineData("0", 0)]
    [InlineData("2,5", null)]
    [InlineData("1.5", null)]
    [InlineData("-3", null)]
    [InlineData("999999", null)]
    [InlineData("", null)]
    public void Quantity_never_reads_decimals_as_thousands(string s, int? so) => Assert.Equal(so, PosStockRules.ParseQty(s));

    [Fact]
    public void Average_cost_and_its_undo()
    {
        Assert.Equal(5500, PosStockRules.Average(10, 5000, 10, 6000));
        Assert.Equal(6000, PosStockRules.Average(-4, 5000, 10, 6000));
        Assert.Equal(6000, PosStockRules.Average(10, null, 10, 6000));
        Assert.Equal(5000, PosStockRules.Undo(20, 5500, 10, 6000));
        Assert.Equal(5500, PosStockRules.Undo(8, 5500, 10, 6000));   // đã bán gần hết: giữ giá
    }

    [Fact]
    public async Task Purchase_adds_stock_averages_cost_and_records_the_expense()
    {
        var (db, st, nuoc, _) = await SeedAsync();
        await using var _d = db;
        Assert.True((await Nhap(db, st, nuoc, 24, 96000)).Ok);
        var r = await Nhap(db, st, nuoc, 24, 120000);
        Assert.True(r.Ok, r.Error);
        Assert.Equal(48, await Ton(db, nuoc));
        Assert.Equal(4500, await Von(db, nuoc));
        Assert.True(await db.PosProducts.Where(p => p.Id == nuoc).Select(p => p.TheoDoiKho).FirstAsync());
        Assert.Equal(216000, await db.CashEntries.Where(c => c.DanhMuc == CashCategory.NhapHang && c.Loai == CashKind.Chi && c.StationId == st.Id).SumAsync(c => c.SoTien));

        Assert.True((await PosInventory.CancelPurchaseAsync(db, r.Value!.Id, "Lan")).Ok);
        Assert.False((await PosInventory.CancelPurchaseAsync(db, r.Value!.Id, "Lan")).Ok);
        Assert.Equal((24, 4000m), (await Ton(db, nuoc), (await Von(db, nuoc))!.Value));
        Assert.Equal(96000, await db.CashEntries.SumAsync(c => c.SoTien));
    }

    [Fact]
    public async Task Purchase_refuses_bad_lines_and_other_sellers_products()
    {
        var (db, st, nuoc, _) = await SeedAsync();
        await using var _d = db;
        db.PosProducts.Add(new PosProduct { Id = 77, TenantId = Chu, Ten = "Món quán khác", Gia = 1000, ShopId = 9 });
        await db.SaveChangesAsync();
        Assert.False((await Nhap(db, st, nuoc, 0, 1000)).Ok);
        Assert.False((await Nhap(db, st, nuoc, 5, -1)).Ok);
        Assert.False((await Nhap(db, st, 77, 5, 1000)).Ok);
        Assert.False((await PosInventory.PurchaseAsync(db, Chu, st.Id, null, [new(nuoc, 1, 1), new(nuoc, 2, 1)], null, false, "Lan")).Ok);
        Assert.Empty(db.PosStockMoves);
        Assert.Empty(db.CashEntries);
    }

    [Fact]
    public async Task Paying_takes_stock_once_and_cancelling_returns_it_once()
    {
        var (db, st, nuoc, cf) = await SeedAsync();
        await using var _d = db;
        await Nhap(db, st, nuoc, 10, 40000, so: false);
        st = await db.Stations.FirstAsync();
        var s = Service();
        // Hai dòng cùng món (khác ghi chú) gộp thành một lần trừ; cà phê không theo dõi kho.
        var o = (await s.CreateAsync(db, st, null, PosCart.From([new(nuoc, 2), new(nuoc, 1, null, "lạnh"), new(cf, 1)]), PosOrderSource.TaiQuay, null, null, null)).Value!;
        Assert.Equal(10, await Ton(db, nuoc));   // chưa thu thì chưa trừ
        var r = await s.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.TienMat, "Lan");
        Assert.True(r.Ok, r.Error);
        await PosInventory.SellAsync(db, o.Id);
        Assert.Equal(7, await Ton(db, nuoc));
        Assert.Equal(-3, (await db.PosStockMoves.SingleAsync(m => m.Loai == PosStockKind.Ban)).SoLuong);
        Assert.Equal([4000m, 4000m, 8000m], (await db.PosOrderLines.OrderBy(l => l.Id).ToListAsync()).Select(l => l.GiaVon!.Value));

        Assert.True((await s.CancelAsync(db, o.Id, "Khách trả", Lan)).Ok);
        await PosInventory.ReturnAsync(db, o.Id, "Lan");
        await PosInventory.SellAsync(db, o.Id);
        Assert.Equal(10, await Ton(db, nuoc));
    }

    [Fact]
    public async Task Missed_deduction_is_caught_up()
    {
        var (db, st, nuoc, _) = await SeedAsync();
        await using var _d = db;
        await Nhap(db, st, nuoc, 10, 40000);
        PosOrder Don(string so, DateTime luc) => new()
        {
            TenantId = Chu, StationId = st.Id, SoHoaDon = so, TrangThai = PosOrderStatus.DaThanhToan, ThanhToanLuc = luc, TongTien = 10000,
            Lines = [new() { TenantId = Chu, ProductId = nuoc, TenMon = "Nước suối", DonGia = 10000, SoLuong = 1 }],
        };
        db.PosOrders.AddRange(Don("A", DateTime.Now.AddHours(-2)), Don("B", DateTime.Now));
        await db.SaveChangesAsync();
        await PosInventory.CatchUpAsync(db, st.Id, null);
        await PosInventory.CatchUpAsync(db, st.Id, null);
        Assert.Equal(9, await Ton(db, nuoc));   // đơn vừa thu xong để yêu cầu kia tự trừ
    }

    [Fact]
    public async Task Counting_keeps_sales_made_while_counting()
    {
        var (db, st, nuoc, cf) = await SeedAsync();
        await using var _d = db;
        await Nhap(db, st, nuoc, 10, 40000);
        // Mở trang thấy 10, đếm được 9; trong lúc đó bán (ghi hao) 2.
        Assert.False((await PosInventory.WasteAsync(db, Chu, st.Id, null, nuoc, 2, " ", "Lan")).Ok);
        Assert.False((await PosInventory.WasteAsync(db, Chu, st.Id, null, cf, 2, "Đổ", "Lan")).Ok);
        Assert.True((await PosInventory.WasteAsync(db, Chu, st.Id, null, nuoc, 2, "Đổ", "Lan")).Ok);
        var r = await PosInventory.CountAsync(db, Chu, st.Id, null, new Dictionary<int, (int, int)> { [nuoc] = (10, 9) }, null, "Lan");
        Assert.Equal(1, r.Value);
        Assert.Equal(7, await Ton(db, nuoc));
        Assert.False((await PosInventory.CountAsync(db, Chu, st.Id, null, new Dictionary<int, (int, int)> { [nuoc] = (7, -1) }, null, "Lan")).Ok);
        // Tồn luôn bằng tổng sổ kho.
        Assert.Equal(await Ton(db, nuoc), await db.PosStockMoves.SumAsync(m => m.SoLuong));
    }

    [Fact]
    public void Options_add_to_cost_only_when_the_dish_has_a_cost()
    {
        var g = new PosOptionGroup { Id = 1, Ten = "Topping", ChonNhieu = true, Options = [new() { Id = 5, Ten = "Trân châu", GiaVon = 1500 }] };
        var p = new PosProduct { Ten = "Trà", GiaVon = 6000, TuyChon = [new() { Group = g }] };
        Assert.Equal(7500, PosStockRules.CostOf(p, [5]));
        Assert.Equal(6000, PosStockRules.CostOf(p, null));
        p.GiaVon = null;
        Assert.Null(PosStockRules.CostOf(p, [5]));
    }

    // ── Báo cáo ──

    private static readonly DateTime Ngay = new(2026, 12, 31);

    private static PosOrder Don(DateTime luc, decimal tong, params (int? Id, string Ten, int Sl, decimal Gia, decimal? Von)[] xs) => new()
    {
        TrangThai = PosOrderStatus.DaThanhToan, ThanhToanLuc = luc, TongTien = tong, TienMat = tong, NguoiThu = "Lan", NguoiThuId = "u1",
        Lines = xs.Select((x, i) => new PosOrderLine { Id = i, ProductId = x.Id, TenMon = x.Ten, SoLuong = x.Sl, DonGia = x.Gia, GiaVon = x.Von }).ToList(),
    };

    [Fact]
    public void Report_spreads_discount_and_counts_profit_only_where_cost_is_known()
    {
        var p = PosSalesReports.Period("hom-nay", null, null, Ngay);
        var huy = Don(Ngay.AddHours(9), 99000, (1, "X", 1, 99000, null)); huy.TrangThai = PosOrderStatus.DaHuy;
        var r = PosSalesReports.Build(p,
        [
            Don(Ngay.AddHours(8), 27000, (1, "Cà phê", 1, 20000, 8000), (2, "Nước", 1, 10000, null)),   // giảm 10%
            Don(Ngay.AddHours(23.9), 20000, (1, "Cà phê đá", 1, 20000, 8000)),
            Don(Ngay.AddDays(1), 5000, (2, "Nước", 1, 5000, null)), huy,
        ], PosPeriodTotal.Empty, new Dictionary<int, string?> { [1] = "Cà phê" });
        Assert.Equal((2, 47000m), (r.Tong.SoDon, r.Tong.DoanhThu));
        Assert.Equal(r.Tong.DoanhThu, r.TheoMon.Sum(x => x.DoanhThu));
        Assert.Equal((38000m, 16000m, 22000m, 58), (r.TheoMon[0].DoanhThu, r.TheoMon[0].GiaVon, r.ToanBo.LaiGop, r.ToanBo.TyLeLai));
        Assert.False(r.TheoMon[1].CoVon);
        Assert.Equal(80, r.PhuVon);
        Assert.Equal(["Cà phê", "Khác"], r.TheoNhom.Select(x => x.Ten));
        Assert.Equal([8, 23], r.TheoGio.Select(x => x.Tu.Hour));
        Assert.Equal(47000, Assert.Single(r.TheoNguoiThu).DoanhThu);
        using var wb = new XLWorkbook(new MemoryStream(PosSalesReports.ToExcel(r, "Quầy")));
        Assert.Equal(6, wb.Worksheets.Count);
        Assert.Equal(38000, wb.Worksheet("Theo món").Cell(2, 3).GetDouble());
    }

    [Theory]
    [InlineData(10001, 3)]
    [InlineData(0, 2)]
    public void Net_lines_always_add_up_to_the_bill(int tong, int dong)
    {
        var o = Don(Ngay, tong, Enumerable.Range(1, dong).Select(i => ((int?)i, "M" + i, 1, 7000m, (decimal?)null)).ToArray());
        Assert.Equal(tong, PosSalesReports.Net(o).Sum(x => x.Tien));
    }

    [Fact]
    public void Periods()
    {
        var t = PosSalesReports.Period("thang-nay", null, null, Ngay);
        Assert.Equal((new DateTime(2026, 12, 1), new DateTime(2026, 11, 1), new DateTime(2026, 11, 30)), (t.Tu, t.TruocTu, t.TruocDen));
        t = PosSalesReports.Period(null, Ngay, Ngay.AddDays(-2), Ngay);
        Assert.Equal((3, Ngay.AddDays(-5), Ngay.AddDays(-3)), (t.SoNgay, t.TruocTu, t.TruocDen));
        t = PosSalesReports.Period(null, Ngay.AddYears(-5), Ngay, Ngay);
        Assert.Equal(PosSalesReports.MaxNgay, t.SoNgay);
        Assert.InRange(PosSalesReports.Build(t, [], PosPeriodTotal.Empty, new Dictionary<int, string?>()).TheoNgay.Count, 12, 13);
    }

    [Fact]
    public void Excel_menu_reads_cost_without_confusing_it_with_price()
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet();
        string[] h = ["Tên món", "Giá vốn", "Giá bán"];
        for (var i = 0; i < h.Length; i++) ws.Cell(1, i + 1).Value = h[i];
        ws.Cell(2, 1).Value = "Trà"; ws.Cell(2, 2).Value = "6.000"; ws.Cell(2, 3).Value = 15000;
        var ms = new MemoryStream(); wb.SaveAs(ms); ms.Position = 0;
        var row = Assert.Single(PosImport.Parse(ms).Rows);
        Assert.Null(row.Loi);
        Assert.Equal((15000m, 6000m), (row.Gia, row.GiaVon!.Value));
        var p = new PosProduct { GiaVon = 1 };
        PosImport.Apply(row, p, isNew: false);
        Assert.Equal(6000, p.GiaVon);
    }
}
