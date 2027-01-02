using Microsoft.EntityFrameworkCore;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Fleet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;

namespace TramHub.Tests;

/// <summary>Bảng xếp hạng khách sạc nhiều theo tháng.</summary>
public class LeaderboardTests
{
    private static readonly DateTime Thang = new(2027, 1, 1);

    private static LeaderRow Row(int id, decimal kwh, int phien = 1, string? ten = null, bool kichHoat = true, int ngay = 5) =>
        new(id, "0912345" + id.ToString("000"), ten, kichHoat, phien, kwh, Thang.AddDays(ngay));

    [Fact]
    public void Ranks_by_kwh_then_sessions_then_who_got_there_first()
    {
        var bang = LeaderboardRules.Rank([Row(1, 50), Row(2, 80, 2), Row(3, 80, 3), Row(4, 0), Row(5, 50, ngay: 3)]);
        Assert.Equal([3, 2, 5, 1], bang.Select(e => e.Khach.CustomerId));
        Assert.Equal(new LeaderPosition(3, 4, 50, 1, 30), LeaderboardRules.Position(bang, 5));
        Assert.Null(LeaderboardRules.Position(bang, 3)!.ConThieuKwh);
        Assert.Null(LeaderboardRules.Position(bang, 4));
    }

    [Fact]
    public void Other_customers_never_see_the_phone_number()
    {
        Assert.Equal("Nam", LeaderboardRules.PublicName(Row(1, 1, ten: "Trần Văn Nam")));
        Assert.Equal("Khách ***001", LeaderboardRules.PublicName(Row(1, 1, ten: "Trần Văn Nam", kichHoat: false)));
        var tin = ZaloText.Leaderboard("Trạm A", Thang, LeaderboardRules.Rank([Row(1, 90, ten: "Trần Văn Nam"), Row(2, 1234.5m), Row(3, 10)]), 3, false, "Hạng 1 tặng 200 điểm");
        Assert.DoesNotContain("0912345", tin);
        Assert.Contains("1. Khách ***002: 1.234,5 kWh", tin);
        Assert.Contains("3. Bạn: 10 kWh", tin);
        Assert.Contains("hạng 3/3", tin);
        Assert.Contains("Hạng 1 tặng 200 điểm", tin);

        var it = ZaloText.Leaderboard("Trạm A", Thang, LeaderboardRules.Rank([Row(1, 90, ten: "Nam"), Row(3, 10)]), 3, false, null);
        Assert.DoesNotContain("Nam", it);   // ít khách quá thì chưa hiện ai
        Assert.Contains("chưa đủ khách", it);
    }

    [Theory]
    [InlineData("2026-12", 2026, 12)]
    [InlineData("2027-02", 2027, 1)]
    [InlineData("2025-01", 2027, 1)]
    [InlineData("abc", 2027, 1)]
    [InlineData(null, 2027, 1)]
    public void Month_is_limited_to_recent_ones(string? thang, int nam, int th) =>
        Assert.Equal(new DateTime(nam, th, 1), LeaderboardRules.ParseThang(thang, new(2027, 1, 20), 12));

    [Fact]
    public void Result_is_provisional_until_late_photos_are_no_longer_accepted()
    {
        Assert.True(LeaderboardRules.TamTinh(Thang, new(2027, 2, 8)));
        Assert.False(LeaderboardRules.TamTinh(Thang, new(2027, 2, 9)));
    }

    [Theory]
    [InlineData("Xếp hạng", null)]
    [InlineData("AN XEP HANG", "an")]
    [InlineData("hiện xếp hạng", "hien")]
    public void Zalo_commands(string text, string? value) =>
        Assert.Equal(new ZaloCommand(ZaloCommandKind.XepHang, value), ZaloCommandParser.Parse(text));

    [Fact]
    public async Task Counts_only_credited_sessions_of_this_owner_and_month()
    {
        var o = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new AppDbContext(o, new FixedTenantContext(null, isSuperAdmin: true));
        db.Tenants.AddRange(
            new Tenant { Id = 1, Ten = "A", Slug = "a", BangXepHang = LeaderboardMode.KhongDoiXe, Stations = [new() { Id = 1, MaTram = "A1", TenTram = "A1" }] },
            new Tenant { Id = 2, Ten = "B", Slug = "b", Stations = [new() { Id = 2, MaTram = "B1", TenTram = "B1" }] },
            new Tenant { Id = 3, Ten = "C", Slug = "c", BangXepHang = LeaderboardMode.TatCa });
        for (var i = 1; i <= 6; i++)
            db.Customers.Add(new Customer { Id = i, SoDienThoai = $"091234500{i}", AnXepHang = i == 4, DangHoatDong = i != 5 });
        db.FleetCompanies.Add(new FleetCompany { Id = 1, TenantId = 1, Ten = "Taxi", Drivers = [new() { TenantId = 1, SoDienThoai = "0912345003" }] });
        long n = 0;
        void Sac(int khach, decimal kwh, DateTime xong, int tenant = 1, ClaimStatus tt = ClaimStatus.DaXacNhan)
        {
            n++;
            db.ChargingSessions.Add(new ChargingSession { Id = n, TenantId = tenant, StationId = tenant, MaPhien = "S" + n, BatDau = xong.AddHours(-2), KetThuc = xong, Kwh = kwh });
            db.PointClaims.Add(new PointClaim { Id = n, TenantId = tenant, StationId = tenant, CustomerId = khach, MaPhien = "S" + n, SessionId = n, TrangThai = tt, BatDauTheoMa = xong.AddHours(-2) });
        }
        Sac(1, 20, Thang.AddHours(1));                                  // bắt đầu 31/12, xong 01/01 → tính tháng 1
        Sac(1, 15, Thang.AddDays(3));
        Sac(1, 100, Thang.AddMonths(1).AddHours(1));                    // xong tháng 2
        Sac(1, 100, Thang.AddDays(4), tenant: 2);                       // chủ trạm khác
        Sac(2, 30, Thang.AddDays(2));
        Sac(2, 50, Thang.AddDays(5), tt: ClaimStatus.CanXemLai);        // chưa cộng điểm
        Sac(3, 500, Thang.AddDays(6));                                  // tài xế doanh nghiệp
        Sac(4, 400, Thang.AddDays(6));                                  // tự ẩn
        Sac(5, 300, Thang.AddDays(6));                                  // tài khoản đã xóa / khóa
        await db.SaveChangesAsync();

        var bang = await Leaderboard.LoadAsync(db, 1, LeaderboardMode.KhongDoiXe, Thang);
        Assert.Equal([(1, 35m, 2), (2, 30m, 1)], bang.Select(e => (e.Khach.CustomerId, e.Khach.Kwh, e.Khach.SoPhien)));
        Assert.Equal([3, 1, 2], (await Leaderboard.LoadAsync(db, 1, LeaderboardMode.TatCa, Thang)).Select(e => e.Khach.CustomerId));
        Assert.Empty(await Leaderboard.LoadAsync(db, 1, LeaderboardMode.Tat, Thang));
        Assert.Equal(1, await Leaderboard.PendingAsync(db, Thang));

        await Leaderboard.SetHiddenAsync(db, 1, true);
        Assert.Equal([2], (await Leaderboard.LoadAsync(db, 1, LeaderboardMode.KhongDoiXe, Thang)).Select(e => e.Khach.CustomerId));

        // Chỉ nơi đang bật và còn trạm nhận tích điểm.
        Assert.Equal([1], (await Leaderboard.OpenTenantsAsync(db, [1, 2, 3])).Select(t => t.Id));
    }

    [Fact]
    public void Program_terms_mention_the_ranking_only_when_it_is_on()
    {
        Assert.DoesNotContain(ProgramTerms.Sections(new()), s => s.Id == "xep-hang");
        var muc = ProgramTerms.Sections(new() { XepHang = LeaderboardMode.TatCa, GiaiThuongXepHang = "Hạng 1: 200 điểm" }).Single(s => s.Id == "xep-hang");
        Assert.Equal("Giải thưởng: Hạng 1: 200 điểm", muc.Y[0]);
        Assert.DoesNotContain(muc.Y, y => y.Contains("tài xế"));
    }
}
