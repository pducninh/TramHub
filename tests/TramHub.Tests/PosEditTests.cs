using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Sửa đơn chưa thu: bớt món có dấu vết, thêm món, tách hóa đơn, trả hai cách, tiền thối, hết món.</summary>
public class PosEditTests
{
    private readonly SystemDbFactory _dbf;
    private readonly PosService _pos;
    private const int Chu = 1, Tram = 10, Tram2 = 11, CaPhe = 100, Tra = 101, Ban = 1;
    private static readonly PosActor Nv = new("Hoa", "u1");

    public PosEditTests()
    {
        _dbf = new SystemDbFactory(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);
        using var db = _dbf.Create();
        db.Tenants.Add(new Tenant { Id = Chu, Ten = "Chủ", EnablePos = true });
        db.Stations.AddRange(new Station { Id = Tram, TenantId = Chu, MaTram = "C.A", TenTram = "A" }, new Station { Id = Tram2, TenantId = Chu, MaTram = "C.B", TenTram = "B" });
        db.PosProducts.AddRange(new PosProduct { Id = CaPhe, TenantId = Chu, Ten = "Cà phê", Gia = 25000 }, new PosProduct { Id = Tra, TenantId = Chu, Ten = "Trà", Gia = 10000 });
        db.PosTables.Add(new PosTable { Id = Ban, TenantId = Chu, StationId = Tram, Ten = "Bàn 1", Ma = "ma1" });
        db.SaveChanges();
        _pos = new PosService(new WalletService(_dbf, TimeProvider.System), NullLogger<PosService>.Instance);
    }

    private async Task<PosOrder> Tao(Dictionary<int, int> cart, string? khach = null)
    {
        await using var db = _dbf.Create();
        var st = await db.Stations.FirstAsync(s => s.Id == Tram);
        var ban = khach == null ? null : await db.PosTables.AsNoTracking().FirstAsync();
        var r = await _pos.CreateAsync(db, st, null, cart, khach == null ? PosOrderSource.TaiQuay : PosOrderSource.TaiBan, null, null, null, default, ban, khach);
        Assert.True(r.Ok, r.Error);
        return r.Value!;
    }

    private async Task<PosOrder> Doc(long id)
    {
        await using var db = _dbf.Create();
        return await db.PosOrders.AsNoTracking().Include(o => o.Lines).FirstAsync(o => o.Id == id);
    }

    [Fact]
    public async Task Reducing_items_needs_a_reason_and_leaves_a_trace()
    {
        var o = await Tao(new() { [CaPhe] = 3, [Tra] = 1 });
        var cp = o.Lines.First(l => l.ProductId == CaPhe).Id;
        await using var db = _dbf.Create();
        Assert.False((await PosService.ReduceLineAsync(db, o.Id, cp, 1, "  ", Nv)).Ok);
        Assert.False((await PosService.ReduceLineAsync(db, o.Id, cp, 4, "Hết món", Nv)).Ok);
        Assert.False((await PosService.ReduceLineAsync(db, o.Id, cp, 0, "Hết món", Nv)).Ok);
        Assert.Empty(await db.PosVoids.ToListAsync());

        (await db.PosOrders.FirstAsync(x => x.Id == o.Id)).InTamTinhLuc = DateTime.Now;
        await db.SaveChangesAsync();
        Assert.True((await PosService.ReduceLineAsync(db, o.Id, cp, 2, "Khách đổi ý", Nv)).Ok);
        Assert.Equal(35000, (await Doc(o.Id)).TongTien);
        var v = await db.PosVoids.AsNoTracking().SingleAsync();
        Assert.Equal((PosVoidKind.BotMon, "2× Cà phê", 50000m, "Hoa", "u1", true, Chu), (v.Viec, v.Mon, v.SoTien, v.NguoiLam, v.NguoiLamId, v.SauTamTinh, v.TenantId));
    }

    [Fact]
    public async Task Cancelling_unpaid_or_paid_order_is_logged_once()
    {
        var a = await Tao(new() { [CaPhe] = 1 });
        var b = await Tao(new() { [Tra] = 2 });
        await using var db = _dbf.Create();
        Assert.False((await _pos.CancelAsync(db, a.Id, null, Nv)).Ok);
        Assert.Equal(PosOrderStatus.ChoThanhToan, (await Doc(a.Id)).TrangThai);
        Assert.True((await _pos.CancelAsync(db, a.Id, "Khách không nhận", Nv)).Ok);
        Assert.False((await _pos.CancelAsync(db, a.Id, "Khách không nhận", Nv)).Ok);
        Assert.True((await _pos.PayAsync(db, b.Id, 0, null, null, PosMoneyMethod.TienMat, "Hoa")).Ok);
        Assert.True((await _pos.CancelAsync(db, b.Id, "Nhân viên bấm nhầm", Nv)).Ok);
        var vs = await db.PosVoids.AsNoTracking().OrderBy(v => v.Id).ToListAsync();
        Assert.Equal([PosVoidKind.HuyDonChuaThu, PosVoidKind.HuyDonDaThu], vs.Select(v => v.Viec));
        var p = Assert.Single(PosEditRules.ByPerson(vs));
        Assert.Equal((2, 45000m, 0), (p.SoLan, p.SoTien, p.SauTamTinh));
    }

    [Fact]
    public async Task Change_on_order_paid_at_another_machine_is_rejected()
    {
        var o = await Tao(new() { [CaPhe] = 2 });
        await using var may1 = _dbf.Create();
        await may1.PosOrders.Include(x => x.Lines).FirstAsync(x => x.Id == o.Id);
        await using (var may2 = _dbf.Create()) Assert.True((await _pos.PayAsync(may2, o.Id, 0, null, null, PosMoneyMethod.TienMat, "NV2")).Ok);
        Assert.False((await PosService.ReduceLineAsync(may1, o.Id, o.Lines[0].Id, 1, "Hết món", Nv)).Ok);
        // CSDL trong bộ nhớ không hoàn tác dòng nhật ký khi lưu thất bại (SQL Server có) nên chỉ kiểm hóa đơn.
        var d = await Doc(o.Id);
        Assert.Equal((PosOrderStatus.DaThanhToan, 50000m, 50000m), (d.TrangThai, d.TongTien, d.TienMat));
    }

    [Fact]
    public async Task Add_items_only_to_unpaid_counter_order()
    {
        var o = await Tao(new() { [CaPhe] = 1 });
        await using var db = _dbf.Create();
        Assert.True((await PosService.AddItemsAsync(db, o.Id, new() { [CaPhe] = 1, [Tra] = 2 })).Ok);
        var d = await Doc(o.Id);
        Assert.Equal(70000, d.TongTien);
        Assert.Equal(2, d.Lines.Count);
        Assert.True((await _pos.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.TienMat, "NV")).Ok);
        Assert.False((await PosService.AddItemsAsync(db, o.Id, new() { [Tra] = 1 })).Ok);
        var b = await Tao(new() { [Tra] = 1 }, "Lan");
        Assert.False((await PosService.AddItemsAsync(db, b.Id, new() { [Tra] = 1 })).Ok);
    }

    [Fact]
    public async Task Split_keeps_total_table_and_kitchen_state()
    {
        var lan = await Tao(new() { [CaPhe] = 2 }, "Lan");
        await Tao(new() { [Tra] = 1 }, "Nam");
        await using var db = _dbf.Create();
        await PosService.ServedAsync(db, lan.Id);
        var gop = (await PosService.MergeTableAsync(db, Ban)).Value!;
        var tra = gop.Lines.First(l => l.ProductId == Tra).Id;
        var cp = gop.Lines.First(l => l.ProductId == CaPhe).Id;
        Assert.False((await PosService.SplitAsync(db, gop.Id, new Dictionary<long, int>())).Ok);
        Assert.False((await PosService.SplitAsync(db, gop.Id, new Dictionary<long, int> { [tra] = 1, [cp] = 2 })).Ok);
        Assert.False((await PosService.SplitAsync(db, gop.Id, new Dictionary<long, int> { [cp] = 3 })).Ok);
        Assert.False((await PosService.SplitAsync(db, gop.Id, new Dictionary<long, int> { [9999] = 1 })).Ok);

        var r = await PosService.SplitAsync(db, gop.Id, new Dictionary<long, int> { [tra] = 1, [cp] = 1 });
        Assert.True(r.Ok, r.Error);
        var (cu, moi) = (await Doc(gop.Id), await Doc(r.Value!.Id));
        Assert.Equal((25000m, 35000m), (cu.TongTien, moi.TongTien));
        Assert.Equal((1, 2), (cu.Lines.Sum(l => l.SoLuong), moi.Lines.Sum(l => l.SoLuong)));
        Assert.Equal("Lan", cu.TenKhach);
        Assert.Equal((Ban, "Bàn 1", cu.NhanDonLuc), (moi.TableId!.Value, moi.ViTri, moi.NhanDonLuc));
        Assert.NotEqual(cu.SoHoaDon, moi.SoHoaDon);
        Assert.Equal(3, await db.PosOrderLines.CountAsync());
    }

    [Fact]
    public async Task Pay_part_cash_part_transfer()
    {
        var o = await Tao(new() { [CaPhe] = 2 });
        await using var db = _dbf.Create();
        foreach (var sai in new decimal?[] { null, 0, -5, 50000, 60000 })
            Assert.False((await _pos.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.CaHai, "NV", tienMat: sai)).Ok);
        Assert.True((await _pos.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.CaHai, "NV", tienMat: 20000)).Ok);
        var d = await Doc(o.Id);
        Assert.Equal((20000m, 30000m), (d.TienMat, d.ChuyenKhoan));
    }

    [Fact]
    public async Task Change_is_calculated_and_short_cash_is_rejected()
    {
        var o = await Tao(new() { [CaPhe] = 1 });
        await using var db = _dbf.Create();
        Assert.False((await _pos.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.TienMat, "NV", khachDua: 20000)).Ok);
        Assert.True((await _pos.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.TienMat, "NV", khachDua: 100000)).Ok);
        var d = await Doc(o.Id);
        Assert.Equal((25000m, 75000m), (d.TienMat, d.TienThoi));   // thu 25.000, không phải 100.000
    }

    [Fact]
    public async Task Sold_out_blocks_ordering_at_that_station_only_until_next_morning()
    {
        await using var db = _dbf.Create();
        Assert.False((await PosService.SetSoldOutAsync(db, Chu, Tram, null, 999, true, "NV")).Ok);
        Assert.True((await PosService.SetSoldOutAsync(db, Chu, Tram, null, CaPhe, true, "NV")).Ok);
        Assert.True((await PosService.SetSoldOutAsync(db, Chu, Tram, null, CaPhe, true, "NV")).Ok);
        Assert.Equal([CaPhe], (await PosService.MenuAsync(db, Chu, Tram, null)).Where(p => p.HetMon).Select(p => p.Id));
        Assert.DoesNotContain(await PosService.MenuAsync(db, Chu, Tram2, null), p => p.HetMon);
        var st = await db.Stations.FirstAsync(s => s.Id == Tram);
        var r = await _pos.CreateAsync(db, st, null, new() { [CaPhe] = 1 }, PosOrderSource.TaiQuay, null, null, null);
        Assert.Contains("Cà phê", r.Error);

        (await db.PosSoldOuts.SingleAsync()).Den = DateTime.Now.AddMinutes(-1);   // sang ngày mới: tự bán lại
        await db.SaveChangesAsync();
        Assert.DoesNotContain(await PosService.MenuAsync(db, Chu, Tram, null), p => p.HetMon);
        Assert.True((await PosService.SetSoldOutAsync(db, Chu, Tram, null, CaPhe, false, "NV")).Ok);
        Assert.Empty(await db.PosSoldOuts.ToListAsync());
    }

    [Fact]
    public void Pure_rules()
    {
        var d = new DateTime(2026, 12, 31);
        Assert.Equal(d.AddDays(1).AddHours(4), PosEditRules.HetDen(d.AddHours(20)));
        Assert.Equal(d.AddHours(4), PosEditRules.HetDen(d.AddHours(1)));
        Assert.Null(PosEditRules.LyDo(" ", null));
        Assert.Equal("Khác: đổ ly", PosEditRules.LyDo("Khác", " đổ  ly "));
    }
}
