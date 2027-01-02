using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Gọi món tại bàn: ai gọi món gì, gộp / thu riêng, chuyển bàn, bỏ món, hai máy cùng xử lý.</summary>
public class PosTableTests
{
    private readonly SystemDbFactory _dbf;
    private readonly WalletService _wallet;
    private readonly PosService _pos;
    private const int Chu = 1, Tram = 10, Quan = 20, CaPhe = 100, Tra = 101, Ban1 = 1, Ban2 = 2, BanQuan = 3, Khach = 5;

    public PosTableTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
        _dbf = new SystemDbFactory(options);
        using var db = _dbf.Create();
        db.Tenants.Add(new Tenant { Id = Chu, Ten = "Chủ", EnablePos = true });
        db.Stations.Add(new Station { Id = Tram, TenantId = Chu, MaTram = "C.BAN1", TenTram = "Trạm" });
        db.Customers.Add(new Customer { Id = Khach, SoDienThoai = "0912345678" });
        db.PosShops.Add(new PosShop { Id = Quan, TenantId = Chu, StationId = Tram, Ten = "Quán A" });
        db.PosProducts.AddRange(
            new PosProduct { Id = CaPhe, TenantId = Chu, Ten = "Cà phê", Gia = 25000 },
            new PosProduct { Id = Tra, TenantId = Chu, Ten = "Trà", Gia = 10000 },
            new PosProduct { Id = 102, TenantId = Chu, Ten = "Phở", Gia = 40000, ShopId = Quan });
        db.PosTables.AddRange(
            new PosTable { Id = Ban1, TenantId = Chu, StationId = Tram, Ten = "Bàn 1", Ma = "maban1" },
            new PosTable { Id = Ban2, TenantId = Chu, StationId = Tram, Ten = "Bàn 2", Ma = "maban2" },
            new PosTable { Id = BanQuan, TenantId = Chu, StationId = Tram, ShopId = Quan, Ten = "Bàn 1", Ma = "maban3" });
        // Tắt gọi món ra xe: bàn vẫn nhận đơn.
        db.PosSettings.Add(new PosSetting { TenantId = Chu, GiaTriMotDiemVnd = 1000, TichDiemMoiVnd = 10000, ChoGoiMonTaiXe = false });
        db.SaveChanges();
        _wallet = new WalletService(_dbf, TimeProvider.System);
        _pos = new PosService(_wallet, NullLogger<PosService>.Instance);
    }

    private async Task<ServiceResult<PosOrder>> Goi(string? ten, int mon, int sl = 1, int ban = Ban1, string? ghiChu = null, int? shop = null)
    {
        await using var db = _dbf.Create();
        var st = await db.Stations.FirstAsync();
        var b = await db.PosTables.AsNoTracking().FirstAsync(t => t.Id == ban);
        return await _pos.CreateAsync(db, st, shop, new() { [mon] = sl }, PosOrderSource.TaiBan, null, null, ghiChu, default, b, ten);
    }

    [Fact]
    public void Names_and_codes()
    {
        Assert.Equal(["Bàn 3", "Bàn 4"], PosTableRules.Names(" ", 3, 4));
        Assert.Equal(["Phòng VIP 1"], PosTableRules.Names("Phòng  VIP", 1, 1));
        Assert.Empty(PosTableRules.Names("Bàn", 5, 4));
        Assert.Empty(PosTableRules.Names("Bàn", 0, 4));
        Assert.Empty(PosTableRules.Names("Bàn", 1, PosTableRules.MaxBan + 1));
        Assert.Matches("^[a-z2-9]{10}$", PosTableRules.NewCode());
        Assert.NotEqual(PosTableRules.NewCode(), PosTableRules.NewCode());
    }

    [Fact]
    public async Task Order_keeps_table_and_person_and_requires_a_name()
    {
        Assert.False((await Goi("  ", CaPhe)).Ok);
        var o = (await Goi("  Lan  Anh ", CaPhe, 2)).Value!;
        Assert.Equal("Lan Anh", o.TenKhach);
        Assert.Equal("Bàn 1", o.ViTri);
        Assert.Equal(Ban1, o.TableId);
        Assert.Equal("Lan Anh", o.Lines.Single().NguoiGoi);
        Assert.Equal(PosServeState.MoiGoi, PosTableRules.ServeState(o));
    }

    [Fact]
    public async Task Table_of_other_shop_or_deleted_is_rejected()
    {
        Assert.False((await Goi("Lan", CaPhe, ban: BanQuan)).Ok);
        Assert.True((await Goi("Lan", 102, ban: BanQuan, shop: Quan)).Ok);
        await using (var db = _dbf.Create()) { (await db.PosTables.FirstAsync(t => t.Id == Ban1)).DangDung = false; await db.SaveChangesAsync(); }
        Assert.False((await Goi("Lan", CaPhe)).Ok);
        await using var db2 = _dbf.Create();
        Assert.Null(await PosTableBoard.FindAsync(db2, "maban1", DateTime.Now));
    }

    [Fact]
    public async Task Qr_lookup_finds_seller_even_when_car_ordering_is_off()
    {
        await using var db = _dbf.Create();
        Assert.Null(await PosService.OrderableStationAsync(db, "C.BAN1", DateTime.Now));
        var a = await PosTableBoard.FindAsync(db, "MABAN1", DateTime.Now);
        Assert.Null(a!.NguoiBan.ShopId);
        Assert.Equal(Quan, (await PosTableBoard.FindAsync(db, "maban3", DateTime.Now))!.NguoiBan.ShopId);
        Assert.Null(await PosTableBoard.FindAsync(db, "sai", DateTime.Now));
    }

    [Fact]
    public async Task Board_shows_who_ordered_what_until_paid()
    {
        var a = (await Goi("Lan", CaPhe)).Value!;
        await Goi("Nam", Tra);
        await Goi("Quán khác", 102, ban: BanQuan, shop: Quan);
        await using var db = _dbf.Create();
        var b = await PosTableBoard.LoadAsync(db, Tram, null, DateTime.Today);
        Assert.Equal(["Lan", "Nam"], b.CanLam.Select(o => o.TenKhach));
        var t = b.Ban.Single(x => x.Ban.Id == Ban1);
        Assert.Equal(PosTableState.CoDonMoi, t.TrangThai);
        Assert.Equal(35000, t.ConPhaiThu);
        Assert.Equal(PosTableState.Trong, b.Ban.Single(x => x.Ban.Id == Ban2).TrangThai);

        await PosService.ServedAsync(db, a.Id);
        b = await PosTableBoard.LoadAsync(db, Tram, null, DateTime.Today);
        Assert.Equal("Nam", b.CanLam.Single().TenKhach);
        Assert.Equal(2, b.Ban.Single(x => x.Ban.Id == Ban1).Don.Count);
    }

    [Fact]
    public async Task Prepaid_order_stays_on_board_until_served()
    {
        var a = (await Goi("Lan", CaPhe)).Value!;
        await using var db = _dbf.Create();
        Assert.True((await _pos.PayAsync(db, a.Id, 0, null, null, PosMoneyMethod.TienMat, "NV", daMangRa: false)).Ok);
        var b = await PosTableBoard.LoadAsync(db, Tram, null, DateTime.Today);
        Assert.Equal(a.Id, b.CanLam.Single().Id);
        Assert.Equal(0, b.Ban.Single(x => x.Ban.Id == Ban1).ConPhaiThu);
        Assert.True((await PosService.ServedAsync(db, a.Id)).Ok);
        b = await PosTableBoard.LoadAsync(db, Tram, null, DateTime.Today);
        Assert.Empty(b.CanLam);
        Assert.Equal(PosTableState.ChoDon, b.Ban.Single(x => x.Ban.Id == Ban1).TrangThai);   // khách còn ngồi
        Assert.True((await PosTableBoard.ClearAsync(db, Ban1, DateTime.Today)).Ok);
        b = await PosTableBoard.LoadAsync(db, Tram, null, DateTime.Today);
        Assert.Equal(PosTableState.Trong, b.Ban.Single(x => x.Ban.Id == Ban1).TrangThai);
    }

    private static async Task<PosTableView> Xem(AppDbContext db, int ban, DateTime? luc = null) =>
        (await PosTableBoard.LoadAsync(db, Tram, null, DateTime.Today, default, luc)).Ban.Single(x => x.Ban.Id == ban);

    [Fact]
    public async Task Seated_table_is_occupied_until_cleared_or_forgotten()
    {
        await using var db = _dbf.Create();
        var ngoi = DateTime.Now.AddMinutes(-20);
        await PosTableBoard.SeatAsync(db, Ban2, ngoi);
        await PosTableBoard.SeatAsync(db, Ban2, DateTime.Now);   // bấm lại: giữ giờ cũ
        var t = await Xem(db, Ban2);
        Assert.Equal((PosTableState.ChoGoiMon, ngoi), (t.TrangThai, t.CoKhachTu));

        await Goi("Lan", CaPhe, ban: Ban2);   // gọi món sau khi ngồi: giờ ngồi không đổi
        await using var db2 = _dbf.Create();
        Assert.Equal(ngoi, (await Xem(db2, Ban2)).CoKhachTu);
        Assert.Equal(PosTableState.Trong, (await Xem(db2, Ban1)).TrangThai);

        await PosTableBoard.SeatAsync(db2, Ban1, DateTime.Now);
        Assert.Equal(PosTableState.Trong, (await Xem(db2, Ban1, DateTime.Now.AddHours(PosTableRules.GioTuTrong + 1))).TrangThai);
    }

    [Fact]
    public async Task Table_with_unpaid_or_unserved_order_cannot_be_cleared()
    {
        var a = (await Goi("Lan", CaPhe)).Value!;
        await using var db = _dbf.Create();
        Assert.False((await PosTableBoard.ClearAsync(db, Ban1, DateTime.Today)).Ok);
        Assert.True((await _pos.PayAsync(db, a.Id, 0, null, null, PosMoneyMethod.TienMat, "NV", daMangRa: false)).Ok);
        Assert.False((await PosTableBoard.ClearAsync(db, Ban1, DateTime.Today)).Ok);
        await PosService.ServedAsync(db, a.Id);
        Assert.True((await PosTableBoard.ClearAsync(db, Ban1, DateTime.Today)).Ok);
    }

    [Fact]
    public async Task Moving_guests_moves_seating_time_and_frees_old_table()
    {
        await using var db = _dbf.Create();
        var ngoi = DateTime.Now.AddMinutes(-30);
        await PosTableBoard.SeatAsync(db, Ban1, ngoi);
        await PosTableBoard.SeatAsync(db, Ban2, DateTime.Now);
        var b1 = await db.PosTables.FirstAsync(t => t.Id == Ban1);
        Assert.True((await PosService.MoveTableAsync(db, b1, Ban2)).Ok);   // chưa gọi món vẫn chuyển được
        Assert.Equal(PosTableState.Trong, (await Xem(db, Ban1)).TrangThai);
        Assert.Equal(ngoi, (await Xem(db, Ban2)).CoKhachTu);
        Assert.False((await PosService.MoveTableAsync(db, b1, Ban2)).Ok);
    }

    [Fact]
    public async Task Live_view_counts_only_this_seller_right_now()
    {
        var a = (await Goi("Lan", CaPhe, 2)).Value!;
        await Goi("Nam", Tra, ban: Ban2);
        await Goi("Quán khác", 102, ban: BanQuan, shop: Quan);
        await using var db = _dbf.Create();
        Assert.True((await _pos.PayAsync(db, a.Id, 0, null, null, PosMoneyMethod.TienMat, "NV")).Ok);
        db.PosOrders.Add(new PosOrder { TenantId = Chu, StationId = Tram, SoHoaDon = "CU", TrangThai = PosOrderStatus.DaThanhToan, TongTien = 7000, ChuyenKhoan = 7000,
            TaoLuc = DateTime.Today.AddHours(-3), ThanhToanLuc = DateTime.Today.AddHours(-3) });
        db.PosStocks.Add(new PosStock { TenantId = Chu, StationId = Tram, ProductId = Tra, Ton = 2 });
        (await db.PosProducts.FirstAsync(p => p.Id == Tra)).TheoDoiKho = true;
        await db.SaveChangesAsync();
        Assert.True((await PosService.SetSoldOutAsync(db, Chu, Tram, null, CaPhe, true, "NV")).Ok);

        var l = await PosLive.LoadAsync(db, Tram, null, DateTime.Now);
        Assert.Equal((1, 50000m, 50000m, 0m), (l.HomNay.SoDon, l.HomNay.DoanhThu, l.HomNay.TienMat, l.HomNay.ChuyenKhoan));
        Assert.Equal(7000, l.HomQua);
        Assert.Equal((1, 10000m), (l.SoDonChoThu, l.TienChoThu));
        Assert.Equal((2, 2, 1, 1), (l.TongBan, l.BanCoKhach, l.BanChoDon, l.DonCanLam));
        Assert.Equal(["Trà"], l.SapHet);
        Assert.Equal(1, l.BaoHetMon);

        var q = await PosLive.LoadAsync(db, Tram, Quan, DateTime.Now);
        Assert.Equal((0m, 40000m, 1, 0), (q.HomNay.DoanhThu, q.TienChoThu, q.BanCoKhach, q.BaoHetMon));
    }

    [Fact]
    public async Task Merge_collects_whole_table_once_and_keeps_names()
    {
        var a = (await Goi("Lan", CaPhe, 2, ghiChu: "ít đá")).Value!;
        var c = (await Goi("Nam", Tra)).Value!;
        await Goi("Bàn kia", Tra, ban: Ban2);
        await using (var db = _dbf.Create())
        {
            var r = await PosService.MergeTableAsync(db, Ban1);
            Assert.True(r.Ok, r.Error);
            Assert.Equal(a.Id, r.Value!.Id);
        }
        await using (var db = _dbf.Create())
        {
            var g = await db.PosOrders.Include(o => o.Lines).FirstAsync(o => o.Id == a.Id);
            Assert.Equal(60000, g.TongTien);
            Assert.Equal(["Lan", "Nam"], g.Lines.OrderBy(l => l.Id).Select(l => l.NguoiGoi));
            Assert.Equal("Lan, Nam", g.TenKhach);
            Assert.Equal("Lan: ít đá", g.GhiChu);
            var gop = await db.PosOrders.Include(o => o.Lines).FirstAsync(o => o.Id == c.Id);
            Assert.Equal(a.Id, gop.GopVaoId);
            Assert.Equal(PosOrderStatus.DaHuy, gop.TrangThai);
            Assert.Empty(gop.Lines);
            Assert.Equal(3, await db.PosOrderLines.CountAsync());
            Assert.True((await _pos.PayAsync(db, a.Id, 0, null, null, PosMoneyMethod.TienMat, "NV")).Ok);
            Assert.Equal(60000, (await db.PosOrders.Where(o => o.TableId == Ban1 && o.TrangThai == PosOrderStatus.DaThanhToan).ToListAsync()).Sum(o => o.TienMat));
            Assert.False((await PosService.MergeTableAsync(db, Ban1)).Ok);
        }
    }

    [Fact]
    public async Task Pay_refuses_when_total_changed_after_screen_opened()
    {
        var a = (await Goi("Lan", CaPhe)).Value!;
        await Goi("Nam", Tra);
        await using var db = _dbf.Create();
        await PosService.MergeTableAsync(db, Ban1);
        Assert.False((await _pos.PayAsync(db, a.Id, 0, null, null, PosMoneyMethod.TienMat, "NV", tongDaXem: 25000)).Ok);
        Assert.True((await _pos.PayAsync(db, a.Id, 0, null, null, PosMoneyMethod.TienMat, "NV", tongDaXem: 35000)).Ok);
    }

    [Fact]
    public async Task Order_paid_on_another_machine_is_not_overwritten_by_merge()
    {
        await Goi("Lan", CaPhe);
        var c = (await Goi("Nam", Tra)).Value!;
        await using var may1 = _dbf.Create();
        var cu = await may1.PosOrders.Include(o => o.Lines).Where(o => o.TableId == Ban1).ToListAsync();   // máy 1 đã đọc
        await using (var may2 = _dbf.Create())
            Assert.True((await _pos.PayAsync(may2, c.Id, 0, null, null, PosMoneyMethod.TienMat, "NV2")).Ok);
        PosTableRules.Merge(cu);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => may1.SaveChangesAsync());
        await using var db = _dbf.Create();
        Assert.Equal(PosOrderStatus.DaThanhToan, (await db.PosOrders.FirstAsync(o => o.Id == c.Id)).TrangThai);
    }

    [Fact]
    public async Task Points_are_returned_when_payment_loses_the_race()
    {
        await _wallet.EarnAsync(Khach, Chu, 30, SourceModule.Pos, "NAP-1");
        var a = (await Goi("Lan", CaPhe)).Value!;
        await using var may1 = _dbf.Create();
        await may1.PosOrders.Include(o => o.Lines).FirstAsync(o => o.Id == a.Id);   // máy 1 mở hóa đơn
        await using (var may2 = _dbf.Create()) Assert.True((await _pos.CancelAsync(may2, a.Id, "Khách đổi ý", new("NV2"))).Ok);
        var r = await _pos.PayAsync(may1, a.Id, 10, Khach, null, PosMoneyMethod.TienMat, "NV1");
        Assert.False(r.Ok);
        Assert.Equal(30, await _wallet.GetAvailableAsync(Khach, Chu));
    }

    [Fact]
    public async Task Move_table_only_within_same_seller()
    {
        await Goi("Lan", CaPhe);
        await using var db = _dbf.Create();
        var b1 = await db.PosTables.FirstAsync(t => t.Id == Ban1);
        Assert.False((await PosService.MoveTableAsync(db, b1, BanQuan)).Ok);
        Assert.False((await PosService.MoveTableAsync(db, b1, Ban1)).Ok);
        Assert.True((await PosService.MoveTableAsync(db, b1, Ban2)).Ok);
        var o = await db.PosOrders.AsNoTracking().SingleAsync();
        Assert.Equal(Ban2, o.TableId);
        Assert.Equal("Bàn 2", o.ViTri);
    }

    [Fact]
    public async Task Remove_line_recalculates_and_last_line_cancels()
    {
        PosOrder o;
        await using (var db = _dbf.Create())
        {
            var st = await db.Stations.FirstAsync();
            var b = await db.PosTables.FirstAsync(t => t.Id == Ban1);
            o = (await _pos.CreateAsync(db, st, null, new() { [CaPhe] = 1, [Tra] = 2 }, PosOrderSource.TaiQuay, null, null, null, default, b)).Value!;
        }
        Assert.NotNull(o.NhanDonLuc);   // nhân viên tự ghi: không cần "nhận đơn"
        await using var db2 = _dbf.Create();
        var r = await PosService.ReduceLineAsync(db2, o.Id, o.Lines.First(l => l.ProductId == CaPhe).Id, 1, "Hết món", new("NV"));
        Assert.Equal(20000, r.Value!.TongTien);
        r = await PosService.ReduceLineAsync(db2, o.Id, o.Lines.First(l => l.ProductId == Tra).Id, 2, "Hết món", new("NV"));
        Assert.Equal(PosOrderStatus.DaHuy, r.Value!.TrangThai);
    }

    [Fact]
    public async Task Too_many_open_orders_at_a_table_are_blocked()
    {
        for (var i = 0; i < PosTableRules.MaxDonMo; i++) Assert.True((await Goi("Lan", Tra)).Ok);
        Assert.False((await Goi("Lan", Tra)).Ok);
        Assert.True((await Goi("Lan", Tra, ban: Ban2)).Ok);
    }
}
