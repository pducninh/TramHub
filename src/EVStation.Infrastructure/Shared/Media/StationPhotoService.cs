using EVStation.Core.Shared;
using EVStation.Core.Shared.Media;
using EVStation.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EVStation.Infrastructure.Shared.Media;

public sealed record PhotoUpload(Stream Content, long Length, string? FileName);

public sealed record PhotoUploadSummary(int DaThem, IReadOnlyList<string> Loi);

/// <summary>
/// Ảnh giới thiệu trạm: thêm / xóa / ảnh bìa / thứ tự / chú thích. Dùng AppDbContext theo chủ đầu tư
/// (bộ lọc chủ đầu tư tự áp — không sửa được ảnh trạm của người khác). Ghi tệp trước, lưu CSDL sau;
/// lưu CSDL lỗi thì xóa tệp vừa ghi.
/// </summary>
public sealed class StationPhotoService
{
    private readonly AppDbContext _db;
    private readonly StorageOptions _storage;
    private readonly ILogger<StationPhotoService> _log;

    public StationPhotoService(AppDbContext db, StorageOptions storage, ILogger<StationPhotoService> log)
    {
        _db = db;
        _storage = storage;
        _log = log;
    }

    public Task<List<StationPhoto>> ListAsync(int stationId, CancellationToken ct = default) =>
        _db.StationPhotos.AsNoTracking().Where(p => p.StationId == stationId)
            .OrderBy(p => p.ThuTu).ThenBy(p => p.Id).ToListAsync(ct);

    public async Task<ServiceResult<PhotoUploadSummary>> AddAsync(int stationId, IReadOnlyList<PhotoUpload> files, CancellationToken ct = default)
    {
        var station = await _db.Stations.FirstOrDefaultAsync(s => s.Id == stationId, ct);
        if (station == null) return ServiceResult<PhotoUploadSummary>.Fail("Không tìm thấy trạm.");
        if (files.Count == 0) return ServiceResult<PhotoUploadSummary>.Fail("Vui lòng chọn ảnh.");

        var existing = await _db.StationPhotos.Where(p => p.StationId == stationId).ToListAsync(ct);
        var room = StationPhotoRules.MaxPerStation - existing.Count;
        if (room <= 0)
            return ServiceResult<PhotoUploadSummary>.Fail($"Trạm đã có đủ {StationPhotoRules.MaxPerStation} ảnh. Xóa bớt ảnh cũ trước khi thêm.");

        var errors = new List<string>();
        var written = new List<string>();
        var added = new List<StationPhoto>();
        var order = existing.Count == 0 ? 0 : existing.Max(p => p.ThuTu) + 1;

        foreach (var f in files)
        {
            var label = string.IsNullOrWhiteSpace(f.FileName) ? "Ảnh" : Path.GetFileName(f.FileName);
            if (added.Count >= room)
            {
                errors.Add($"{label}: vượt quá {StationPhotoRules.MaxPerStation} ảnh/trạm, chưa thêm.");
                continue;
            }
            if (f.Length <= 0 || f.Length > StationPhotoRules.MaxUploadBytes)
            {
                errors.Add($"{label}: tệp trống hoặc lớn hơn {StationPhotoRules.MaxUploadBytes / 1024 / 1024} MB.");
                continue;
            }

            ImageProcessResult img;
            try
            {
                img = ImageProcessor.Process(f.Content, StationPhotoRules.LongEdge, StationPhotoRules.ThumbLongEdge,
                    StationPhotoRules.JpegQuality, StationPhotoRules.MaxSourcePixels);
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Không xử lý được ảnh trạm {Station}", stationId);
                img = new ImageProcessResult { Error = ImageProcessor.UnsupportedMessage };
            }
            if (!img.Ok)
            {
                errors.Add($"{label}: {img.Error}");
                continue;
            }

            var name = StationPhotoRules.NewName();
            var large = _storage.Resolve(StationPhotoRules.RelativePath(stationId, name, thumb: false));
            var small = _storage.Resolve(StationPhotoRules.RelativePath(stationId, name, thumb: true));
            Directory.CreateDirectory(Path.GetDirectoryName(large)!);
            await File.WriteAllBytesAsync(large, img.Large!.Jpeg, ct);
            written.Add(large);
            await File.WriteAllBytesAsync(small, img.Thumb!.Jpeg, ct);
            written.Add(small);

            added.Add(new StationPhoto
            {
                StationId = stationId,
                TenantId = station.TenantId,
                TenTep = name,
                ThuTu = order++,
                Rong = img.Large.Width,
                Cao = img.Large.Height,
                KichThuoc = img.Large.Jpeg.LongLength,
            });
        }

        if (added.Count == 0)
            return ServiceResult<PhotoUploadSummary>.Fail(string.Join(" ", errors));

        // Luôn có đúng một ảnh bìa: chưa có thì lấy ảnh đầu tiên (ảnh cũ trước, không có thì ảnh vừa thêm).
        if (!existing.Any(p => p.LaAnhBia))
        {
            var first = existing.OrderBy(p => p.ThuTu).FirstOrDefault();
            if (first != null) first.LaAnhBia = true;
            else added[0].LaAnhBia = true;
        }

        _db.StationPhotos.AddRange(added);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            foreach (var path in written) TryDelete(path);
            throw;
        }
        return ServiceResult<PhotoUploadSummary>.Success(new PhotoUploadSummary(added.Count, errors));
    }

    public async Task<bool> DeleteAsync(int photoId, CancellationToken ct = default)
    {
        var p = await _db.StationPhotos.FirstOrDefaultAsync(x => x.Id == photoId, ct);
        if (p == null) return false;
        _db.StationPhotos.Remove(p);
        if (p.LaAnhBia)
        {
            var next = await _db.StationPhotos.Where(x => x.StationId == p.StationId && x.Id != p.Id)
                .OrderBy(x => x.ThuTu).ThenBy(x => x.Id).FirstOrDefaultAsync(ct);
            if (next != null) next.LaAnhBia = true;
        }
        await _db.SaveChangesAsync(ct);
        TryDelete(_storage.Resolve(StationPhotoRules.RelativePath(p.StationId, p.TenTep, thumb: false)));
        TryDelete(_storage.Resolve(StationPhotoRules.RelativePath(p.StationId, p.TenTep, thumb: true)));
        return true;
    }

    public async Task<bool> SetCoverAsync(int photoId, CancellationToken ct = default)
    {
        var p = await _db.StationPhotos.FirstOrDefaultAsync(x => x.Id == photoId, ct);
        if (p == null) return false;
        foreach (var x in await _db.StationPhotos.Where(x => x.StationId == p.StationId).ToListAsync(ct))
            x.LaAnhBia = x.Id == p.Id;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> SetCaptionAsync(int photoId, string? caption, CancellationToken ct = default)
    {
        var p = await _db.StationPhotos.FirstOrDefaultAsync(x => x.Id == photoId, ct);
        if (p == null) return false;
        var c = caption?.Trim();
        p.ChuThich = string.IsNullOrEmpty(c) ? null : c[..Math.Min(c.Length, StationPhotoRules.MaxCaption)];
        await _db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Đặt thứ tự theo danh sách Id gửi lên (Id lạ bị bỏ qua, ảnh thiếu trong danh sách xếp cuối).</summary>
    public async Task<bool> ReorderAsync(int stationId, IReadOnlyList<int> orderedIds, CancellationToken ct = default)
    {
        var photos = await _db.StationPhotos.Where(x => x.StationId == stationId).ToListAsync(ct);
        if (photos.Count == 0) return false;
        var rank = orderedIds.Select((id, i) => (id, i)).GroupBy(x => x.id).ToDictionary(g => g.Key, g => g.First().i);
        var i = 0;
        foreach (var p in photos.OrderBy(p => rank.GetValueOrDefault(p.Id, int.MaxValue)).ThenBy(p => p.ThuTu))
            p.ThuTu = i++;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Dời một ảnh lên (-1) / xuống (+1) — nút bấm trên điện thoại thay cho kéo thả.</summary>
    public async Task<bool> MoveAsync(int photoId, int direction, CancellationToken ct = default)
    {
        var p = await _db.StationPhotos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == photoId, ct);
        if (p == null) return false;
        var ids = (await ListAsync(p.StationId, ct)).Select(x => x.Id).ToList();
        var i = ids.IndexOf(photoId);
        var j = i + Math.Sign(direction);
        if (j < 0 || j >= ids.Count) return true;
        (ids[i], ids[j]) = (ids[j], ids[i]);
        return await ReorderAsync(p.StationId, ids, ct);
    }

    private void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { _log.LogWarning(ex, "Không xóa được tệp ảnh {Path}", path); }
    }
}
