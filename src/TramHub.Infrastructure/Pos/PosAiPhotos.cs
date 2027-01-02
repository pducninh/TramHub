using Microsoft.Extensions.Logging;
using SkiaSharp;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Ai;
using TramHub.Infrastructure.Shared.Media;

namespace TramHub.Infrastructure.Pos;

/// <param name="ConLai">Số lượt tạo ảnh còn lại trong tháng.</param>
public sealed record PosAiPhoto(byte[] Jpeg, int ConLai);

/// <summary>
/// Tạo ảnh món bằng AI: giữ lượt trong hạn mức → AI vẽ → ghép logo thật của quán → trả ảnh cho trình duyệt xem trước.
/// KHÔNG lưu tệp ở đây: người bán ưng thì bấm "Lưu món", ảnh đi qua <see cref="PosPhotos"/> như ảnh tự chụp.
/// </summary>
public sealed class PosAiPhotos
{
    private readonly AppDbContext _db;
    private readonly IAiImageGateway _ai;
    private readonly StorageOptions _storage;
    private readonly AiImageOptions _options;
    private readonly ITenantContext _tenant;
    private readonly ILogger<PosAiPhotos> _log;

    public PosAiPhotos(AppDbContext db, IAiImageGateway ai, StorageOptions storage, AiImageOptions options, ITenantContext tenant, ILogger<PosAiPhotos> log)
    {
        _db = db;
        _ai = ai;
        _storage = storage;
        _options = options;
        _tenant = tenant;
        _log = log;
    }

    public async Task<bool> AvailableAsync(CancellationToken ct = default) =>
        _options.AnhMoiTramThang > 0 && await _ai.AvailableAsync(ct);

    /// <param name="logoTep">Tên tệp logo (<see cref="PosShopRules.LogoTepOf"/>); null = không gắn.</param>
    public async Task<ServiceResult<PosAiPhoto>> CreateAsync(string? ten, string? nhom, string? moTa, string? logoTep, CancellationToken ct = default)
    {
        if (_tenant.TenantId is not int tenantId) return ServiceResult<PosAiPhoto>.Fail("Không xác định được chủ đầu tư.");
        if (PosPhotoRules.CleanText(ten, 120) is not { } tenMon) return ServiceResult<PosAiPhoto>.Fail("Nhập tên món trước, rồi bấm tạo ảnh.");

        // Ghi lượt TRƯỚC khi gọi AI rồi mới đếm: bấm nhiều máy cùng lúc không vượt hạn mức.
        var luot = new AiImageUsage { Viec = tenMon };
        _db.AiImageUsages.Add(luot);
        await _db.SaveChangesAsync(ct);
        var limit = await AiImageQuota.LimitAsync(_db, _options, tenantId, ct);
        var used = await AiImageQuota.UsedAsync(_db, tenantId, DateTime.Now, ct);
        if (used > limit)
        {
            await RefundAsync(luot);
            return ServiceResult<PosAiPhoto>.Fail($"Đã dùng hết {limit} lượt tạo ảnh của tháng này. Bạn vẫn chụp hoặc chọn ảnh có sẵn được.");
        }

        var r = await _ai.GenerateAsync(PosAiPhotoRules.Prompt(tenMon, nhom, moTa), ct);
        var jpeg = r.Image == null ? null : Compose(r.Image, LogoBytes(tenantId, logoTep));
        if (jpeg == null)
        {
            await RefundAsync(luot);
            return ServiceResult<PosAiPhoto>.Fail(r.NoKey
                ? "Nền tảng chưa bật tính năng tạo ảnh. Bạn chụp hoặc chọn ảnh có sẵn nhé."
                : "AI chưa tạo được ảnh (lượt này không tính). Thử lại sau ít phút, hoặc viết mô tả rõ hơn.");
        }
        return ServiceResult<PosAiPhoto>.Success(new(jpeg, Math.Max(0, limit - used)));
    }

    private async Task RefundAsync(AiImageUsage luot)
    {
        _db.AiImageUsages.Remove(luot);
        await _db.SaveChangesAsync(CancellationToken.None);
    }

    private byte[]? LogoBytes(int tenantId, string? tep)
    {
        if (!PosPhotoRules.IsValidName(tep)) return null;
        var path = _storage.Resolve(PosPhotoRules.RelativePath(tenantId, tep!, thumb: false));
        try { return File.Exists(path) ? File.ReadAllBytes(path) : null; }
        catch (IOException ex)
        {
            _log.LogWarning(ex, "Không đọc được logo để ghép ảnh món {Path}", path);
            return null;
        }
    }

    /// <summary>Cắt vuông giữa ảnh, đặt logo trên nền trắng bo góc ở góc dưới bên phải. Ảnh hỏng → null; logo hỏng → ảnh không logo.</summary>
    public static byte[]? Compose(byte[] image, byte[]? logo)
    {
        using var src = Decode(image);
        if (src == null) return null;
        const int edge = PosAiPhotoRules.Edge;
        var side = Math.Min(src.Width, src.Height);
        using var bmp = new SKBitmap(new SKImageInfo(edge, edge, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bmp))
        {
            var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
            canvas.Clear(SKColors.White);
            using (var img = SKImage.FromBitmap(src))
                canvas.DrawImage(img, SKRect.Create((src.Width - side) / 2f, (src.Height - side) / 2f, side, side), SKRect.Create(edge, edge), sampling);

            using var mark = logo == null ? null : Decode(logo);
            if (mark != null)
            {
                var max = (float)(edge * PosAiPhotoRules.LogoTyLe);
                var le = (float)(edge * PosAiPhotoRules.LeTyLe);
                const float pad = 12;
                var scale = (max - 2 * pad) / Math.Max(mark.Width, mark.Height);
                float w = mark.Width * scale, h = mark.Height * scale;
                var box = SKRect.Create(edge - le - w - 2 * pad, edge - le - h - 2 * pad, w + 2 * pad, h + 2 * pad);
                using var nen = new SKPaint { Color = SKColors.White, IsAntialias = true };
                canvas.DrawRoundRect(box, 20, 20, nen);
                using var img = SKImage.FromBitmap(mark);
                canvas.DrawImage(img, SKRect.Create(box.Left + pad, box.Top + pad, w, h), sampling);
            }
        }
        return ImageProcessor.Encode(bmp, PosAiPhotoRules.JpegQuality).Jpeg;
    }

    private static SKBitmap? Decode(byte[] bytes)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec == null || (long)codec.Info.Width * codec.Info.Height is <= 0 or > PosPhotoRules.MaxSourcePixels) return null;
        return SKBitmap.Decode(codec);
    }
}
