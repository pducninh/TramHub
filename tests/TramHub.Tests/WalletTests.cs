using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Core.Loyalty;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared.Wallet;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TramHub.Tests;

/// <summary>Đồng hồ điều khiển được để thử hết hạn tạm giữ.</summary>
public sealed class TestClock : TimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => UtcNow;
    public void Advance(TimeSpan t) => UtcNow += t;
}

/// <summary>Ví điểm dùng chung: cộng / trừ / tạm giữ – chốt – trả, lũy đẳng, bật tắt module.</summary>
public class WalletTests
{
    private readonly SystemDbFactory _dbf;
    private readonly TestClock _clock = new();
    private readonly WalletService _wallet;
    private const int Khach = 1, ChuA = 1, ChuB = 2;

    public WalletTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbf = new SystemDbFactory(options);
        using var db = _dbf.Create();
        db.Tenants.AddRange(
            new Tenant { Id = ChuA, Ten = "Chủ A", EnablePos = true, EnableCarWashIoT = true },
            new Tenant { Id = ChuB, Ten = "Chủ B" }); // gói chỉ có tích điểm
        db.Customers.Add(new Customer { Id = Khach, SoDienThoai = "0912345678" });
        db.SaveChanges();
        _wallet = new WalletService(_dbf, _clock);
    }

    [Fact]
    public async Task Customer_point_history_has_running_balance_paging_and_hides_staff_notes()
    {
        await using var db = _dbf.Create();
        db.Stations.Add(new Station { Id = 1, TenantId = ChuA, MaTram = "A1", TenTram = "Trạm A1" });
        const string phien = "6b366062bb1818e6a578305c";
        db.PointClaims.Add(new PointClaim { TenantId = ChuA, StationId = 1, CustomerId = Khach, MaPhien = phien, AnhKwh = 25m });
        var qua = new Redemption { TenantId = ChuA, CustomerId = Khach, RewardId = 1, TenQua = "Cà phê", SoDiem = 10, MaKhuyenMai = "ABCD2345" };
        db.Redemptions.Add(qua);
        await db.SaveChangesAsync();
        var luc = new DateTime(2027, 1, 1, 8, 0, 0);
        async Task Ghi(int tenant, LedgerType loai, int diem, SourceModule m, string r)
        {
            WalletLedger.Add(db, tenant, Khach, loai, diem, m, r, "ghi chú nội bộ", "Nhân viên", luc);
            await db.SaveChangesAsync();
        }
        for (var i = 0; i < PointHistory.MoiTrang; i++) await Ghi(ChuA, LedgerType.Cong, 1, SourceModule.Pos, $"HD{i}");
        await Ghi(ChuA, LedgerType.Cong, 25, SourceModule.Loyalty, phien);
        await Ghi(ChuB, LedgerType.Cong, 99, SourceModule.Loyalty, "KH-1");
        await Ghi(ChuA, LedgerType.Tru, -10, SourceModule.PartnerRedeem, qua.Id.ToString());
        await Ghi(ChuA, LedgerType.DieuChinh, -5, SourceModule.Loyalty, "DC-1");

        var p1 = await PointHistory.LoadAsync(db, Khach, ChuA);
        Assert.Equal(PointHistory.MoiTrang, p1.Items.Count);
        Assert.Equal([("Trạm điều chỉnh điểm", null, 40), ("Đổi quà", "Cà phê", 45), ("Sạc xe", "Trạm A1 · 25 kWh", 55), ("Mua hàng", "Hóa đơn HD29", 30)],
            p1.Items.Take(4).Select(i => (i.TieuDe, i.ChiTiet, i.SoDuSau)));
        Assert.DoesNotContain(p1.Items, i => (i.TieuDe + i.ChiTiet).Contains("nội bộ"));

        var p2 = await PointHistory.LoadAsync(db, Khach, ChuA, p1.TiepTheo);
        Assert.Equal(3, p2.Items.Count);
        Assert.Equal(1, p2.Items[^1].SoDuSau);   // lần đầu tiên
        Assert.Null(p2.TiepTheo);
        Assert.Empty((await PointHistory.LoadAsync(db, 999, ChuA)).Items);
    }

    [Theory]
    [InlineData(SourceModule.Pos, LedgerType.Cong, 5, "HD1-HOAN", "Hoàn điểm đơn hủy", "HD1")]
    [InlineData(SourceModule.Pos, LedgerType.Tru, -5, "HD1-THU", "Thu lại điểm đơn hủy", "HD1")]
    [InlineData(SourceModule.Loyalty, LedgerType.HetHan, -5, "HH-1-20270101", "Điểm hết hạn", null)]
    [InlineData(SourceModule.Loyalty, LedgerType.Cong, 5, "GT-1-MOI", "Thưởng giới thiệu bạn bè", null)]
    [InlineData(SourceModule.PartnerRedeem, LedgerType.Hoan, 5, "7", "Hoàn điểm đổi quà", null)]
    public void Point_history_titles(SourceModule m, LedgerType loai, int diem, string r, string tieuDe, string? hoaDon)
    {
        var l = new PointLedger { SourceModule = m, Loai = loai, SoDiem = diem, ReferenceId = r };
        Assert.Equal(tieuDe, PointHistoryRules.Title(l));
        Assert.Equal(hoaDon, PointHistoryRules.SoHoaDon(l));
    }

    private async Task<List<PointLedger>> LedgerAsync()
    {
        await using var db = _dbf.Create();
        return await db.PointLedgers.AsNoTracking().OrderBy(l => l.Id).ToListAsync();
    }

    [Fact]
    public async Task Earn_is_idempotent_by_module_and_reference()
    {
        var a = await _wallet.EarnAsync(Khach, ChuA, 50, SourceModule.Pos, "HD-001");
        var b = await _wallet.EarnAsync(Khach, ChuA, 50, SourceModule.Pos, "HD-001");
        Assert.True(a.Ok && b.Ok);
        Assert.True(b.Duplicate);
        Assert.Equal(a.Id, b.Id);
        Assert.Equal(50, await _wallet.GetAvailableAsync(Khach, ChuA));

        var khac = await _wallet.EarnAsync(Khach, ChuA, 70, SourceModule.Pos, "HD-001");
        Assert.False(khac.Ok); // cùng mã nhưng khác số điểm → nghi sai sót, không cộng

        var e = Assert.Single(await LedgerAsync());
        Assert.Equal(SourceModule.Pos, e.SourceModule);
        Assert.Equal("HD-001", e.ReferenceId);
        Assert.NotNull(e.HetHanLuc);
    }

    [Fact]
    public async Task Deduct_checks_available_points()
    {
        await _wallet.EarnAsync(Khach, ChuA, 30, SourceModule.Loyalty, "PHIEN-1");
        var thieu = await _wallet.DeductAsync(Khach, ChuA, 40, SourceModule.Pos, "HD-002");
        Assert.False(thieu.Ok);
        Assert.Contains("cần 40", thieu.Error);

        var ok = await _wallet.DeductAsync(Khach, ChuA, 25, SourceModule.Pos, "HD-002");
        Assert.True(ok.Ok);
        Assert.True((await _wallet.DeductAsync(Khach, ChuA, 25, SourceModule.Pos, "HD-002")).Duplicate);
        Assert.Equal(5, await _wallet.GetAvailableAsync(Khach, ChuA));
        Assert.Equal(-25, (await LedgerAsync()).Last().SoDiem);
    }

    [Fact]
    public async Task Hold_then_commit_deducts_once()
    {
        await _wallet.EarnAsync(Khach, ChuA, 100, SourceModule.Loyalty, "PHIEN-1");
        var hold = await _wallet.HoldAsync(Khach, ChuA, 60, SourceModule.CarWash, "RUA-1", TimeSpan.FromSeconds(8));
        Assert.True(hold.Ok);
        Assert.Equal(40, await _wallet.GetAvailableAsync(Khach, ChuA));     // đang giữ → không tiêu được
        Assert.False((await _wallet.DeductAsync(Khach, ChuA, 50, SourceModule.Pos, "HD-3")).Ok);
        Assert.Single(await LedgerAsync());                                  // giữ chưa ghi sổ cái

        var commit = await _wallet.CommitAsync(hold.Id!.Value);
        var again = await _wallet.CommitAsync(hold.Id!.Value);               // ACK gửi lặp
        Assert.True(commit.Ok && again.Ok && again.Duplicate);
        Assert.Equal(commit.Id, again.Id);
        Assert.Equal(40, await _wallet.GetAvailableAsync(Khach, ChuA));
        var tru = (await LedgerAsync()).Last();
        Assert.Equal((-60, SourceModule.CarWash, "RUA-1"), (tru.SoDiem, tru.SourceModule, tru.ReferenceId));
        Assert.Equal(2, (await LedgerAsync()).Count);
    }

    [Fact]
    public async Task Hold_without_ack_returns_points_and_cannot_commit()
    {
        await _wallet.EarnAsync(Khach, ChuA, 100, SourceModule.Loyalty, "PHIEN-1");
        var hold = await _wallet.HoldAsync(Khach, ChuA, 60, SourceModule.CarWash, "RUA-2", TimeSpan.FromSeconds(8));
        _clock.Advance(TimeSpan.FromSeconds(9));                             // quá 8 giây không có ACK

        Assert.Equal(100, await _wallet.GetAvailableAsync(Khach, ChuA));
        var late = await _wallet.CommitAsync(hold.Id!.Value);
        Assert.False(late.Ok);
        Assert.Single(await LedgerAsync());

        Assert.Equal(1, await _wallet.ReleaseExpiredAsync());
        await using var db = _dbf.Create();
        Assert.Equal(HoldStatus.HetHan, (await db.PointHolds.SingleAsync()).TrangThai);
        Assert.False((await _wallet.HoldAsync(Khach, ChuA, 60, SourceModule.CarWash, "RUA-2", TimeSpan.FromSeconds(8))).Ok); // mã cũ không dùng lại
    }

    [Fact]
    public async Task Release_returns_points_and_blocks_commit()
    {
        await _wallet.EarnAsync(Khach, ChuA, 100, SourceModule.Loyalty, "PHIEN-1");
        var hold = await _wallet.HoldAsync(Khach, ChuA, 60, SourceModule.CarWash, "RUA-3", TimeSpan.FromSeconds(8));
        Assert.True((await _wallet.ReleaseAsync(hold.Id!.Value, "Máy báo lỗi")).Ok);
        Assert.Equal(100, await _wallet.GetAvailableAsync(Khach, ChuA));
        Assert.False((await _wallet.CommitAsync(hold.Id!.Value)).Ok);
    }

    [Fact]
    public async Task Module_flags_and_tenant_wallets_are_enforced()
    {
        Assert.False((await _wallet.EarnAsync(Khach, ChuB, 10, SourceModule.Pos, "HD-B")).Ok);       // chủ B chưa mua POS
        Assert.Contains("chưa bật", (await _wallet.HoldAsync(Khach, ChuB, 1, SourceModule.CarWash, "RUA-B", TimeSpan.FromSeconds(8))).Error);
        Assert.True((await _wallet.EarnAsync(Khach, ChuB, 10, SourceModule.Loyalty, "PHIEN-B")).Ok);

        await _wallet.EarnAsync(Khach, ChuA, 100, SourceModule.Loyalty, "PHIEN-A");
        Assert.Equal(10, await _wallet.GetAvailableAsync(Khach, ChuB));                               // ví tách theo chủ đầu tư
        Assert.False((await _wallet.DeductAsync(Khach, ChuB, 50, SourceModule.Loyalty, "X")).Ok);
    }

    [Fact]
    public async Task Loyalty_redeem_respects_points_on_hold()
    {
        await using (var db = _dbf.Create())
        {
            db.Rewards.Add(new Reward { Id = 7, TenantId = ChuA, Ten = "Cà phê", SoDiem = 50 });
            await db.SaveChangesAsync();
        }
        await _wallet.EarnAsync(Khach, ChuA, 80, SourceModule.Loyalty, "PHIEN-1");
        await _wallet.HoldAsync(Khach, ChuA, 60, SourceModule.CarWash, "RUA-9", TimeSpan.FromMinutes(1));

        var red = await new RedemptionService(_dbf).RedeemAsync(Khach, 7, quaZaloDaXacMinh: true);
        Assert.False(red.Ok);                                                // 80 − 60 giữ = 20 < 50
        Assert.Contains("20", red.Error);
    }
}
