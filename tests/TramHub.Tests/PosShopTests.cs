using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Data.Reports;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Quán tại trạm: quầy chủ trạm, quán của chủ trạm, quán của chủ khác — thực đơn tách riêng, nhân viên quán, đối soát điểm.</summary>
public class PosShopTests
{
    private readonly SystemDbFactory _dbf;
    private readonly DbContextOptions<AppDbContext> _options;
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
        _options = options;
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
    public void Checkout_never_sends_independent_shop_money_to_station_owner()
    {
        var setting = new PosSetting { BankBin = "970436", BankAccountNo = "0011 22", BankAccountName = "CHU TRAM", KhoGiayMm = 58, TuInHoaDon = true };
        var ruaXe = new PosBankAccount("970422", "999", "CHU TRAM");

        var quay = PosShopRules.Checkout(null, setting, "Trạm A", ruaXe);
        Assert.Equal("Trạm A", quay.TenNoiBan);
        Assert.Equal(("970436", "001122"), (quay.Bank!.Bin, quay.Bank.AccountNo));
        Assert.Equal(58, quay.KhoGiayMm);
        Assert.True(quay.TuInHoaDon);

        // Quầy chưa nhập tài khoản → tài khoản rửa xe của chủ trạm.
        Assert.Equal("970422", PosShopRules.Checkout(null, new PosSetting(), "Trạm A", ruaXe).Bank!.Bin);

        // Quán của chủ trạm chưa nhập → tài khoản chung; cấu hình in của riêng quán.
        var quanChu = PosShopRules.Checkout(new PosShop { Ten = "Cơm", LaCuaChuTram = true, KhoGiayMm = 0, InPhieuBep = true }, setting, "Trạm A", ruaXe);
        Assert.Equal("970436", quanChu.Bank!.Bin);
        Assert.Equal(80, quanChu.KhoGiayMm);   // giá trị lạ → 80 mm
        Assert.True(quanChu.InPhieuBep);
        Assert.False(quanChu.TuInHoaDon);

        // Quán chủ khác chưa nhập tài khoản → KHÔNG có QR (không lấy tài khoản chủ trạm).
        Assert.Null(PosShopRules.Checkout(new PosShop { Ten = "Gió" }, setting, "Trạm A", ruaXe).Bank);
        var quanKhac = PosShopRules.Checkout(new PosShop { Ten = "Gió", BankBin = "970415", BankAccountNo = "777" }, setting, "Trạm A", ruaXe);
        Assert.Equal(("Gió", "970415"), (quanKhac.TenNoiBan, quanKhac.Bank!.Bin));

        // BIN sai → coi như chưa có.
        Assert.Null(PosShopRules.BankOf(new PosSetting { BankBin = "97A436", BankAccountNo = "1" }));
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

    // ------------------------------------------------------------ chốt ca & sổ chi của quán đối tác

    private static readonly PosActor Nv = new("Nhân viên Gió", NvCaPhe);

    private static PosOrder DaThu(string so, int? quan, decimal tienMat, DateTime luc, string nguoi = NvCaPhe, decimal ck = 0) => new()
    {
        TenantId = Chu, StationId = Tram, ShopId = quan, SoHoaDon = so, TrangThai = PosOrderStatus.DaThanhToan, TienMat = tienMat, ChuyenKhoan = ck,
        TongTien = tienMat + ck, NguoiThuId = nguoi, NguoiThu = nguoi, TaoLuc = luc, ThanhToanLuc = luc,
    };

    [Fact]
    public async Task Partner_shop_shift_is_separate_from_station_owner()
    {
        await using var db = new AppDbContext(_options, new FixedTenantContext(Chu));
        var now = DateTime.Now;
        (await db.PosShops.FirstAsync(s => s.Id == QuanCaPhe)).ChotCaTu = now.AddHours(-5);
        db.PosOrders.AddRange(DaThu("A", QuanCaPhe, 100000, now), DaThu("CU", QuanCaPhe, 900000, now.AddDays(-9)),
            DaThu("B", QuanCom, 40000, now), DaThu("C", null, 10000, now), DaThu("D", QuanCaPhe, 7000, now, "khac"));
        await db.SaveChangesAsync();

        Assert.Equal(50000, (await CashShifts.HoldersAsync(db, NvCaPhe)).Single().PhaiNop);              // của chủ trạm
        Assert.Equal(100000, (await CashShifts.HoldersAsync(db, NvCaPhe, default, QuanCaPhe)).Single().PhaiNop); // bỏ đơn trước mốc
        Assert.Empty(await CashShifts.HoldersAsync(db, null, default, QuanCom));                          // quán của chủ trạm không có chốt ca riêng

        Assert.False((await CashShifts.SpendAsync(db, QuanCaPhe, PosExpenseKind.NguyenLieu, 100001, "Đá", Nv, now)).Ok);
        Assert.False((await CashShifts.SpendAsync(db, QuanCaPhe, PosExpenseKind.NguyenLieu, 30000, " ", Nv, now)).Ok);
        Assert.False((await CashShifts.SpendAsync(db, QuanCaPhe, PosExpenseKind.NguyenLieu, 30000, "Đá", new PosActor("?"), now)).Ok);
        var chi = await CashShifts.SpendAsync(db, QuanCaPhe, PosExpenseKind.NguyenLieu, 30000, "Đá", Nv, now);
        Assert.True(chi.Ok, chi.Error);

        Assert.False((await CashShifts.SubmitAsync(db, NvCaPhe, "A", 100000, 100000, null, null, now, default, QuanCaPhe)).Ok);   // số cũ
        var nop = await CashShifts.SubmitAsync(db, NvCaPhe, "A", 70000, 70000, null, null, now, default, QuanCaPhe);
        Assert.True(nop.Ok, nop.Error);
        Assert.Equal((QuanCaPhe, 70000m), (nop.Value!.QuanId, nop.Value.TienHeThong));
        Assert.Empty(await CashShifts.HoldersAsync(db, NvCaPhe, default, QuanCaPhe));
        Assert.Equal(50000, (await CashShifts.HoldersAsync(db, NvCaPhe)).Single().PhaiNop);              // tiền chủ trạm còn nguyên
        Assert.Equal(1, (await PosLive.LoadAsync(db, Tram, QuanCaPhe, now)).ChotCaChoNhan);

        Assert.False((await PosShopBooks.DeleteAsync(db, QuanCaPhe, chi.Value!.Id, false, Nv, now)).Ok);  // đã trừ khi chốt ca
        Assert.False((await CashShifts.ConfirmAsync(db, nop.Value.Id, 70000, null, "Chủ trạm", now)).Ok); // chủ trạm không nhận thay được
        Assert.False((await CashShifts.ConfirmAsync(db, nop.Value.Id, 70000, null, "X", now, default, QuanCom)).Ok);
        Assert.True((await CashShifts.ConfirmAsync(db, nop.Value.Id, 70000, null, "Quản lý", now, default, QuanCaPhe)).Ok);
    }

    [Fact]
    public async Task Shift_cannot_close_when_spending_exceeds_cash()
    {
        await using var db = _dbf.Create();
        var now = DateTime.Now;
        var don = DaThu("A", QuanCaPhe, 50000, now);
        db.PosOrders.Add(don);
        await db.SaveChangesAsync();
        Assert.True((await CashShifts.SpendAsync(db, QuanCaPhe, PosExpenseKind.Khac, 50000, "Ly giấy", Nv, now)).Ok);
        don.TrangThai = PosOrderStatus.DaHuy;
        await db.SaveChangesAsync();
        Assert.False((await CashShifts.SubmitAsync(db, NvCaPhe, "A", -50000, 0, "x", null, now, default, QuanCaPhe)).Ok);
    }

    [Fact]
    public async Task Partner_book_counts_cash_in_out_once()
    {
        await using var db = _dbf.Create();
        var now = DateTime.Now;
        db.PosOrders.AddRange(DaThu("A", QuanCaPhe, 300000, now, ck: 200000), DaThu("B", QuanCom, 999000, now), DaThu("C", QuanCaPhe, 5000, now.AddMonths(-2)));
        db.PosPurchases.AddRange(new PosPurchase { TenantId = Chu, StationId = Tram, ShopId = QuanCaPhe, TongTien = 80000, Luc = now },
            new PosPurchase { TenantId = Chu, StationId = Tram, ShopId = QuanCaPhe, TongTien = 70000, Luc = now, HuyLuc = now });
        db.PosShopPayouts.Add(new PosShopPayout { TenantId = Chu, ShopId = QuanCaPhe, Thang = now.Date.AddMonths(-1), SoTien = -20000, ChotLuc = now });
        await db.SaveChangesAsync();

        Assert.True((await PosShopBooks.AddAsync(db, QuanCaPhe, PosExpenseKind.NhanCong, 100000, now, null, false, Nv, now)).Ok);
        var sai = (await PosShopBooks.AddAsync(db, QuanCaPhe, PosExpenseKind.Khac, 1000, now, null, false, Nv, now)).Value!;
        Assert.False((await PosShopBooks.DeleteAsync(db, QuanCaPhe, sai.Id, true, Nv, now)).Ok);   // nhân viên không xóa khoản của quản lý
        Assert.False((await PosShopBooks.DeleteAsync(db, QuanCom, sai.Id, false, Nv, now)).Ok);
        Assert.True((await PosShopBooks.DeleteAsync(db, QuanCaPhe, sai.Id, false, Nv, now)).Ok);
        Assert.False((await PosShopBooks.AddAsync(db, QuanCom, PosExpenseKind.Khac, 1000, now, null, false, Nv, now)).Ok);          // quán của chủ trạm
        Assert.False((await PosShopBooks.AddAsync(db, QuanCaPhe, PosExpenseKind.Khac, 1000, now.AddDays(1), null, false, Nv, now)).Ok);

        var b = await PosShopBooks.LoadAsync(db, QuanCaPhe, now);
        Assert.Equal((500000m, -20000m, 180000m, 300000m), (b.TienBan, b.DoiSoat, b.Chi, b.ConLai));
        Assert.Equal((3, 1), (b.Dong.Count, b.Dong.Count(d => d.DaXoa)));
        Assert.Empty(db.CashEntries);   // không đụng sổ của chủ trạm
    }
}
