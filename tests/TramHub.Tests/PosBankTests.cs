using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Tự nhận tiền chuyển khoản bán hàng qua SePay: đủ tiền mới tự thu, không thu hai lần, không nhầm người bán.</summary>
public class PosBankTests
{
    private const int Chu = 1;
    private const string TkQuay = "111122223333", TkQuan = "999988887777";
    private readonly SystemDbFactory _dbf = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);
    private readonly PosService _pos;
    private readonly PosBankService _bank;
    private readonly Station _st = new() { TenantId = Chu, MaTram = "T1", TenTram = "Trạm 1" };
    private readonly PosProduct _mon = new() { TenantId = Chu, Ten = "Cà phê", Gia = 20000 };
    private readonly PosShop _quan = new() { TenantId = Chu, Ten = "Quán B", BankBin = "970422", BankAccountNo = TkQuan, SePayKhoaHash = PosBankRules.HashKey("khoa-quan") };
    private readonly PosProduct _monQuan;
    private readonly PosTable _ban = new() { TenantId = Chu, Ten = "Bàn 1", Ma = "abc" };
    private int _tx = 1;

    public PosBankTests()
    {
        _pos = new PosService(new WalletService(_dbf, TimeProvider.System), NullLogger<PosService>.Instance);
        _bank = new PosBankService(_dbf, _pos, NullLogger<PosBankService>.Instance);
        using var db = _dbf.Create();
        db.Tenants.Add(new Tenant { Id = Chu, Ten = "Chủ A", DangHoatDong = true, EnablePos = true });
        db.AddRange(_st, _mon);
        db.PosSettings.Add(new PosSetting { TenantId = Chu, BankBin = "970422", BankAccountNo = TkQuay, SePayKhoaHash = PosBankRules.HashKey("khoa-quay") });
        db.SaveChanges();
        (_quan.StationId, _ban.StationId) = (_st.Id, _st.Id);
        db.AddRange(_quan, _ban);
        db.SaveChanges();
        _monQuan = new PosProduct { TenantId = Chu, Ten = "Bánh mì", Gia = 15000, ShopId = _quan.Id, StationId = _st.Id };
        db.Add(_monQuan);
        db.SaveChanges();
    }

    private async Task<PosOrder> DonAsync(int sl = 1, bool quan = false, bool ban = false)
    {
        await using var db = _dbf.Create();
        var r = await _pos.CreateAsync(db, _st, quan ? _quan.Id : null, PosCart.From([new(quan ? _monQuan.Id : _mon.Id, sl)]), ban ? PosOrderSource.TaiBan : PosOrderSource.TaiQuay,
            null, null, null, default, ban ? _ban : null, ban ? "Minh" : null);
        Assert.True(r.Ok, r.Error);
        return r.Value!;
    }

    private Task<PosBankPayment?> TienVe(string noiDung, decimal tien, int? quan = null, string? tk = null, string? ma = null, bool vao = true) =>
        _bank.ProcessAsync(Chu, quan, new BankTxInput("SePay", ma ?? (_tx++).ToString(), vao, tien, noiDung, tk ?? (quan == null ? TkQuay : TkQuan), null, DateTime.Now));

    private async Task<PosOrder> Xem(long id)
    {
        await using var db = _dbf.Create();
        return await db.PosOrders.AsNoTracking().FirstAsync(o => o.Id == id);
    }

    [Theory]
    [InlineData("MBVCB.123.POS261231ABC2DE chuyen tien", "POS261231ABC2DE")]
    [InlineData("pos 261231-abc2de", "POS261231ABC2DE")]
    [InlineData("CW-261231-0A1B2C3D rua xe", null)]
    [InlineData("tien com trua", null)]
    [InlineData(null, null)]
    public void Invoice_number_is_found_in_bank_text(string? s, string? so) => Assert.Equal(so, PosBankRules.InvoiceNos(s).FirstOrDefault());

    [Fact]
    public void Key_is_checked_against_the_hash()
    {
        var k = PosBankRules.NewKey();
        Assert.True(PosBankRules.VerifyKey(k, PosBankRules.HashKey(k)));
        Assert.False(PosBankRules.VerifyKey("sai", PosBankRules.HashKey(k)));
        Assert.False(PosBankRules.VerifyKey(null, null));
        Assert.False(PosBankRules.VerifyKey(k, null));
    }

    [Fact]
    public async Task Each_seller_has_its_own_key()
    {
        Assert.True(await _bank.AuthenticateAsync(Chu, null, "khoa-quay"));
        Assert.True(await _bank.AuthenticateAsync(Chu, _quan.Id, "khoa-quan"));
        Assert.False(await _bank.AuthenticateAsync(Chu, _quan.Id, "khoa-quay"));
        Assert.False(await _bank.AuthenticateAsync(2, _quan.Id, "khoa-quan"));
    }

    [Fact]
    public async Task Full_transfer_collects_the_invoice_once()
    {
        var o = await DonAsync(2);
        var p = await TienVe($"NGUYEN VAN A {o.SoHoaDon}", 40000, ma: "x1");
        Assert.Equal(PosBankResult.DaKhop, p!.KetQua);
        Assert.Equal(o.SoHoaDon, p.NoiDung);   // không giữ tên người chuyển
        var sau = await Xem(o.Id);
        Assert.Equal((PosOrderStatus.DaThanhToan, 40000m, 0m, PosBankRules.NguoiThu), (sau.TrangThai, sau.ChuyenKhoan, sau.TienMat, sau.NguoiThu));
        Assert.Null(sau.NguoiThuId);   // không ai giữ tiền mặt
        Assert.Null(await TienVe(o.SoHoaDon, 40000, ma: "x1"));   // SePay gửi lặp
        var trung = await TienVe(o.SoHoaDon, 40000);
        Assert.Equal(PosBankResult.DonDaDong, trung!.KetQua);
        await using var db = _dbf.Create();
        Assert.Equal(1, await db.ZaloOutbounds.CountAsync());
        Assert.NotNull((await db.PosSettings.FirstAsync()).SePayTinCuoiLuc);
    }

    [Fact]
    public async Task Partial_transfer_waits_and_a_second_one_completes_it()
    {
        var o = await DonAsync(3);
        Assert.Equal(PosBankResult.MotPhan, (await TienVe(o.SoHoaDon, 50000))!.KetQua);
        Assert.Equal(PosOrderStatus.ChoThanhToan, (await Xem(o.Id)).TrangThai);
        Assert.Equal(PosBankResult.DaKhop, (await TienVe(o.SoHoaDon, 10000))!.KetQua);
        Assert.Equal(60000, (await Xem(o.Id)).ChuyenKhoan);
    }

    [Fact]
    public async Task Staff_finishing_with_cash_matches_the_partial_transfer()
    {
        var o = await DonAsync(3);
        var p = await TienVe(o.SoHoaDon, 50000);
        await using var db = _dbf.Create();
        Assert.True((await _pos.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.CaHai, "Lan", tienMat: 10000)).Ok);
        var sau = await Xem(o.Id);
        Assert.False(PosBankRules.CanXuLy(p!, sau, await PosBankService.ReceivedAsync(db, o.Id), DateTime.Now));
        Assert.Empty(await PosBankService.MissingAsync(db, null, DateTime.Today, DateTime.Now.AddHours(1)));
    }

    [Fact]
    public async Task Transfer_marked_by_hand_without_money_is_listed()
    {
        var o = await DonAsync();
        await using var db = _dbf.Create();
        Assert.True((await _pos.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.ChuyenKhoan, "Lan")).Ok);
        Assert.Empty(await PosBankService.MissingAsync(db, null, DateTime.Today.AddDays(-1), DateTime.Now));   // vừa thu, còn chờ
        Assert.Equal("Lan", Assert.Single(await PosBankService.MissingAsync(db, null, DateTime.Today.AddDays(-1), DateTime.Now.AddHours(1))).NguoiThu);
        var p = await TienVe(o.SoHoaDon, 20000);   // tiền về muộn
        Assert.Equal(PosBankResult.DaKhop, p!.KetQua);
        Assert.Empty(await PosBankService.MissingAsync(db, null, DateTime.Today.AddDays(-1), DateTime.Now.AddHours(1)));
    }

    [Fact]
    public async Task Cash_paid_or_cancelled_invoice_needs_a_refund()
    {
        var o = await DonAsync();
        await using var db = _dbf.Create();
        await _pos.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.TienMat, "Lan");
        Assert.Equal(PosBankResult.DonDaDong, (await TienVe(o.SoHoaDon, 20000))!.KetQua);
        var h = await DonAsync();
        await _pos.CancelAsync(db, h.Id, "Khách đổi ý", new PosActor("Lan"));
        Assert.Equal(PosBankResult.DonDaDong, (await TienVe(h.SoHoaDon, 20000))!.KetQua);
        Assert.Equal(PosOrderStatus.DaHuy, (await Xem(h.Id)).TrangThai);
    }

    [Fact]
    public async Task Wrong_account_outgoing_and_unrelated_money_never_collect()
    {
        var o = await DonAsync();
        Assert.Equal(PosBankResult.KhacTaiKhoan, (await TienVe(o.SoHoaDon, 20000, tk: "555"))!.KetQua);
        Assert.Null(await TienVe(o.SoHoaDon, 20000, vao: false));
        Assert.Equal(PosBankResult.KhongCoMa, (await TienVe("tien nha", 20000))!.KetQua);
        Assert.Equal(PosBankResult.KhongThayDon, (await TienVe("POS261231ZZZZZZ", 20000))!.KetQua);
        Assert.Equal(PosOrderStatus.ChoThanhToan, (await Xem(o.Id)).TrangThai);
    }

    [Fact]
    public async Task Shop_money_and_station_money_never_mix()
    {
        var quan = await DonAsync(quan: true);
        // Khóa / tài khoản của quầy không thu được hóa đơn của quán chủ khác, và ngược lại.
        Assert.Equal(PosBankResult.KhongThayDon, (await TienVe(quan.SoHoaDon, 15000))!.KetQua);
        var quay = await DonAsync();
        Assert.Equal(PosBankResult.KhongThayDon, (await TienVe(quay.SoHoaDon, 20000, _quan.Id))!.KetQua);
        Assert.Equal(PosOrderStatus.ChoThanhToan, (await Xem(quan.Id)).TrangThai);
        Assert.Equal(PosBankResult.DaKhop, (await TienVe(quan.SoHoaDon, 15000, _quan.Id))!.KetQua);
        Assert.Equal(PosOrderStatus.DaThanhToan, (await Xem(quan.Id)).TrangThai);
    }

    [Fact]
    public void Other_owners_shop_without_account_has_no_connection()
    {
        var s = new PosSetting { BankBin = "970422", BankAccountNo = TkQuay };
        Assert.Null(PosBankRules.ConfigOf(new PosShop { LaCuaChuTram = false }, s));
        Assert.Same(s, PosBankRules.ConfigOf(new PosShop { LaCuaChuTram = true }, s));
        Assert.Same(_quan, PosBankRules.ConfigOf(_quan, s));
    }

    [Fact]
    public async Task Table_order_paid_ahead_stays_on_the_board_and_merged_code_still_matches()
    {
        var a = await DonAsync(ban: true);
        var b = await DonAsync(ban: true);
        await using var db = _dbf.Create();
        Assert.True((await PosService.MergeTableAsync(db, _ban.Id)).Ok);
        Assert.Equal(PosBankResult.MotPhan, (await TienVe(b.SoHoaDon, 20000))!.KetQua);   // mã cũ của đơn đã gộp
        Assert.Equal(PosBankResult.DaKhop, (await TienVe(a.SoHoaDon, 20000))!.KetQua);
        var sau = await Xem(a.Id);
        Assert.Equal((PosOrderStatus.DaThanhToan, 40000m), (sau.TrangThai, sau.ChuyenKhoan));
        Assert.Null(sau.PhucVuXongLuc);
        Assert.Contains((await PosTableBoard.LoadAsync(db, _st.Id, null, DateTime.Today)).CanLam, o => o.Id == a.Id);
    }

    [Fact]
    public async Task Phone_saved_while_typing_still_earns_points()
    {
        var o = await DonAsync(3);
        await using var db = _dbf.Create();
        Assert.True(await PosService.SetPhoneAsync(db, o.Id, "0912 345 678"));
        Assert.False(await PosService.SetPhoneAsync(db, o.Id, "123"));
        await TienVe(o.SoHoaDon, 60000);
        var sau = await Xem(o.Id);
        Assert.Equal(("0912345678", 3), (sau.SoDienThoai, sau.SoDiemCong));
    }
}
