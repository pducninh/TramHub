using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Wallet;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace TramHub.Tests;

/// <summary>GĐ 6: hết hạn điểm, hạng thành viên, lãi lỗ theo trạm.</summary>
public class OperationsRulesTests
{
    private static readonly DateTime Now = new(2027, 6, 1);

    [Fact]
    public void Expired_points_are_old_points_not_yet_spent_fifo()
    {
        var cutoff = Now.AddMonths(-12);
        var entries = new (DateTime, int)[]
        {
            (cutoff.AddDays(-30), 100), // cũ
            (cutoff.AddDays(-10), 50),  // cũ
            (cutoff.AddDays(10), 80),   // còn hạn
            (cutoff.AddDays(20), -120), // đổi quà: tiêu từ điểm cũ nhất trước
        };
        Assert.Equal(30, PointExpiryRules.Expired(entries, cutoff)); // 150 cũ − 120 đã tiêu
        // Đã trừ hết hạn rồi thì lần sau không trừ nữa.
        Assert.Equal(0, PointExpiryRules.Expired(entries.Append((Now, -30)), cutoff));
        // Tiêu nhiều hơn điểm cũ → không có gì hết hạn.
        Assert.Equal(0, PointExpiryRules.Expired(new (DateTime, int)[] { (cutoff.AddDays(-1), 50), (cutoff.AddDays(1), 100), (Now, -90) }, cutoff));
    }

    [Fact]
    public void Expiring_soon_counts_points_crossing_the_cutoff_in_next_30_days()
    {
        var entries = new (DateTime, int)[]
        {
            (Now.AddMonths(-12).AddDays(-5), 40),  // đã quá hạn hôm nay
            (Now.AddMonths(-12).AddDays(10), 70),  // hết hạn sau 10 ngày
            (Now.AddMonths(-12).AddDays(45), 25),  // còn lâu
        };
        Assert.Equal(70, PointExpiryRules.ExpiringSoon(entries, Now, 12));
    }

    [Theory]
    [InlineData(0, MemberTier.Dong)]
    [InlineData(99, MemberTier.Dong)]
    [InlineData(100, MemberTier.Bac)]
    [InlineData(500, MemberTier.Vang)]
    [InlineData(1500, MemberTier.KimCuong)]
    [InlineData(99999, MemberTier.KimCuong)]
    public void Member_tiers_by_points_earned_in_12_months(int diem, MemberTier hang) =>
        Assert.Equal(hang, MemberTiers.Of(diem));

    [Fact]
    public void Next_tier_tells_how_many_points_are_missing()
    {
        Assert.Equal((MemberTier.Bac, 60), MemberTiers.Next(40));
        Assert.Null(MemberTiers.Next(2000));
    }

    [Fact]
    public void Profit_by_station_splits_shared_costs_evenly_and_total_is_exact()
    {
        var stations = new Dictionary<int, string> { [1] = "A", [2] = "B" };
        var revenue = new Dictionary<int, decimal> { [1] = 10_000_000, [2] = 4_000_000 };
        var entries = new[]
        {
            new CashEntry { StationId = 1, Loai = CashKind.Chi, DanhMuc = CashCategory.TienDien, SoTien = 6_000_000 },
            new CashEntry { StationId = null, Loai = CashKind.Chi, DanhMuc = CashCategory.InternetPhanMem, SoTien = 1_000_000 },
            new CashEntry { StationId = 2, Loai = CashKind.Thu, DanhMuc = CashCategory.ThuDichVu, SoTien = 500_000 },
        };
        var rows = ProfitRules.ByStation(stations, revenue, entries);
        var a = rows.Single(r => r.Ten == "A");
        var b = rows.Single(r => r.Ten == "B");
        var tong = rows.Last();
        Assert.Equal(6_500_000m, a.Chi);
        Assert.Equal(3_500_000m, a.LaiLo);
        Assert.Equal(500_000m, b.Chi);
        Assert.Equal(4_000_000m, b.LaiLo);
        Assert.Equal("Tổng", tong.Ten);
        Assert.Equal(7_500_000m, tong.LaiLo); // 14tr + 0,5tr − 7tr
        Assert.Equal(CashKind.Thu, CashCategories.KindOf(CashCategory.ThuKhac));
        Assert.Equal(CashKind.Chi, CashCategories.KindOf(CashCategory.BaoTri));
    }
}

public class PointExpiryJobTests
{
    [Fact]
    public async Task Daily_expiry_writes_one_ledger_entry_per_wallet_only_for_tenants_that_enabled_it()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
        var dbf = new SystemDbFactory(options);
        var now = new DateTime(2027, 6, 1, 9, 0, 0);
        await using var db = dbf.Create();
        var on = new Tenant { Ten = "Bật hạn", HanDiemThang = 12 };
        var off = new Tenant { Ten = "Không hạn" };
        db.Tenants.AddRange(on, off);
        var c = new Customer { SoDienThoai = "0912345678" };
        db.Customers.Add(c);
        await db.SaveChangesAsync();
        foreach (var t in new[] { on, off })
        {
            WalletLedger.Add(db, t.Id, c.Id, LedgerType.Cong, 100, SourceModule.Loyalty, $"P-old-{t.Id}", null, null, now.AddMonths(-13));
            WalletLedger.Add(db, t.Id, c.Id, LedgerType.Cong, 40, SourceModule.Loyalty, $"P-new-{t.Id}", null, null, now.AddMonths(-1));
            WalletLedger.Add(db, t.Id, c.Id, LedgerType.Tru, -30, SourceModule.Loyalty, $"R-{t.Id}", null, null, now.AddMonths(-2));
        }
        await db.SaveChangesAsync();

        Assert.Equal(1, await PointExpiry.RunAsync(db, now));
        Assert.Equal(0, await PointExpiry.RunAsync(db, now)); // chạy lặp trong ngày không trừ thêm
        Assert.Equal(40, await WalletLedger.BalanceAsync(db, c.Id, on.Id));   // 140 − 30 − 70 hết hạn
        Assert.Equal(110, await WalletLedger.BalanceAsync(db, c.Id, off.Id)); // không bật hạn
        var het = await db.PointLedgers.SingleAsync(l => l.Loai == LedgerType.HetHan);
        Assert.Equal(-70, het.SoDiem);
        Assert.Equal(40, await PointExpiry.Earned12MonthsAsync(db, c.Id, on.Id, now)); // chỉ tính điểm cộng trong 12 tháng
    }
}
