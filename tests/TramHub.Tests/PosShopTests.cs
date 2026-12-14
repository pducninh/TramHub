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

/// <summary>Quán tại trạm: quầy chủ trạm, quán của chủ trạm, quán của chủ khác — thực đơn tách riêng, nhân viên quán, đối soát điểm.</summary>
public class PosShopTests
{
    private readonly SystemDbFactory _dbf;
    private readonly WalletService _wallet;
    private readonly PosService _pos;
    private const int Chu = 1, Tram = 10, Khach = 5;
    private const int QuanCaPhe = 20, QuanCom = 21, QuanNghi = 22;          // cà phê chủ khác · cơm của chủ trạm · quán tạm nghỉ
    private const int MonQuay = 100, MonCaPhe = 101, MonCom = 102, MonNghi = 103;
    private const string NvCaPhe = "user-caphe";

    public PosShopTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbf = new SystemDbFactory(options);
        using var db = _dbf.Create();
        db.Tenants.Add(new Tenant { Id = Chu, Ten = "Chủ", EnablePos = true });
        db.Stations.Add(new Station { Id = Tram, TenantId = Chu, MaTram = "C.QUAN1", TenTram = "Trạm có quán" });
        db.Customers.Add(new Customer { Id = Khach, SoDienThoai = "0912345678" });
        db.PosShops.AddRange(
            new PosShop { Id = QuanCaPhe, TenantId = Chu, StationId = Tram, Ten = "Cà phê Gió", LaCuaChuTram = false, TichDiemMoiVnd = 5000 },
            new PosShop { Id = QuanCom, TenantId = Chu, StationId = Tram, Ten = "Cơm trạm", Loai = PosShopKind.DoAn, LaCuaChuTram = true, TichDiemMoiVnd = 0, NhanGoiMonTaiXe = false },
            new PosShop { Id = QuanNghi, TenantId = Chu, StationId = Tram, Ten = "Quán nghỉ", DangHoatDong = false });
        db.PosProducts.AddRange(
            new PosProduct { Id = MonQuay, TenantId = Chu, Ten = "Nước suối", Gia = 10000 },
            new PosProduct { Id = MonCaPhe, TenantId = Chu, ShopId = QuanCaPhe, Ten = "Bạc xỉu", Gia = 50000 },
            new PosProduct { Id = MonCom, TenantId = Chu, ShopId = QuanCom, Ten = "Cơm gà", Gia = 40000 },
            new PosProduct { Id = MonNghi, TenantId = Chu, ShopId = QuanNghi, Ten = "Món nghỉ", Gia = 30000 });
        db.PosShopStaffs.Add(new PosShopStaff { TenantId = Chu, ShopId = QuanCaPhe, UserId = NvCaPhe });
        db.PosSettings.Add(new PosSetting { TenantId = Chu, GiaTriMotDiemVnd = 100, TichDiemMoiVnd = 10000 });
        db.SaveChanges();
        _wallet = new WalletService(_dbf, TimeProvider.System);
        _pos = new PosService(_wallet, NullLogger<PosService>.Instance);
    }

    private async Task<Station> TramAsync(AppDbContext db) => await db.Stations.FirstAsync(s => s.Id == Tram);

    [Fact]
    public async Task Menu_is_separated_by_counter_and_shop()
    {
        await using var db = _dbf.Create();
        Assert.Equal([MonQuay], (await PosService.MenuAsync(db, Chu, Tram, null)).Select(p => p.Id));
        Assert.Equal([MonCaPhe], (await PosService.MenuAsync(db, Chu, Tram, QuanCaPhe)).Select(p => p.Id));
    }

    [Fact]
    public async Task Order_only_takes_products_of_its_own_active_shop()
    {
        await using var db = _dbf.Create();
        var st = await TramAsync(db);
        Assert.False((await _pos.CreateAsync(db, st, QuanCaPhe, new() { [MonCom] = 1 }, PosOrderSource.TaiQuay, null, null, null)).Ok);
        Assert.False((await _pos.CreateAsync(db, st, null, new() { [MonCaPhe] = 1 }, PosOrderSource.TaiQuay, null, null, null)).Ok);
        Assert.False((await _pos.CreateAsync(db, st, QuanNghi, new() { [MonNghi] = 1 }, PosOrderSource.TaiQuay, null, null, null)).Ok);

        var ok = await _pos.CreateAsync(db, st, QuanCaPhe, new() { [MonCaPhe] = 2 }, PosOrderSource.TaiQuay, null, null, null);
        Assert.True(ok.Ok, ok.Error);
        Assert.Equal(QuanCaPhe, ok.Value!.ShopId);
        Assert.Equal(100000, ok.Value.TongTien);
    }

    [Fact]
    public async Task Shop_earn_rate_overrides_setting_and_zero_means_no_points()
    {
        await using var db = _dbf.Create();
        var st = await TramAsync(db);
        var caPhe = (await _pos.CreateAsync(db, st, QuanCaPhe, new() { [MonCaPhe] = 1 }, PosOrderSource.TaiQuay, null, null, null)).Value!;
        var r1 = await _pos.PayAsync(db, caPhe.Id, 0, Khach, null, PosMoneyMethod.TienMat, "NV");
        Assert.True(r1.Ok, r1.Error);
        Assert.Equal(10, r1.Value!.SoDiemCong); // 50.000 / 5.000 (mức riêng của quán)

        var com = (await _pos.CreateAsync(db, st, QuanCom, new() { [MonCom] = 1 }, PosOrderSource.TaiQuay, null, null, null)).Value!;
        var r2 = await _pos.PayAsync(db, com.Id, 0, Khach, null, PosMoneyMethod.TienMat, "NV");
        Assert.True(r2.Ok, r2.Error);
        Assert.Equal(0, r2.Value!.SoDiemCong);  // quán tắt cộng điểm

        var quay = (await _pos.CreateAsync(db, st, null, new() { [MonQuay] = 2 }, PosOrderSource.TaiQuay, null, null, null)).Value!;
        var r3 = await _pos.PayAsync(db, quay.Id, 0, Khach, null, PosMoneyMethod.TienMat, "NV");
        Assert.Equal(2, r3.Value!.SoDiemCong); // 20.000 / 10.000 (cấu hình chung)
    }

    [Fact]
    public async Task Sellers_depend_on_who_is_looking()
    {
        await using var db = _dbf.Create();
        var st = new List<Station> { await TramAsync(db) };
        static string Keys(List<PosSeller> l) => string.Join(",", l.Select(s => s.ShopId?.ToString() ?? "quay"));

        Assert.Equal("quay,20,21", Keys(await PosSellers.ListAsync(db, st, PosViewer.ChuTram)));
        Assert.Equal("quay,21", Keys(await PosSellers.ListAsync(db, st, PosViewer.NhanVienTram)));   // không bán hộ quán chủ khác
        Assert.Equal("20", Keys(await PosSellers.ListAsync(db, st, PosViewer.NhanVienQuan, NvCaPhe))); // chỉ quán của mình
        Assert.Equal("", Keys(await PosSellers.ListAsync(db, st, PosViewer.NhanVienQuan, "nguoi-la")));
        Assert.Equal("quay,20", Keys(await PosSellers.ListAsync(db, st, PosViewer.KhachGoiMon)));     // quán cơm không nhận gọi món tại xe
    }

    [Fact]
    public void Max_points_follow_shop_policy()
    {
        Assert.Equal(455, PosShopRules.MaxPoints(null, 45500, 100));                                        // quầy: trả hết bằng điểm
        Assert.Equal(0, PosShopRules.MaxPoints(new PosShop { NhanTraBangDiem = false }, 45500, 100));       // quán không nhận điểm
        Assert.Equal(136, PosShopRules.MaxPoints(new PosShop { TraDiemToiDaPhanTram = 30 }, 45500, 100));   // 30% = 13.650 đ → 136 điểm
        Assert.True(PosShopRules.CanClose(new DateTime(2026, 11, 1), new DateTime(2026, 12, 1)));
        Assert.False(PosShopRules.CanClose(new DateTime(2026, 12, 1), new DateTime(2026, 12, 31)));
    }

    [Fact]
    public async Task Shop_point_policy_is_enforced_when_paying()
    {
        await _wallet.EarnAsync(Khach, Chu, 1000, SourceModule.Loyalty, "SAC-1");
        await using var db = _dbf.Create();
        var shop = await db.PosShops.FirstAsync(s => s.Id == QuanCaPhe);
        shop.TraDiemToiDaPhanTram = 50;
        await db.SaveChangesAsync();
        var st = await TramAsync(db);

        var o = (await _pos.CreateAsync(db, st, QuanCaPhe, new() { [MonCaPhe] = 1 }, PosOrderSource.TaiQuay, null, null, null)).Value!;
        var r = await _pos.PayAsync(db, o.Id, 400, Khach, null, PosMoneyMethod.TienMat, "NV");
        Assert.True(r.Ok, r.Error);
        Assert.Equal(250, r.Value!.SoDiemTru);          // 50% của 50.000 đ = 25.000 đ = 250 điểm
        Assert.Equal(25000, r.Value.TienTruBangDiem);
        Assert.Equal(25000, r.Value.TienMat);

        shop.NhanTraBangDiem = false;
        await db.SaveChangesAsync();
        var o2 = (await _pos.CreateAsync(db, st, QuanCaPhe, new() { [MonCaPhe] = 1 }, PosOrderSource.TaiQuay, null, null, null)).Value!;
        Assert.False((await _pos.PayAsync(db, o2.Id, 10, Khach, null, PosMoneyMethod.TienMat, "NV")).Ok);
        Assert.Equal(1000 - 250 + 5, await _wallet.GetAvailableAsync(Khach, Chu)); // + 5 điểm cộng cho 25.000 đ tiền mặt
    }

    [Fact]
    public void Gifts_redeemed_at_shop_are_paid_by_station_owner()
    {
        var shop = new PosShop { Id = QuanCaPhe, Ten = "Cà phê Gió" };
        var k = PosShopRules.Settle(shop, [], 100, soQua: 3, tienQua: 45000);
        Assert.Equal(3, k.SoQua);
        Assert.Equal(45000, k.ChuTramTraQuan);
    }

    [Fact]
    public void Settlement_nets_points_spent_against_points_earned()
    {
        var shop = new PosShop { Id = QuanCaPhe, Ten = "Cà phê Gió" };
        var orders = new List<PosOrder>
        {
            new() { ShopId = QuanCaPhe, TrangThai = PosOrderStatus.DaThanhToan, TongTien = 50000, SoDiemTru = 200, TienTruBangDiem = 20000, TienMat = 30000, SoDiemCong = 6 },
            new() { ShopId = QuanCaPhe, TrangThai = PosOrderStatus.DaThanhToan, TongTien = 40000, ChuyenKhoan = 40000, SoDiemCong = 8 },
            new() { ShopId = QuanCaPhe, TrangThai = PosOrderStatus.DaHuy, TongTien = 99000, TienTruBangDiem = 99000 },
            new() { ShopId = QuanCom, TrangThai = PosOrderStatus.DaThanhToan, TongTien = 70000, TienTruBangDiem = 70000 },
        };
        var k = PosShopRules.Settle(shop, orders, 100);
        Assert.Equal(2, k.SoDon);
        Assert.Equal(90000, k.DoanhThu);
        Assert.Equal(70000, k.TienKhachTra);
        Assert.Equal(20000, k.TienTruBangDiem);
        Assert.Equal(14, k.DiemCong);
        Assert.Equal(1400, k.TienDiemCong);
        Assert.Equal(18600, k.ChuTramTraQuan);

        Assert.True(PosShopRules.BelongsToOwner(null));
        Assert.True(PosShopRules.BelongsToOwner(new PosShop { LaCuaChuTram = true }));
        Assert.False(PosShopRules.BelongsToOwner(shop));
    }
}
