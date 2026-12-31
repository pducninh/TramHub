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

/// <summary>Module bán hàng: chia hóa đơn điểm + tiền, cộng điểm khi mua, hủy hoàn điểm, gọi món tại xe.</summary>
public class PosTests
{
    private readonly SystemDbFactory _dbf;
    private readonly WalletService _wallet;
    private readonly PosService _pos;
    private const int Chu = 1, Tram = 10, Khach = 5, CaPhe = 100, BanhMi = 101;

    public PosTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbf = new SystemDbFactory(options);
        using var db = _dbf.Create();
        db.Tenants.Add(new Tenant { Id = Chu, Ten = "Chủ", EnablePos = true });
        db.Stations.Add(new Station { Id = Tram, TenantId = Chu, MaTram = "C.POS1", TenTram = "Trạm POS" });
        db.Customers.Add(new Customer { Id = Khach, SoDienThoai = "0912345678" });
        db.PosProducts.AddRange(
            new PosProduct { Id = CaPhe, TenantId = Chu, Ten = "Cà phê sữa", Gia = 25000 },
            new PosProduct { Id = BanhMi, TenantId = Chu, Ten = "Bánh mì", Gia = 20000, StationId = 999 });
        db.PosSettings.Add(new PosSetting { TenantId = Chu, GiaTriMotDiemVnd = 1000, TichDiemMoiVnd = 10000 });
        db.SaveChanges();
        _wallet = new WalletService(_dbf, TimeProvider.System);
        _pos = new PosService(_wallet, NullLogger<PosService>.Instance);
    }

    [Theory]
    [InlineData(45000, 0, 0, 0, 45000)]
    [InlineData(45000, 10, 10, 10000, 35000)]
    [InlineData(45000, 100, 45, 45000, 0)]       // không dùng quá số điểm cần
    [InlineData(45500, 100, 46, 45500, 0)]       // làm tròn lên, phần tiền điểm không vượt tổng
    public void Split_uses_points_then_money(int tong, int muon, int diem, int tienDiem, int conLai)
    {
        var p = PosRules.Split(tong, muon, 1000);
        Assert.Equal(diem, p.SoDiem);
        Assert.Equal(tienDiem, p.TienTruBangDiem);
        Assert.Equal(conLai, p.TienConLai);
    }

    [Fact]
    public void Earn_and_cart_rules()
    {
        Assert.Equal(3, PosRules.EarnPoints(35000, 10000));
        Assert.Equal(0, PosRules.EarnPoints(35000, 0));
        Assert.Null(PosRules.NormalizeCart([]));
        Assert.Null(PosRules.NormalizeCart([(1, 0), (-1, 3)]));
        var c = PosRules.NormalizeCart([(1, 2), (1, 200), (2, 1)])!;
        Assert.Equal(99, c[1]);
        Assert.Equal(1, c[2]);
        Assert.Matches("^POS\\d{6}[A-Z2-9]{6}$", PosRules.NewInvoiceNo(DateTime.Now));
    }

    private async Task<PosOrder> CreateAsync(AppDbContext db, Dictionary<int, int> cart)
    {
        var st = await db.Stations.FirstAsync(s => s.Id == Tram);
        var r = await _pos.CreateAsync(db, st, null, cart, PosOrderSource.TaiQuay, null, null, null);
        Assert.True(r.Ok, r.Error);
        return r.Value!;
    }

    [Fact]
    public async Task Product_of_other_station_is_rejected()
    {
        await using var db = _dbf.Create();
        var st = await db.Stations.FirstAsync();
        var r = await _pos.CreateAsync(db, st, null, new() { [BanhMi] = 1 }, PosOrderSource.TaiQuay, null, null, null);
        Assert.False(r.Ok);
    }

    [Fact]
    public async Task Mixed_payment_deducts_points_and_earns_on_money_part()
    {
        await _wallet.EarnAsync(Khach, Chu, 30, SourceModule.Pos, "NAP-1");
        await using var db = _dbf.Create();
        var o = await CreateAsync(db, new() { [CaPhe] = 2 }); // 50.000 đ

        var khongOtp = await _pos.PayAsync(db, o.Id, 20, null, "0912345678", PosMoneyMethod.TienMat, "NV");
        Assert.False(khongOtp.Ok); // trừ điểm bắt buộc khách đã xác minh

        var r = await _pos.PayAsync(db, o.Id, 20, Khach, null, PosMoneyMethod.ChuyenKhoan, "NV");
        Assert.True(r.Ok, r.Error);
        Assert.Equal(20, r.Value!.SoDiemTru);
        Assert.Equal(30000, r.Value.ChuyenKhoan);
        Assert.Equal(3, r.Value.SoDiemCong); // 30.000 đ tiền / 10.000
        Assert.Equal(30 - 20 + 3, await _wallet.GetAvailableAsync(Khach, Chu));

        var lai = await _pos.PayAsync(db, o.Id, 0, null, null, PosMoneyMethod.TienMat, "NV");
        Assert.False(lai.Ok); // không thu hai lần

        // webhook: đúng một sự kiện "ban-hang.thanh-toan" của chủ đầu tư
        await using var sys = _dbf.Create();
        var ev = Assert.Single(sys.WebhookEvents.Where(e => e.Loai == TramHub.Core.Shared.Integrations.WebhookEvents.BanHang));
        Assert.Equal(Chu, ev.TenantId);
        Assert.Contains(r.Value.SoHoaDon, ev.DuLieu);
    }

    [Fact]
    public async Task Cancel_paid_order_refunds_points()
    {
        await _wallet.EarnAsync(Khach, Chu, 30, SourceModule.Pos, "NAP-2");
        await using var db = _dbf.Create();
        var o = await CreateAsync(db, new() { [CaPhe] = 1 });
        await _pos.PayAsync(db, o.Id, 5, Khach, null, PosMoneyMethod.TienMat, "NV"); // 5 điểm + 20.000 đ → +2

        Assert.False((await _pos.CancelAsync(db, o.Id, null, new("NV"))).Ok); // đã thu phải có lý do
        var r = await _pos.CancelAsync(db, o.Id, "Khách đổi ý", new("NV"));
        Assert.True(r.Ok, r.Error);
        Assert.Equal(PosOrderStatus.DaHuy, r.Value!.TrangThai);
        Assert.Equal(30, await _wallet.GetAvailableAsync(Khach, Chu));
    }

    [Fact]
    public async Task Phone_typed_by_staff_only_earns_and_creates_customer()
    {
        await using var db = _dbf.Create();
        var o = await CreateAsync(db, new() { [CaPhe] = 2 });
        var r = await _pos.PayAsync(db, o.Id, 0, null, "0988 777 666", PosMoneyMethod.TienMat, "NV");
        Assert.True(r.Ok, r.Error);
        var c = await db.Customers.SingleAsync(x => x.SoDienThoai == "0988777666");
        Assert.Equal(5, await _wallet.GetAvailableAsync(c.Id, Chu));
    }

    [Fact]
    public async Task At_car_ordering_requires_released_enabled_module()
    {
        await using var db = _dbf.Create();
        Assert.NotNull(await PosService.OrderableStationAsync(db, "c.pos1", DateTime.Now));

        var s = await db.PosSettings.FirstAsync();
        s.ChoGoiMonTaiXe = false;
        await db.SaveChangesAsync();
        Assert.Null(await PosService.OrderableStationAsync(db, "C.POS1", DateTime.Now));

        s.ChoGoiMonTaiXe = true;
        (await db.Tenants.FirstAsync()).EnablePos = false;
        await db.SaveChangesAsync();
        Assert.Null(await PosService.OrderableStationAsync(db, "C.POS1", DateTime.Now));
    }

    [Theory]
    [InlineData("25000", 25000)]
    [InlineData("25.000", 25000)]
    [InlineData("25,000 đ", 25000)]
    [InlineData(" 25 500 ", 25500)]
    [InlineData("1.250.000 vnđ", 1250000)]
    [InlineData("25k", null)]
    [InlineData("", null)]
    [InlineData("abc", null)]
    public void Price_typed_in_common_formats_is_read(string s, int? expected) =>
        Assert.Equal(expected, (int?)PosRules.ParseVnd(s));
}
