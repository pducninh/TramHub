using EVStation.Core.Shared;
using EVStation.Core.Shared.Directory;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Shared.Directory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EVStation.Tests;

/// <summary>Danh bạ trạm công khai tramhub.vn: đọc tọa độ, tỉnh/thành, tìm kiếm, quy tắc hiện công khai.</summary>
public class StationDirectoryTests
{
    // ---------------- Tọa độ ----------------

    [Theory]
    [InlineData("10.7769, 106.7009", 10.7769, 106.7009)]
    [InlineData("  (21.028511,105.804817) ", 21.028511, 105.804817)]
    [InlineData("10,7769 106,7009", 10.7769, 106.7009)]
    [InlineData("https://www.google.com/maps/place/Tr%E1%BA%A1m+s%E1%BA%A1c/@11.9404192,107.6385991,17z/data=!3m1!4b1!4m6!3m5!1s0x0:0x0!8m2!3d11.9404140!4d107.6411740", 11.940414, 107.641174)]
    [InlineData("https://www.google.com/maps/@16.0544,108.2022,15z", 16.0544, 108.2022)]
    [InlineData("https://maps.google.com/?q=12.2388,109.1967", 12.2388, 109.1967)]
    [InlineData("https://www.google.com/maps/search/?api=1&query=20.8449%2C106.6881", 20.8449, 106.6881)]
    public void GeoPoint_reads_coordinates_and_google_maps_links(string input, double lat, double lng)
    {
        Assert.True(GeoPoint.TryParse(input, out var p));
        Assert.Equal(lat, p.Lat, 6);
        Assert.Equal(lng, p.Lng, 6);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Trạm sạc Lê Duẩn")]
    [InlineData("https://maps.app.goo.gl/AbCdEf123")]
    [InlineData("95.1, 106.7")]
    [InlineData("0, 0")]
    public void GeoPoint_rejects_text_without_valid_coordinates(string? input)
    {
        Assert.False(GeoPoint.TryParse(input, out _));
    }

    [Fact]
    public void Distance_hanoi_to_saigon_is_about_1140_km()
    {
        var hn = new GeoPoint(21.0285, 105.8542);
        var hcm = new GeoPoint(10.7769, 106.7009);
        Assert.InRange(hn.DistanceKm(hcm), 1120, 1160);
        Assert.Equal(0, hn.DistanceKm(hn), 6);
    }

    [Fact]
    public void Directions_link_opens_google_maps_with_invariant_decimal()
    {
        Assert.Equal("https://www.google.com/maps/dir/?api=1&destination=10.7769,106.7009",
            new GeoPoint(10.7769, 106.7009).DirectionsUrl());
    }

    // ---------------- Tỉnh / thành ----------------

    [Fact]
    public void There_are_34_unique_provinces_after_2025_merger()
    {
        Assert.Equal(34, Provinces.All.Count);
        Assert.Equal(34, Provinces.All.Select(Core.Shared.Text.TextNormalizer.Key).Distinct().Count());
    }

    [Theory]
    [InlineData("Tỉnh Lâm Đồng", "Lâm Đồng")]
    [InlineData("lam dong", "Lâm Đồng")]
    [InlineData("Thành phố Hồ Chí Minh", "TP Hồ Chí Minh")]
    [InlineData("TP. HCM", "TP Hồ Chí Minh")]
    [InlineData("Thừa Thiên Huế", "Huế")]
    [InlineData("Đà Nẵng", "Đà Nẵng")]
    [InlineData("Đắk Nông", null)] // đã sáp nhập vào Lâm Đồng — không còn là tỉnh
    [InlineData("", null)]
    public void Province_names_are_normalized_to_the_official_list(string raw, string? expected)
    {
        Assert.Equal(expected, Provinces.Normalize(raw));
    }

    // ---------------- Tìm kiếm ----------------

    private static PublicStation P(int id, string ten, string? diaChi, string? tinh, GeoPoint? viTri = null,
        StationAmenity tienIch = StationAmenity.None, params StationService[] dv) => new()
    {
        Id = id, MaTram = "C.T" + id, TenTram = ten, DiaChi = diaChi, TinhThanh = tinh, ViTri = viTri,
        TienIch = tienIch, DichVu = dv, TenantId = 1, ChuDauTu = "Chủ A",
        SearchKey = StationDirectoryRules.BuildSearchKey(ten, "C.T" + id, diaChi, tinh, "Chủ A"),
    };

    private static readonly PublicStation[] Sample =
    [
        P(1, "Trạm sạc Lê Duẩn", "123 Lê Duẩn, Hải Châu", "Đà Nẵng", new GeoPoint(16.0710, 108.2140), StationAmenity.Cafe | StationAmenity.Wifi, StationService.TichDiem),
        P(2, "Trạm Kiến Đức", "Thôn 5, Xã Kiến Đức", "Lâm Đồng", new GeoPoint(11.9404, 107.6386), StationAmenity.Mo24h),
        P(3, "Trạm Ngũ Hành Sơn", "Lê Văn Hiến", "Đà Nẵng", new GeoPoint(16.0020, 108.2630), StationAmenity.Cafe, StationService.TichDiem),
        P(4, "Trạm chưa có tọa độ", "Hội An", "Đà Nẵng"),
    ];

    [Fact]
    public void Search_is_accent_insensitive_and_every_word_must_match()
    {
        var hits = StationDirectoryRules.Search(Sample, new StationSearchQuery { Q = "le duan da nang" });
        Assert.Equal([1], hits.Select(h => h.Station.Id));

        Assert.Equal([2], StationDirectoryRules.Search(Sample, new StationSearchQuery { Q = "KIẾN ĐỨC" }).Select(h => h.Station.Id));
        Assert.Equal([2], StationDirectoryRules.Search(Sample, new StationSearchQuery { Q = "c.t2" }).Select(h => h.Station.Id));
        Assert.Empty(StationDirectoryRules.Search(Sample, new StationSearchQuery { Q = "le duan lam dong" }));
    }

    [Fact]
    public void Name_matches_rank_before_address_matches()
    {
        // "le" có trong tên trạm 1 và trong địa chỉ trạm 3 → trạm khớp tên đứng trước.
        var hits = StationDirectoryRules.Search(Sample, new StationSearchQuery { Q = "le" });
        Assert.Equal(1, hits[0].Station.Id);
        Assert.Contains(hits, h => h.Station.Id == 3);
    }

    [Fact]
    public void Filters_by_province_service_and_all_requested_amenities()
    {
        Assert.Equal([1, 3, 4], StationDirectoryRules.Search(Sample, new StationSearchQuery { TinhThanh = "Thành phố Đà Nẵng" })
            .Select(h => h.Station.Id).Order());
        Assert.Equal([1, 3], StationDirectoryRules.Search(Sample, new StationSearchQuery { DichVu = StationService.TichDiem })
            .Select(h => h.Station.Id).Order());
        Assert.Equal([1], StationDirectoryRules.Search(Sample, new StationSearchQuery { TienIch = StationAmenity.Cafe | StationAmenity.Wifi })
            .Select(h => h.Station.Id));
    }

    [Fact]
    public void Near_me_sorts_by_distance_puts_unlocated_last_and_respects_radius()
    {
        var me = new GeoPoint(16.0680, 108.2200); // trung tâm Đà Nẵng
        var hits = StationDirectoryRules.Search(Sample, new StationSearchQuery { GanToi = me });
        Assert.Equal([1, 3, 2, 4], hits.Select(h => h.Station.Id));
        Assert.True(hits[0].KhoangCachKm < 1);
        Assert.Null(hits[3].KhoangCachKm);

        var within = StationDirectoryRules.Search(Sample, new StationSearchQuery { GanToi = me, BanKinhKm = 20 });
        Assert.Equal([1, 3], within.Select(h => h.Station.Id));
    }

    [Fact]
    public void Take_is_clamped()
    {
        Assert.Single(StationDirectoryRules.Search(Sample, new StationSearchQuery { Take = 0 }));
        Assert.Equal(4, StationDirectoryRules.Search(Sample, new StationSearchQuery { Take = 100000 }).Count);
    }

    [Fact]
    public void Public_services_come_from_tenant_plan_but_only_released_modules()
    {
        var full = new Tenant { EnableLoyalty = true, EnablePos = true, EnableCarWashIoT = true };
        var services = StationDirectoryRules.Services(full);
        Assert.Contains(StationService.TichDiem, services);
        // POS / rửa xe bật trong gói nhưng chưa phát hành → không quảng cáo trên trang công khai.
        foreach (var s in services)
            Assert.Contains(s, StationDirectoryRules.ReleasedServices());

        Assert.Empty(StationDirectoryRules.Services(new Tenant { EnableLoyalty = false }));
    }

    [Fact]
    public void Public_record_never_exposes_internal_station_fields()
    {
        var props = typeof(PublicStation).GetProperties().Select(p => p.Name).ToHashSet();
        Assert.DoesNotContain(nameof(Station.DonGiaKwh), props);
        Assert.DoesNotContain(nameof(Station.TenNhanDien), props);
        Assert.DoesNotContain(nameof(Station.HienThiCongKhai), props);
    }

    // ---------------- Danh bạ trên CSDL ----------------

    private static (StationDirectory Dir, DbContextOptions<AppDbContext> Options) Directory()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        using (var db = new AppDbContext(options, new FixedTenantContext(null, isSuperAdmin: true)))
        {
            db.Tenants.AddRange(
                new Tenant { Id = 1, Ten = "Chủ A" },
                new Tenant { Id = 2, Ten = "Chủ B (tạm ngưng)", DangHoatDong = false },
                new Tenant { Id = 3, Ten = "Chủ C", EnableLoyalty = false });
            db.Stations.AddRange(
                new Station { Id = 1, TenantId = 1, MaTram = "C.A1", TenTram = "Trạm A1", TinhThanh = "Đà Nẵng", ViDo = 16.07, KinhDo = 108.21, DonGiaKwh = 3858 },
                new Station { Id = 2, TenantId = 1, MaTram = "C.A2", TenTram = "Trạm A2 (ẩn)", HienThiCongKhai = false },
                new Station { Id = 3, TenantId = 1, MaTram = "C.A3", TenTram = "Trạm A3 (ngừng)", DangHoatDong = false },
                new Station { Id = 4, TenantId = 2, MaTram = "C.B1", TenTram = "Trạm B1" },
                new Station { Id = 5, TenantId = 3, MaTram = "C.C1", TenTram = "Trạm C1", TinhThanh = "Huế" });
            db.SaveChanges();
        }
        var dir = new StationDirectory(new SystemDbFactory(options), new StationDirectoryCache(), TimeProvider.System);
        return (dir, options);
    }

    [Fact]
    public async Task Only_visible_active_stations_of_active_tenants_are_listed()
    {
        var (dir, _) = Directory();
        var all = await dir.AllAsync();
        Assert.Equal(["C.A1", "C.C1"], all.Select(s => s.MaTram).Order());

        var a1 = all.Single(s => s.MaTram == "C.A1");
        Assert.Equal([StationService.TichDiem], a1.DichVu);
        Assert.Equal(new GeoPoint(16.07, 108.21), a1.ViTri);
        Assert.Empty(all.Single(s => s.MaTram == "C.C1").DichVu); // chủ đầu tư không bật tích điểm

        var sum = StationDirectory.Summarize(all);
        Assert.Equal((2, 2, 2), (sum.SoTram, sum.SoTinh, sum.SoChuDauTu));
    }

    [Fact]
    public async Task Find_by_code_is_case_insensitive_and_hidden_stations_are_not_found()
    {
        var (dir, _) = Directory();
        Assert.Equal("C.A1", (await dir.FindAsync("c.a1"))?.MaTram);
        Assert.Null(await dir.FindAsync("C.A2"));
        Assert.Null(await dir.FindAsync("C.B1"));
        Assert.Null(await dir.FindAsync(null));
    }

    [Fact]
    public async Task Saving_a_station_refreshes_the_cached_directory_immediately()
    {
        var (dir, options) = Directory();
        Assert.Equal(2, (await dir.AllAsync()).Count);

        await using (var db = new AppDbContext(options, new FixedTenantContext(1, userId: "u1")))
        {
            var st = await db.Stations.SingleAsync(s => s.Id == 2);
            st.HienThiCongKhai = true;
            await db.SaveChangesAsync();
        }
        Assert.Equal(3, (await dir.AllAsync()).Count);
    }
}
