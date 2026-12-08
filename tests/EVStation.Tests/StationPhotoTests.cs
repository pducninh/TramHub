using System.Text;
using EVStation.Core.Shared;
using EVStation.Core.Shared.Media;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Shared;
using EVStation.Infrastructure.Shared.Discovery;
using EVStation.Infrastructure.Shared.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace EVStation.Tests;

/// <summary>Ảnh giới thiệu trạm: xử lý ảnh (xoay EXIF, thu nhỏ, bỏ EXIF), giới hạn 8 ảnh, ảnh bìa, cách ly chủ đầu tư.</summary>
public class StationPhotoTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "evs-photo-" + Guid.NewGuid().ToString("N"));
    private readonly StorageOptions _storage;
    private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
        .Options;

    public StationPhotoTests()
    {
        _storage = new StorageOptions { Root = _root };
        using var db = new AppDbContext(_options, new FixedTenantContext(null, isSuperAdmin: true));
        db.Tenants.AddRange(new Tenant { Id = 1, Ten = "Chủ A" }, new Tenant { Id = 2, Ten = "Chủ B" });
        db.Stations.AddRange(
            new Station { Id = 10, TenantId = 1, MaTram = "C.A", TenTram = "Trạm A", TinhThanh = "Huế" },
            new Station { Id = 20, TenantId = 2, MaTram = "C.B", TenTram = "Trạm B" });
        db.SaveChanges();
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* bỏ qua */ }
    }

    // ---------------- Ảnh mẫu ----------------

    private static byte[] MakeImage(int w, int h, SKEncodedImageFormat format = SKEncodedImageFormat.Png, bool transparent = false)
    {
        using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(transparent ? SKColors.Transparent : SKColors.SkyBlue);
            using var red = new SKPaint { Color = SKColors.Red };
            c.DrawRect(0, 0, w / 4f, h / 4f, red); // ô đỏ ở góc trên-trái để nhận hướng
        }
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(format, 90).ToArray();
    }

    /// <summary>Chèn khối EXIF (APP1) chỉ có thẻ Orientation vào sau SOI của tệp JPEG.</summary>
    private static byte[] WithExifOrientation(byte[] jpeg, ushort orientation)
    {
        var tiff = new byte[]
        {
            (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, // đầu TIFF big-endian, IFD0 ở offset 8
            0, 1,                                    // 1 mục
            0x01, 0x12, 0, 3, 0, 0, 0, 1, (byte)(orientation >> 8), (byte)orientation, 0, 0, // Orientation SHORT
            0, 0, 0, 0,                              // không có IFD tiếp
        };
        var payload = Encoding.ASCII.GetBytes("Exif\0\0").Concat(tiff).ToArray();
        var len = payload.Length + 2;
        var app1 = new byte[] { 0xFF, 0xE1, (byte)(len >> 8), (byte)len }.Concat(payload);
        return jpeg.Take(2).Concat(app1).Concat(jpeg.Skip(2)).ToArray();
    }

    private static ImageProcessResult Process(byte[] bytes) =>
        ImageProcessor.Process(new MemoryStream(bytes), StationPhotoRules.LongEdge, StationPhotoRules.ThumbLongEdge,
            StationPhotoRules.JpegQuality, StationPhotoRules.MaxSourcePixels);

    private static bool IsJpeg(byte[] b) => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8;
    private static bool HasExif(byte[] b) => Encoding.ASCII.GetString(b).Contains("Exif\0");

    // ---------------- Xử lý ảnh ----------------

    [Fact]
    public void Large_png_is_shrunk_to_jpeg_and_thumbnail()
    {
        var r = Process(MakeImage(3200, 1600));
        Assert.True(r.Ok, r.Error);
        Assert.Equal((1600, 800), (r.Large!.Width, r.Large.Height));
        Assert.Equal((640, 320), (r.Thumb!.Width, r.Thumb.Height));
        Assert.True(IsJpeg(r.Large.Jpeg));
        Assert.True(IsJpeg(r.Thumb.Jpeg));
    }

    [Fact]
    public void Small_images_are_not_upscaled_and_transparent_background_becomes_white()
    {
        var r = Process(MakeImage(400, 300, transparent: true));
        Assert.True(r.Ok, r.Error);
        Assert.Equal((400, 300), (r.Large!.Width, r.Large.Height));
        using var decoded = SKBitmap.Decode(r.Large.Jpeg);
        var px = decoded.GetPixel(300, 250); // vùng trong suốt cũ
        Assert.True(px.Red > 240 && px.Green > 240 && px.Blue > 240, $"Nền phải trắng, đang là {px}");
    }

    [Fact]
    public void Exif_orientation_is_applied_and_exif_is_stripped()
    {
        var src = WithExifOrientation(MakeImage(800, 400, SKEncodedImageFormat.Jpeg), 6); // xoay 90° theo chiều kim đồng hồ
        Assert.True(HasExif(src));

        var r = Process(src);
        Assert.True(r.Ok, r.Error);
        Assert.Equal((400, 800), (r.Large!.Width, r.Large.Height));
        Assert.False(HasExif(r.Large.Jpeg));
        Assert.False(HasExif(r.Thumb!.Jpeg));

        // Ô đỏ góc trên-trái của ảnh gốc → sau khi xoay phải nằm góc trên-PHẢI.
        using var d = SKBitmap.Decode(r.Large.Jpeg);
        Assert.True(d.GetPixel(d.Width - 20, 20).Red > 200 && d.GetPixel(d.Width - 20, 20).Blue < 80);
        Assert.True(d.GetPixel(20, 20).Blue > 150);
    }

    [Theory]
    [InlineData(SKEncodedOrigin.TopRight, 2, 3)]
    [InlineData(SKEncodedOrigin.BottomRight, 2, 3)]
    [InlineData(SKEncodedOrigin.BottomLeft, 2, 3)]
    [InlineData(SKEncodedOrigin.LeftTop, 3, 2)]
    [InlineData(SKEncodedOrigin.RightTop, 3, 2)]
    [InlineData(SKEncodedOrigin.RightBottom, 3, 2)]
    [InlineData(SKEncodedOrigin.LeftBottom, 3, 2)]
    public void Orientation_mapping_matches_exif_definition(SKEncodedOrigin origin, int w, int h)
    {
        // Ảnh 2×3, mỗi điểm một màu khác nhau theo (x, y).
        using var src = new SKBitmap(new SKImageInfo(2, 3, SKColorType.Bgra8888, SKAlphaType.Premul));
        for (var y = 0; y < 3; y++)
            for (var x = 0; x < 2; x++)
                src.SetPixel(x, y, new SKColor((byte)(x * 100 + 10), (byte)(y * 60 + 10), 0));
        using var dst = ImageProcessor.Orient(src, origin);
        Assert.Equal((w, h), (dst.Width, dst.Height));

        // Điểm gốc (0,0) — góc trên-trái ảnh lưu — phải tới đúng góc hiển thị theo chuẩn EXIF.
        var (ex, ey) = origin switch
        {
            SKEncodedOrigin.TopRight => (1, 0),
            SKEncodedOrigin.BottomRight => (1, 2),
            SKEncodedOrigin.BottomLeft => (0, 2),
            SKEncodedOrigin.LeftTop => (0, 0),
            SKEncodedOrigin.RightTop => (2, 0),
            SKEncodedOrigin.RightBottom => (2, 1),
            SKEncodedOrigin.LeftBottom => (0, 1),
            _ => (0, 0),
        };
        Assert.Equal(src.GetPixel(0, 0), dst.GetPixel(ex, ey));
    }

    [Theory]
    [InlineData("đây không phải ảnh")]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'></svg>")]
    public void Non_images_are_rejected_by_content(string text)
    {
        var r = Process(Encoding.UTF8.GetBytes(text));
        Assert.False(r.Ok);
        Assert.Equal(ImageProcessor.UnsupportedMessage, r.Error);
    }

    // ---------------- Dịch vụ ảnh trạm ----------------

    private (StationPhotoService Svc, AppDbContext Db) Service(int tenant)
    {
        var db = new AppDbContext(_options, new FixedTenantContext(tenant, userId: "u" + tenant));
        return (new StationPhotoService(db, _storage, NullLogger<StationPhotoService>.Instance), db);
    }

    private static List<PhotoUpload> Files(int n, string prefix = "anh") =>
        Enumerable.Range(1, n).Select(i =>
        {
            var b = MakeImage(300 + i, 200);
            return new PhotoUpload(new MemoryStream(b), b.Length, $"{prefix}{i}.png");
        }).ToList();

    private string FileOf(StationPhoto p, bool thumb) => _storage.Resolve(StationPhotoRules.RelativePath(p.StationId, p.TenTep, thumb));

    [Fact]
    public async Task Upload_saves_files_and_first_photo_becomes_cover()
    {
        var (svc, db) = Service(1);
        using var _ = db;
        var r = await svc.AddAsync(10, Files(3));
        Assert.True(r.Ok, r.Error);
        Assert.Equal(3, r.Value!.DaThem);

        var list = await svc.ListAsync(10);
        Assert.Equal(3, list.Count);
        Assert.Single(list, p => p.LaAnhBia);
        Assert.True(list[0].LaAnhBia);
        Assert.Equal([0, 1, 2], list.Select(p => p.ThuTu));
        Assert.All(list, p =>
        {
            Assert.True(StationPhotoRules.IsValidName(p.TenTep));
            Assert.Equal(1, p.TenantId);
            Assert.True(File.Exists(FileOf(p, false)));
            Assert.True(File.Exists(FileOf(p, true)));
        });
    }

    [Fact]
    public async Task At_most_8_photos_per_station_and_bad_files_are_reported()
    {
        var (svc, db) = Service(1);
        using var _ = db;
        var files = Files(7);
        files.Insert(2, new PhotoUpload(new MemoryStream(Encoding.UTF8.GetBytes("giả")), 3, "virus.jpg"));
        var r = await svc.AddAsync(10, files);
        Assert.True(r.Ok, r.Error);
        Assert.Equal(7, r.Value!.DaThem);
        Assert.Contains(r.Value.Loi, e => e.StartsWith("virus.jpg"));

        var more = await svc.AddAsync(10, Files(3, "them"));
        Assert.True(more.Ok);
        Assert.Equal(1, more.Value!.DaThem);
        Assert.Equal(2, more.Value.Loi.Count);
        Assert.Equal(StationPhotoRules.MaxPerStation, (await svc.ListAsync(10)).Count);

        var full = await svc.AddAsync(10, Files(1));
        Assert.False(full.Ok);
    }

    [Fact]
    public async Task Deleting_the_cover_promotes_the_next_photo_and_removes_files()
    {
        var (svc, db) = Service(1);
        using var _ = db;
        await svc.AddAsync(10, Files(3));
        var list = await svc.ListAsync(10);
        Assert.True(await svc.DeleteAsync(list[0].Id));

        var after = await svc.ListAsync(10);
        Assert.Equal(2, after.Count);
        Assert.True(after.Single(p => p.Id == list[1].Id).LaAnhBia);
        Assert.False(File.Exists(FileOf(list[0], false)));
        Assert.False(File.Exists(FileOf(list[0], true)));
    }

    [Fact]
    public async Task Cover_order_and_caption_can_be_changed()
    {
        var (svc, db) = Service(1);
        using var _ = db;
        await svc.AddAsync(10, Files(3));
        var ids = (await svc.ListAsync(10)).Select(p => p.Id).ToList();

        await svc.SetCoverAsync(ids[2]);
        await svc.ReorderAsync(10, [ids[2], ids[0], ids[1]]);
        await svc.MoveAsync(ids[1], -1);
        await svc.SetCaptionAsync(ids[0], "  Khu chờ có máy lạnh  ");

        var list = await svc.ListAsync(10);
        Assert.Equal([ids[2], ids[1], ids[0]], list.Select(p => p.Id));
        Assert.Single(list, p => p.LaAnhBia);
        Assert.True(list[0].LaAnhBia);
        Assert.Equal("Khu chờ có máy lạnh", list.Single(p => p.Id == ids[0]).ChuThich);
    }

    [Fact]
    public async Task Another_tenant_cannot_touch_the_station_or_its_photos()
    {
        var (svcA, dbA) = Service(1);
        using var _a = dbA;
        await svcA.AddAsync(10, Files(1));
        var photo = (await svcA.ListAsync(10)).Single();

        var (svcB, dbB) = Service(2);
        using var _b = dbB;
        Assert.False((await svcB.AddAsync(10, Files(1))).Ok);
        Assert.False(await svcB.DeleteAsync(photo.Id));
        Assert.False(await svcB.SetCoverAsync(photo.Id));
        Assert.Empty(await svcB.ListAsync(10));
        Assert.True(File.Exists(FileOf(photo, false)));
    }

    [Fact]
    public async Task Public_directory_lists_cover_first_with_public_urls()
    {
        var (svc, db) = Service(1);
        using var _ = db;
        await svc.AddAsync(10, Files(2));
        var ids = (await svc.ListAsync(10)).Select(p => p.Id).ToList();
        await svc.SetCoverAsync(ids[1]);

        var dir = new StationDirectory(new SystemDbFactory(_options), new StationDirectoryCache(), TimeProvider.System);
        var st = await dir.FindAsync("C.A");
        Assert.NotNull(st);
        Assert.Equal(2, st!.Anh.Count);
        var cover = (await svc.ListAsync(10)).Single(p => p.LaAnhBia);
        Assert.Equal(StationPhotoRules.Url(10, cover.TenTep), st.AnhBia!.Url);
        Assert.Equal($"/anh/tram/10/{cover.TenTep}_t.jpg", st.AnhBia.ThumbUrl);
    }
}
