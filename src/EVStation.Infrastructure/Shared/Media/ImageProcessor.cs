using System.Runtime.InteropServices;
using SkiaSharp;

namespace EVStation.Infrastructure.Shared.Media;

public sealed record ProcessedImage(byte[] Jpeg, int Width, int Height);

public sealed class ImageProcessResult
{
    public ProcessedImage? Large { get; init; }
    public ProcessedImage? Thumb { get; init; }
    public string? Error { get; init; }
    public bool Ok => Error == null;
}

/// <summary>
/// Xử lý ảnh công khai (dùng chung mọi module: ảnh trạm, sau này ảnh món POS):
/// nhận diện theo NỘI DUNG tệp (không tin đuôi tên), xoay theo EXIF, thu nhỏ, nền trắng cho ảnh trong suốt,
/// mã hóa lại JPEG — bản mã hóa lại KHÔNG mang EXIF (bỏ GPS, tên máy chụp).
/// </summary>
public static class ImageProcessor
{
    public const string UnsupportedMessage =
        "Tệp không phải ảnh hoặc định dạng chưa hỗ trợ (VD HEIC). Hãy chọn ảnh JPG, PNG hoặc WebP.";

    public static ImageProcessResult Process(Stream input, int longEdge, int thumbLongEdge, int quality, long maxSourcePixels)
    {
        using var data = SKData.Create(input);
        if (data == null || data.Size == 0) return new() { Error = UnsupportedMessage };
        using var codec = SKCodec.Create(data);
        if (codec == null) return new() { Error = UnsupportedMessage };

        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0) return new() { Error = UnsupportedMessage };
        if ((long)info.Width * info.Height > maxSourcePixels)
            return new() { Error = "Ảnh có độ phân giải quá lớn. Vui lòng chọn ảnh nhỏ hơn." };

        using var decoded = Decode(codec, longEdge);
        if (decoded == null) return new() { Error = UnsupportedMessage };

        using var large = Fit(decoded, longEdge);
        using var oriented = Orient(large, codec.EncodedOrigin);
        using var thumb = Fit(oriented, thumbLongEdge);
        return new()
        {
            Large = Encode(oriented, quality),
            Thumb = Encode(thumb, quality),
        };
    }

    /// <summary>Giải mã; JPEG lớn được giải mã thẳng ở tỉ lệ nhỏ (1/2, 1/4, 1/8) cho nhanh và nhẹ bộ nhớ.</summary>
    private static SKBitmap? Decode(SKCodec codec, int longEdge)
    {
        var info = codec.Info;
        var scale = Math.Min(1f, (float)longEdge / Math.Max(info.Width, info.Height));
        var size = scale < 1f ? codec.GetScaledDimensions(scale) : info.Size;
        // Kích thước giải mã thu nhỏ không được nhỏ hơn đích (nếu codec không hỗ trợ thì giải mã nguyên bản).
        if (Math.Max(size.Width, size.Height) < longEdge * 0.99f && scale < 1f) size = info.Size;

        var target = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var bmp = new SKBitmap(target);
        var r = codec.GetPixels(target, bmp.GetPixels());
        if (r is SKCodecResult.Success or SKCodecResult.IncompleteInput) return bmp;
        bmp.Dispose();

        if (size != info.Size)
        {
            target = new SKImageInfo(info.Width, info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            bmp = new SKBitmap(target);
            r = codec.GetPixels(target, bmp.GetPixels());
            if (r is SKCodecResult.Success or SKCodecResult.IncompleteInput) return bmp;
            bmp.Dispose();
        }
        return null;
    }

    /// <summary>Thu nhỏ cho cạnh dài ≤ <paramref name="longEdge"/> (không phóng to). Luôn trả bitmap mới.</summary>
    internal static SKBitmap Fit(SKBitmap src, int longEdge)
    {
        var scale = Math.Min(1.0, (double)longEdge / Math.Max(src.Width, src.Height));
        var w = Math.Max(1, (int)Math.Round(src.Width * scale));
        var h = Math.Max(1, (int)Math.Round(src.Height * scale));
        if (w == src.Width && h == src.Height) return src.Copy();
        var dst = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        src.ScalePixels(dst, new SKSamplingOptions(SKCubicResampler.Mitchell));
        return dst;
    }

    /// <summary>Xoay/lật theo thẻ EXIF Orientation. Ánh xạ điểm ảnh trực tiếp (kiểm thử được tuyệt đối).</summary>
    public static SKBitmap Orient(SKBitmap src, SKEncodedOrigin origin)
    {
        int w = src.Width, h = src.Height;
        bool swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        if (origin == SKEncodedOrigin.TopLeft || !Enum.IsDefined(origin)) return src.Copy();

        int dw = swap ? h : w, dh = swap ? w : h;
        var dst = new SKBitmap(new SKImageInfo(dw, dh, SKColorType.Bgra8888, SKAlphaType.Premul));
        var s = MemoryMarshal.Cast<byte, uint>(src.GetPixelSpan());
        var d = MemoryMarshal.Cast<byte, uint>(dst.GetPixelSpan());
        int ss = src.RowBytes / 4, ds = dst.RowBytes / 4;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                var (dx, dy) = origin switch
                {
                    SKEncodedOrigin.TopRight => (w - 1 - x, y),
                    SKEncodedOrigin.BottomRight => (w - 1 - x, h - 1 - y),
                    SKEncodedOrigin.BottomLeft => (x, h - 1 - y),
                    SKEncodedOrigin.LeftTop => (y, x),
                    SKEncodedOrigin.RightTop => (h - 1 - y, x),
                    SKEncodedOrigin.RightBottom => (h - 1 - y, w - 1 - x),
                    SKEncodedOrigin.LeftBottom => (y, w - 1 - x),
                    _ => (x, y),
                };
                d[dy * ds + dx] = s[y * ss + x];
            }
        }
        return dst;
    }

    /// <summary>JPEG trên nền trắng (ảnh PNG/WebP trong suốt không bị nền đen).</summary>
    internal static ProcessedImage Encode(SKBitmap bmp, int quality)
    {
        using var surface = SKSurface.Create(new SKImageInfo(bmp.Width, bmp.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.White);
        using (var src = SKImage.FromBitmap(bmp)) surface.Canvas.DrawImage(src, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
        using var image = surface.Snapshot();
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, quality);
        return new ProcessedImage(jpeg.ToArray(), bmp.Width, bmp.Height);
    }
}
