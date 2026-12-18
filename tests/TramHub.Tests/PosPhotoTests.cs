using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace TramHub.Tests;

/// <summary>Ảnh món (thực đơn kiểu KiotViet): lưu / thay / bỏ ảnh, ảnh lỗi không lưu gì, đường dẫn, ô thay ảnh theo nhóm.</summary>
public class PosPhotoTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "th-mon-" + Guid.NewGuid().ToString("N"));
    private readonly StorageOptions _storage;
    private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
        .Options;

    public PosPhotoTests()
    {
        _storage = new StorageOptions { Root = _root };
        using var db = new AppDbContext(_options, new FixedTenantContext(null, isSuperAdmin: true));
        db.Tenants.AddRange(new Tenant { Id = 1, Ten = "Chủ A" }, new Tenant { Id = 2, Ten = "Chủ B" });
        db.PosProducts.Add(new PosProduct { Id = 5, TenantId = 1, Ten = "Cà phê sữa", Nhom = "Cà phê", Gia = 25000 });
        db.PosProducts.Add(new PosProduct { Id = 6, TenantId = 2, Ten = "Trà đào", Nhom = "Trà", Gia = 30000 });
        db.SaveChanges();
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* bỏ qua */ }
    }

    private AppDbContext Db(int tenant) => new(_options, new FixedTenantContext(tenant));

    private PosPhotos Service(AppDbContext db, int tenant) =>
        new(db, _storage, new FixedTenantContext(tenant), NullLogger<PosPhotos>.Instance);

    private static PhotoUpload Png(int w, int h)
    {
        using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(bmp)) c.Clear(SKColors.SaddleBrown);
        using var img = SKImage.FromBitmap(bmp);
        var bytes = img.Encode(SKEncodedImageFormat.Png, 90).ToArray();
        return new PhotoUpload(new MemoryStream(bytes), bytes.Length, "mon.png");
    }

    private string FileOf(int tenant, string name, bool thumb) => _storage.Resolve(PosPhotoRules.RelativePath(tenant, name, thumb));

    [Fact]
    public async Task Saving_with_photo_writes_large_and_thumbnail_jpeg()
    {
        await using var db = Db(1);
        var p = await db.PosProducts.FirstAsync(x => x.Id == 5);
        p.MoTa = "Phin truyền thống";

        var r = await Service(db, 1).SaveAsync(p, Png(2400, 1800), xoaAnh: false);

        Assert.True(r.Ok, r.Error);
        Assert.True(PosPhotoRules.IsValidName(p.AnhTep));
        using var large = SKBitmap.Decode(FileOf(1, p.AnhTep!, thumb: false));
        using var thumb = SKBitmap.Decode(FileOf(1, p.AnhTep!, thumb: true));
        Assert.Equal((1080, 810), (large.Width, large.Height));
        Assert.Equal((480, 360), (thumb.Width, thumb.Height));

        await using var check = Db(1);
        var saved = await check.PosProducts.FirstAsync(x => x.Id == 5);
        Assert.Equal(p.AnhTep, saved.AnhTep);
        Assert.Equal("Phin truyền thống", saved.MoTa);
    }

    [Fact]
    public async Task New_product_gets_photo_under_current_tenant_folder()
    {
        await using var db = Db(2);
        var p = new PosProduct { Ten = "Bánh mì", Gia = 20000 };
        db.PosProducts.Add(p);

        var r = await Service(db, 2).SaveAsync(p, Png(300, 300), xoaAnh: false);

        Assert.True(r.Ok, r.Error);
        Assert.Equal(2, p.TenantId);
        Assert.True(File.Exists(FileOf(2, p.AnhTep!, thumb: false)));
        Assert.Equal($"/anh/pos/2/{p.AnhTep}_t.jpg", PosPhotoRules.UrlOf(p));
    }

    [Fact]
    public async Task Replacing_photo_deletes_old_files_and_removing_clears_it()
    {
        await using var db = Db(1);
        var p = await db.PosProducts.FirstAsync(x => x.Id == 5);
        var svc = Service(db, 1);
        Assert.True((await svc.SaveAsync(p, Png(500, 500), false)).Ok);
        var first = p.AnhTep!;

        Assert.True((await svc.SaveAsync(p, Png(600, 400), false)).Ok);
        var second = p.AnhTep!;
        Assert.NotEqual(first, second);
        Assert.False(File.Exists(FileOf(1, first, thumb: false)));
        Assert.False(File.Exists(FileOf(1, first, thumb: true)));
        Assert.True(File.Exists(FileOf(1, second, thumb: true)));

        Assert.True((await svc.SaveAsync(p, null, xoaAnh: true)).Ok);
        Assert.Null(p.AnhTep);
        Assert.False(File.Exists(FileOf(1, second, thumb: false)));
        await using var check = Db(1);
        Assert.Null((await check.PosProducts.FirstAsync(x => x.Id == 5)).AnhTep);
    }

    [Fact]
    public async Task Invalid_image_saves_nothing_and_keeps_old_photo()
    {
        await using var db = Db(1);
        var p = await db.PosProducts.FirstAsync(x => x.Id == 5);
        var svc = Service(db, 1);
        Assert.True((await svc.SaveAsync(p, Png(400, 400), false)).Ok);
        var old = p.AnhTep;

        p.Ten = "Tên mới chưa lưu";
        var junk = "không phải ảnh"u8.ToArray();
        var r = await svc.SaveAsync(p, new PhotoUpload(new MemoryStream(junk), junk.Length, "a.jpg"), false);

        Assert.False(r.Ok);
        Assert.Equal(old, p.AnhTep);
        Assert.True(File.Exists(FileOf(1, old!, thumb: false)));
        await using var check = Db(1);
        Assert.Equal("Cà phê sữa", (await check.PosProducts.FirstAsync(x => x.Id == 5)).Ten);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_root, "pos-photos", "1")).Length);
    }

    [Fact]
    public async Task Oversized_upload_is_rejected()
    {
        await using var db = Db(1);
        var p = await db.PosProducts.FirstAsync(x => x.Id == 5);
        var r = await Service(db, 1).SaveAsync(p, new PhotoUpload(new MemoryStream(), PosPhotoRules.MaxUploadBytes + 1, "to.jpg"), false);
        Assert.False(r.Ok);
        Assert.Null(p.AnhTep);
    }

    [Fact]
    public void Url_and_path_only_accept_random_names()
    {
        Assert.Null(PosPhotoRules.UrlOf(new PosProduct { TenantId = 1, AnhTep = "../../secret" }));
        Assert.Null(PosPhotoRules.UrlOf(new PosProduct { TenantId = 1 }));
        var name = PosPhotoRules.NewName();
        Assert.Equal($"/anh/pos/1/{name}.jpg", PosPhotoRules.UrlOf(new PosProduct { TenantId = 1, AnhTep = name }, thumb: false));
        Assert.Equal(Path.Combine("pos-photos", "7", name + "_t.jpg"), PosPhotoRules.RelativePath(7, name, thumb: true));
    }

    [Theory]
    [InlineData("Cà phê", "coffee")]
    [InlineData("Trà sữa", "tea")]
    [InlineData("Nước ngọt", "drink")]
    [InlineData("Đồ ăn", "food")]
    [InlineData("Bánh mì", "food")]
    [InlineData(null, "other")]
    [InlineData("Quà lưu niệm", "other")]
    public void Placeholder_tile_follows_group(string? nhom, string tone) =>
        Assert.Equal(tone, PosPhotoRules.Tile(nhom).Tone);

    [Fact]
    public void Groups_follow_standard_order_with_custom_groups_before_khac()
    {
        var menu = new[] { "Khác", "Đồ ăn", "Kem", null, "Cà phê", "Nước" }
            .Select((n, i) => new PosProduct { Id = i, Ten = "M" + i, Nhom = n }).ToList();
        var keys = PosPhotoRules.Groups(menu).Select(g => g.Key).ToList();
        Assert.Equal(["Cà phê", "Nước", "Đồ ăn", "Kem", "Khác"], keys);
        Assert.Equal(2, PosPhotoRules.Groups(menu).Single(g => g.Key == "Khác").Count()); // null gộp vào "Khác"
    }

    [Fact]
    public void Description_is_trimmed_and_capped()
    {
        Assert.Null(PosPhotoRules.CleanMoTa("   "));
        Assert.Equal("Ít đá, không đường", PosPhotoRules.CleanMoTa("  Ít đá,\n  không   đường "));
        Assert.Equal(PosPhotoRules.MaxMoTa, PosPhotoRules.CleanMoTa(new string('a', 500))!.Length);
    }

    // ---------------- Logo quầy / quán ----------------

    [Fact]
    public async Task Shop_and_counter_logos_are_saved_small_and_replace_old_files()
    {
        await using var db = Db(1);
        db.Stations.Add(new Station { Id = 10, TenantId = 1, MaTram = "C.A", TenTram = "Trạm A" });
        var shop = new PosShop { StationId = 10, Ten = "Quán Mây" };
        db.PosShops.Add(shop);
        var setting = new PosSetting();
        db.PosSettings.Add(setting);
        await db.SaveChangesAsync();
        var svc = Service(db, 1);

        Assert.True((await svc.SaveLogoAsync(shop, Png(2000, 2000), false)).Ok);
        Assert.True((await svc.SaveLogoAsync(setting, Png(900, 300), false)).Ok);
        using (var big = SKBitmap.Decode(FileOf(1, shop.LogoTep!, thumb: false)))
        using (var small = SKBitmap.Decode(FileOf(1, shop.LogoTep!, thumb: true)))
        {
            Assert.Equal((512, 512), (big.Width, big.Height));
            Assert.Equal((160, 160), (small.Width, small.Height));
        }

        var first = shop.LogoTep!;
        Assert.True((await svc.SaveLogoAsync(shop, Png(400, 400), false)).Ok);
        Assert.False(File.Exists(FileOf(1, first, thumb: false)));
        Assert.True((await svc.SaveLogoAsync(shop, null, xoaLogo: true)).Ok);
        Assert.Null(shop.LogoTep);

        await using var check = Db(1);
        Assert.NotNull((await check.PosSettings.SingleAsync()).LogoTep);
        Assert.Null((await check.PosShops.SingleAsync()).LogoTep);
    }

    [Fact]
    public void Owner_shop_borrows_counter_logo_but_partner_shop_never_does()
    {
        var name = PosPhotoRules.NewName();
        var setting = new PosSetting { TenantId = 1, LogoTep = name };
        var owner = new PosShop { TenantId = 1, Ten = "Quán nhà", LaCuaChuTram = true };
        var partner = new PosShop { TenantId = 1, Ten = "Quán đối tác", LaCuaChuTram = false };

        Assert.Equal($"/anh/pos/1/{name}_t.jpg", PosShopRules.LogoOf(null, setting));
        Assert.Equal($"/anh/pos/1/{name}_t.jpg", PosShopRules.LogoOf(owner, setting));
        Assert.Null(PosShopRules.LogoOf(partner, setting));

        var own = PosPhotoRules.NewName();
        partner.LogoTep = own;
        Assert.Equal($"/anh/pos/1/{own}_t.jpg", PosShopRules.LogoOf(partner, setting));
        Assert.Equal($"/anh/pos/1/{own}.jpg", PosShopRules.Checkout(partner, setting, "Quầy").LogoUrl);
        Assert.Null(PosShopRules.Checkout(new PosShop { TenantId = 1, Ten = "Không logo" }, setting, "Quầy").LogoUrl);
        Assert.Null(PosPhotoRules.LogoUrl(1, "../x"));
    }

    // ---------------- Số liệu Trang quán ----------------

    private static PosOrder Paid(DateTime at, decimal tien, params (int? Id, string Ten, int Sl, decimal Gia)[] lines) => new()
    {
        TrangThai = PosOrderStatus.DaThanhToan, ThanhToanLuc = at, TaoLuc = at, TongTien = tien, TienMat = tien,
        Lines = lines.Select((l, i) => new PosOrderLine { Id = i + 1, ProductId = l.Id, TenMon = l.Ten, SoLuong = l.Sl, DonGia = l.Gia }).ToList(),
    };

    [Fact]
    public void Shop_dashboard_counts_paid_orders_by_payment_time()
    {
        var today = new DateTime(2026, 12, 14);
        var orders = new List<PosOrder>
        {
            Paid(today.AddHours(9), 50000, (1, "Cà phê sữa", 2, 25000)),
            Paid(today.AddHours(10), 30000, (2, "Trà đào", 1, 30000)),
            Paid(today.AddDays(-1).AddHours(8), 40000, (1, "Cà phê sữa", 1, 25000), (null, "Bánh bao", 1, 15000)),
            Paid(new DateTime(2026, 12, 1, 7, 0, 0), 25000, (1, "Cà phê (tên cũ)", 1, 25000)),
            Paid(new DateTime(2026, 11, 30, 22, 0, 0), 99000, (3, "Tháng trước", 9, 11000)),
            new() { TrangThai = PosOrderStatus.DaHuy, ThanhToanLuc = today.AddHours(11), TongTien = 70000 },
            new() { TrangThai = PosOrderStatus.ChoThanhToan, TaoLuc = today.AddHours(12), TongTien = 20000 },
        };

        var d = PosShopStats.Build(orders, today);

        Assert.Equal((2, 80000m, 40000m), (d.HomNay.SoDon, d.HomNay.DoanhThu, d.HomNay.TrungBinhDon));
        Assert.Equal((1, 40000m), (d.HomQua.SoDon, d.HomQua.DoanhThu));
        Assert.Equal((3, 120000m), (d.BayNgay.SoDon, d.BayNgay.DoanhThu));
        Assert.Equal((4, 145000m), (d.ThangNay.SoDon, d.ThangNay.DoanhThu)); // không tính 30/11
        Assert.Equal(7, d.TheoNgay.Count);
        Assert.Equal((today, 80000m), (d.TheoNgay[^1].Ngay, d.TheoNgay[^1].DoanhThu));

        var top = d.BanChay[0];
        Assert.Equal((1, 4), (top.ProductId, top.SoLuong)); // gộp theo mã món dù tên đổi
        Assert.Contains(d.BanChay, t => t.ProductId == null && t.TenMon == "Bánh bao");
        Assert.DoesNotContain(d.BanChay, t => t.TenMon == "Tháng trước");
        Assert.Equal("+100%", PosShopStats.Change(d.HomNay.DoanhThu, d.HomQua.DoanhThu));
        Assert.Null(PosShopStats.Change(5, 0));
        Assert.Equal(new DateTime(2026, 12, 1), PosShopStats.LoadFrom(today));
        Assert.Equal(new DateTime(2026, 11, 28), PosShopStats.LoadFrom(new DateTime(2026, 12, 4)));
    }
}
