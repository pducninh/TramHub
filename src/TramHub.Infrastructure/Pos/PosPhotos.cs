using Microsoft.Extensions.Logging;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared;
using TramHub.Infrastructure.Shared.Media;

namespace TramHub.Infrastructure.Pos;

/// <summary>
/// Ảnh bán hàng: ảnh món và logo quầy / quán. Đổi CHỈ qua đây: xử lý ảnh (ImageProcessor) → ghi tệp mới → lưu CSDL →
/// xóa tệp cũ. Lưu CSDL lỗi thì xóa tệp vừa ghi (không để tệp mồ côi, không mất ảnh cũ).
/// Tên tệp ngẫu nhiên, không bao giờ ghi đè → /anh/pos cho lưu đệm 1 năm.
/// </summary>
public sealed class PosPhotos
{
    private readonly AppDbContext _db;
    private readonly StorageOptions _storage;
    private readonly ITenantContext _tenant;
    private readonly ILogger<PosPhotos> _log;

    public PosPhotos(AppDbContext db, StorageOptions storage, ITenantContext tenant, ILogger<PosPhotos> log)
    {
        _db = db;
        _storage = storage;
        _tenant = tenant;
        _log = log;
    }

    /// <summary>
    /// Lưu món <paramref name="p"/> (đã gắn vào <see cref="AppDbContext"/>, mới hoặc đang sửa) cùng thay đổi ảnh:
    /// <paramref name="anh"/> = ảnh mới (thay ảnh cũ), <paramref name="xoaAnh"/> = bỏ ảnh. Ảnh lỗi → KHÔNG lưu gì, trả lỗi.
    /// </summary>
    public Task<ServiceResult<bool>> SaveAsync(PosProduct p, PhotoUpload? anh, bool xoaAnh, CancellationToken ct = default) =>
        SaveCoreAsync(p.TenantId, () => p.AnhTep, v => p.AnhTep = v, anh, xoaAnh, PosPhotoKind.Mon, ct);

    /// <summary>Lưu quầy (<see cref="PosSetting"/>) / quán (<see cref="PosShop"/>) đang theo dõi cùng thay đổi logo — như <see cref="SaveAsync"/>.</summary>
    public Task<ServiceResult<bool>> SaveLogoAsync<T>(T owner, PhotoUpload? logo, bool xoaLogo, CancellationToken ct = default)
        where T : class, ITenantOwned, IPosCheckoutConfig =>
        SaveCoreAsync(owner.TenantId, () => owner.LogoTep, v => owner.LogoTep = v, logo, xoaLogo, PosPhotoKind.Logo, ct);

    private async Task<ServiceResult<bool>> SaveCoreAsync(int ownerTenantId, Func<string?> get, Action<string?> set,
        PhotoUpload? anh, bool xoa, PosPhotoKind kind, CancellationToken ct)
    {
        var tenantId = ownerTenantId != 0 ? ownerTenantId : _tenant.TenantId ?? 0;
        if (tenantId == 0) return ServiceResult<bool>.Fail("Không xác định được chủ đầu tư.");

        var old = get();
        var written = new List<string>();
        if (anh != null)
        {
            var r = await WriteAsync(tenantId, anh, kind, written, ct);
            if (!r.Ok) return ServiceResult<bool>.Fail(r.Error!);
            set(r.Value);
        }
        else if (xoa) set(null);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            set(old);
            foreach (var path in written) TryDelete(path);
            throw;
        }

        if (old != null && old != get()) DeleteFiles(tenantId, old);
        return ServiceResult<bool>.Success(true);
    }

    private async Task<ServiceResult<string>> WriteAsync(int tenantId, PhotoUpload f, PosPhotoKind kind, List<string> written, CancellationToken ct)
    {
        if (f.Length <= 0 || f.Length > PosPhotoRules.MaxUploadBytes)
            return ServiceResult<string>.Fail($"Ảnh trống hoặc lớn hơn {PosPhotoRules.MaxUploadBytes / 1024 / 1024} MB.");

        ImageProcessResult img;
        try
        {
            var (edge, thumbEdge) = PosPhotoRules.Sizes(kind);
            img = ImageProcessor.Process(f.Content, edge, thumbEdge, PosPhotoRules.JpegQuality, PosPhotoRules.MaxSourcePixels);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Không xử lý được ảnh bán hàng ({Kind}) của chủ đầu tư {Tenant}", kind, tenantId);
            img = new ImageProcessResult { Error = ImageProcessor.UnsupportedMessage };
        }
        if (!img.Ok) return ServiceResult<string>.Fail(img.Error!);

        var name = PosPhotoRules.NewName();
        var large = _storage.Resolve(PosPhotoRules.RelativePath(tenantId, name, thumb: false));
        var small = _storage.Resolve(PosPhotoRules.RelativePath(tenantId, name, thumb: true));
        Directory.CreateDirectory(Path.GetDirectoryName(large)!);
        try
        {
            await File.WriteAllBytesAsync(large, img.Large!.Jpeg, ct);
            written.Add(large);
            await File.WriteAllBytesAsync(small, img.Thumb!.Jpeg, ct);
            written.Add(small);
        }
        catch
        {
            foreach (var path in written) TryDelete(path);
            written.Clear();
            throw;
        }
        return ServiceResult<string>.Success(name);
    }

    private void DeleteFiles(int tenantId, string name)
    {
        if (!PosPhotoRules.IsValidName(name)) return;
        TryDelete(_storage.Resolve(PosPhotoRules.RelativePath(tenantId, name, thumb: false)));
        TryDelete(_storage.Resolve(PosPhotoRules.RelativePath(tenantId, name, thumb: true)));
    }

    private void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { _log.LogWarning(ex, "Không xóa được tệp ảnh món {Path}", path); }
    }
}
