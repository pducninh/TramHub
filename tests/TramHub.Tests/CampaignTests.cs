using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Chiến dịch Zalo: chỉ khách có ví ở chủ đầu tư, đã liên kết, còn trong hạn 7 ngày; lọc nhóm; lãi lỗ có bán hàng.</summary>
public class CampaignTests
{
    private readonly SystemDbFactory _dbf;
    private const int Chu = 1, Khac = 2;

    public CampaignTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbf = new SystemDbFactory(options);
        var now = DateTime.Now;
        using var db = _dbf.Create();
        db.Tenants.AddRange(new Tenant { Id = Chu, Ten = "Chủ" }, new Tenant { Id = Khac, Ten = "Khác" });
        db.ZaloOas.Add(new ZaloOa { Id = 1, TenantId = null, Ten = "OA chung", OaId = "1", AppId = "1", DangBat = true });
        for (var i = 1; i <= 5; i++) db.Customers.Add(new Customer { Id = i, SoDienThoai = "091000000" + i });
        // 1: ví Chủ, sạc gần đây, trong hạn · 2: ví Chủ, sạc 60 ngày trước, trong hạn · 3: ví Chủ, quá hạn tương tác
        // 4: chỉ có ví chủ khác · 5: có ví Chủ nhưng chưa liên kết Zalo
        db.ZaloFollowers.AddRange(
            new ZaloFollower { ZaloOaId = 1, ZaloUserId = "u1", CustomerId = 1, TuongTacCuoi = now.AddDays(-1) },
            new ZaloFollower { ZaloOaId = 1, ZaloUserId = "u2", CustomerId = 2, TuongTacCuoi = now.AddDays(-2) },
            new ZaloFollower { ZaloOaId = 1, ZaloUserId = "u3", CustomerId = 3, TuongTacCuoi = now.AddDays(-20) },
            new ZaloFollower { ZaloOaId = 1, ZaloUserId = "u4", CustomerId = 4, TuongTacCuoi = now.AddDays(-1) });
        WalletLedger.Add(db, Chu, 1, LedgerType.Cong, 600, SourceModule.Loyalty, "P1", null, null, now.AddDays(-3));
        WalletLedger.Add(db, Chu, 2, LedgerType.Cong, 10, SourceModule.Loyalty, "P2", null, null, now.AddDays(-60));
        WalletLedger.Add(db, Chu, 3, LedgerType.Cong, 10, SourceModule.Loyalty, "P3", null, null, now.AddDays(-3));
        WalletLedger.Add(db, Khac, 4, LedgerType.Cong, 10, SourceModule.Loyalty, "P4", null, null, now.AddDays(-3));
        WalletLedger.Add(db, Chu, 5, LedgerType.Cong, 10, SourceModule.Loyalty, "P5", null, null, now.AddDays(-3));
        db.SaveChanges();
    }

    [Fact]
    public async Task Audience_only_wallet_holders_linked_and_in_window()
    {
        await using var db = _dbf.Create();
        var (ids, quaHan, coOa) = await ZaloCampaigns.AudienceAsync(db, Chu, CampaignAudience.TatCa, DateTime.Now);
        Assert.True(coOa);
        Assert.Equal([1, 2], ids.Order());
        Assert.Equal(1, quaHan);

        Assert.Equal([2], (await ZaloCampaigns.AudienceAsync(db, Chu, CampaignAudience.LauChuaQuayLai, DateTime.Now)).TrongHan);
        Assert.Equal([1], (await ZaloCampaigns.AudienceAsync(db, Chu, CampaignAudience.HangCao, DateTime.Now)).TrongHan);
        Assert.Empty((await ZaloCampaigns.AudienceAsync(db, Chu, CampaignAudience.SapHetHanDiem, DateTime.Now)).TrongHan); // chưa bật hạn điểm
    }

    [Fact]
    public async Task Send_queues_one_message_per_recipient()
    {
        await using var db = _dbf.Create();
        var c = await ZaloCampaigns.SendAsync(db, new ZaloCampaign { TenantId = Chu, NoiDung = "Cuối tuần nhân đôi điểm!" }, "Chủ", "https://x/s/chu/rewards", DateTime.Now);
        Assert.Equal(2, c.SoNguoiNhan);
        var outs = await db.ZaloOutbounds.ToListAsync();
        Assert.Equal(2, outs.Count);
        Assert.All(outs, o => Assert.Equal(ZaloKinds.ChienDich, o.Loai));
        Assert.DoesNotContain("https://", outs[0].NoiDung); // không chọn kèm link
    }

    [Fact]
    public void Campaign_rules()
    {
        var now = new DateTime(2026, 12, 14, 10, 0, 0);
        Assert.True(CampaignRules.CanSend(null, now));
        Assert.False(CampaignRules.CanSend(now.AddHours(-2), now));
        Assert.True(CampaignRules.CanSend(now.AddDays(-1), now));
        var t = CampaignRules.Compose("Ưu đãi", "Trạm A", "https://l");
        Assert.StartsWith("📣 Trạm A", t);
        Assert.EndsWith("👉 https://l", t);
    }

    [Fact]
    public void Profit_includes_pos_revenue()
    {
        var rows = ProfitRules.ByStation(new Dictionary<int, string> { [1] = "A" }, new Dictionary<int, decimal> { [1] = 1000 }, [],
            new Dictionary<int, decimal> { [1] = 500 });
        Assert.Equal(1500, rows[0].TongThu);
        Assert.Equal(500, rows[^1].DoanhThuBanHang);
    }
}
