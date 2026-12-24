using Microsoft.EntityFrameworkCore;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;

namespace TramHub.Tests;

/// <summary>Zalo OA giới thiệu ở trang gửi phiếu: chỉ hứa "gửi ảnh để tích điểm" khi OA đã kết nối.</summary>
public class ZaloOaPublicTests
{
    private readonly SystemDbFactory _dbf = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public ZaloOaPublicTests()
    {
        using var db = _dbf.Create();
        db.Tenants.AddRange(
            new Tenant { Id = 1, Ten = "A", Slug = "a", ZaloOaUrl = "https://zalo.me/chuoi" },
            new Tenant { Id = 2, Ten = "B", Slug = "b", EnableLoyalty = false, ZaloOaUrl = "https://zalo.me/b" });
        db.Stations.AddRange(
            new Station { Id = 1, TenantId = 1, MaTram = "T1", TenTram = "Trạm 1", ZaloOaUrl = "https://zalo.me/tram1" },
            new Station { Id = 2, TenantId = 1, MaTram = "T2", TenTram = "Trạm 2" });
        db.SaveChanges();
    }

    private async Task<ZaloOaPublic?> Get(string? tram, string? slug)
    {
        await using var db = _dbf.Create();
        return await ZaloOaResolver.ForPublicAsync(db, tram, slug);
    }

    [Fact]
    public async Task Without_connected_oa_uses_declared_link_for_contact_only()
    {
        Assert.Equal(new ZaloOaPublic("Trạm 1", "https://zalo.me/tram1", false), await Get("T1", null));
        Assert.Equal("https://zalo.me/chuoi", (await Get("T2", null))!.Link);
        Assert.Equal("https://zalo.me/chuoi", (await Get(null, "a"))!.Link);
        Assert.Null(await Get(null, null));
        Assert.Null(await Get(null, "b")); // chưa bật tích điểm
    }

    [Fact]
    public async Task Connected_oa_wins_over_declared_link()
    {
        await using (var db = _dbf.Create())
        {
            db.ZaloOas.Add(new ZaloOa { Id = 1, Ten = "OA chung", OaId = "111", AppId = "1", DangBat = true, OaSecretMaHoa = "x", AccessTokenMaHoa = "y" });
            await db.SaveChangesAsync();
        }
        var chung = new ZaloOaPublic("OA chung", "https://zalo.me/111", true);
        Assert.Equal(chung, await Get("T1", null));
        Assert.Equal(chung, await Get(null, null));
    }
}
