using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Wallet;

namespace TramHub.Tests;

/// <summary>Khách giới thiệu khách + đánh giá trạm.</summary>
public class GrowthTests
{
    private readonly SystemDbFactory _dbf;
    private const int Chu = 1, ChuTat = 2, NguoiGt = 1, Moi = 2;

    public GrowthTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _dbf = new SystemDbFactory(options);
        using var db = _dbf.Create();
        db.Tenants.AddRange(new Tenant { Id = Chu, Ten = "Có thưởng", ThuongGioiThieuDiem = 20 }, new Tenant { Id = ChuTat, Ten = "Không thưởng" });
        db.Customers.AddRange(
            new Customer { Id = NguoiGt, SoDienThoai = "0911111111", MaGioiThieu = "ABC234" },
            new Customer { Id = Moi, SoDienThoai = "0922222222", GioiThieuBoiId = NguoiGt });
        db.SaveChanges();
    }

    private static void Earn(AppDbContext db, int tenant, int customer, string reference, DateTime at) =>
        WalletLedger.Add(db, tenant, customer, LedgerType.Cong, 10, SourceModule.Loyalty, reference, null, null, at);

    private static int Balance(AppDbContext db, int customer, int tenant) =>
        db.PointLedgers.Where(l => l.CustomerId == customer && l.TenantId == tenant).Sum(l => l.SoDiem);

    [Fact]
    public void Code_rules()
    {
        Assert.Equal("ABC234", ReferralRules.Normalize(" abc-234 "));
        Assert.Null(ReferralRules.Normalize("ABC10I")); // có ký tự dễ nhầm (1, 0, I)
        Assert.Null(ReferralRules.Normalize("ABC"));
        Assert.NotNull(ReferralRules.Normalize(ReferralRules.NewCode()));
    }

    [Fact]
    public async Task Both_sides_rewarded_once_after_first_real_points()
    {
        var now = DateTime.Now;
        await using var db = _dbf.Create();
        Assert.Equal(0, await Referrals.RunAsync(db, now)); // chưa sạc → chưa thưởng
        Assert.Null((await db.Customers.FindAsync(Moi))!.ThuongGioiThieuLuc);

        Earn(db, Chu, Moi, "PHIEN-1", now);
        await db.SaveChangesAsync();
        Assert.Equal(1, await Referrals.RunAsync(db, now));
        Assert.Equal(30, Balance(db, Moi, Chu));
        Assert.Equal(20, Balance(db, NguoiGt, Chu));

        Earn(db, Chu, Moi, "PHIEN-2", now);
        await db.SaveChangesAsync();
        Assert.Equal(0, await Referrals.RunAsync(db, now)); // không thưởng lần hai
        Assert.Equal(20, Balance(db, NguoiGt, Chu));
    }

    [Fact]
    public async Task No_reward_when_first_tenant_has_program_off()
    {
        var now = DateTime.Now;
        await using var db = _dbf.Create();
        Earn(db, ChuTat, Moi, "PHIEN-3", now);
        await db.SaveChangesAsync();
        Assert.Equal(0, await Referrals.RunAsync(db, now));
        Assert.NotNull((await db.Customers.FindAsync(Moi))!.ThuongGioiThieuLuc); // đã xét, không xét lại
        Assert.Equal(0, Balance(db, NguoiGt, ChuTat));
    }

    [Fact]
    public async Task Welcome_bonus_needs_real_points_and_is_granted_once_per_kind()
    {
        var now = DateTime.Now;
        await using var db = _dbf.Create();
        var t = await db.Tenants.FindAsync(Chu);
        t!.ThuongKichHoatDiem = 50;
        t.ThuongLienKetZaloDiem = 30;
        var c = await db.Customers.FindAsync(Moi);
        c!.MatKhauHash = "x";
        c.KichHoatLuc = now;
        await db.SaveChangesAsync();

        // Chưa sạc thật → chưa thưởng (chặn tài khoản ảo).
        Assert.Null(await WelcomeBonus.GrantAsync(db, Moi, WelcomeBonusKind.KichHoat, now));

        Earn(db, Chu, Moi, "PHIEN-W1", now);
        await db.SaveChangesAsync();
        Assert.Equal(1, await WelcomeBonus.RunActivatedAsync(db, now));
        Assert.Equal(30, (await WelcomeBonus.GrantAsync(db, Moi, WelcomeBonusKind.LienKetZalo, now))!.SoDiem);
        Assert.Equal(10 + 50 + 30, Balance(db, Moi, Chu));

        // Không thưởng lần hai.
        Assert.Null(await WelcomeBonus.GrantAsync(db, Moi, WelcomeBonusKind.KichHoat, now));
        Assert.Null(await WelcomeBonus.GrantAsync(db, Moi, WelcomeBonusKind.LienKetZalo, now));
        Assert.Equal(0, await WelcomeBonus.RunActivatedAsync(db, now));

        // Thưởng chào mừng không bị coi là "điểm thật đầu tiên" của thưởng giới thiệu.
        Assert.True(WelcomeBonusRules.IsBonusRef(WelcomeBonusRules.Ref(WelcomeBonusKind.KichHoat, Moi)));
    }

    [Fact]
    public async Task Welcome_bonus_off_or_not_activated_gives_nothing()
    {
        var now = DateTime.Now;
        await using var db = _dbf.Create();
        Earn(db, ChuTat, Moi, "PHIEN-W2", now);
        await db.SaveChangesAsync();
        Assert.Null(await WelcomeBonus.GrantAsync(db, Moi, WelcomeBonusKind.LienKetZalo, now)); // chủ đầu tư tắt
        (await db.Tenants.FindAsync(ChuTat))!.ThuongKichHoatDiem = 20;
        await db.SaveChangesAsync();
        Assert.Null(await WelcomeBonus.GrantAsync(db, Moi, WelcomeBonusKind.KichHoat, now)); // chưa đặt mật khẩu
        Assert.False(WelcomeBonusRules.ValidLevel(7));
    }

    [Fact]
    public async Task Find_referrer_and_ensure_code()
    {
        await using var db = _dbf.Create();
        Assert.Equal(NguoiGt, await Referrals.FindReferrerAsync(db, "abc234"));
        Assert.Null(await Referrals.FindReferrerAsync(db, "ZZZ999"));
        var code = await Referrals.EnsureCodeAsync(db, Moi);
        Assert.Equal(code, await Referrals.EnsureCodeAsync(db, Moi)); // giữ nguyên mã
    }

    [Fact]
    public void Review_rules()
    {
        Assert.Equal((4.3, 3), ReviewRules.Summary([5, 4, 4, 9]));
        Assert.Equal((0, 0), ReviewRules.Summary([]));
        Assert.Equal("Nam", ReviewRules.PublicName("Nguyễn Văn Nam", "0912345678"));
        Assert.Equal("Khách ***678", ReviewRules.PublicName(null, "0912345678"));
        Assert.False(ReviewRules.ValidStars(0));
    }
}
