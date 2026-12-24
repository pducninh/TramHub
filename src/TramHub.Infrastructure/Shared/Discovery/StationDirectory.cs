using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Discovery;
using TramHub.Core.Shared.Media;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Shared.Discovery;

/// <summary>
/// Danh bạ trạm công khai của tramhub.vn (xuyên chủ đầu tư, không cần đăng nhập).
/// Trang công khai / API / Zalo tìm trạm CHỈ đọc qua đây — không tự truy vấn bảng Stations,
/// để quy tắc "trạm nào được hiện, hiện những gì" nằm một chỗ.
/// </summary>
public interface IStationDirectory
{
    Task<IReadOnlyList<PublicStation>> AllAsync(CancellationToken ct = default);
    Task<IReadOnlyList<StationHit>> SearchAsync(StationSearchQuery query, CancellationToken ct = default);
    Task<PublicStation?> FindAsync(string? maTram, CancellationToken ct = default);
}

public sealed record DirectorySummary(int SoTram, int SoTinh, int SoChuDauTu);

/// <summary>
/// Ảnh chụp danh bạ trong bộ nhớ (singleton). Tự làm mới sau <see cref="Ttl"/> hoặc ngay khi
/// AppDbContext lưu thay đổi Station / Tenant (<see cref="Invalidate"/>).
/// </summary>
public sealed class StationDirectoryCache
{
    private static long _version;
    private Snapshot? _snap;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public TimeSpan Ttl { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Gọi khi dữ liệu trạm / chủ đầu tư đổi (AppDbContext tự gọi sau SaveChanges).</summary>
    public static void Invalidate() => Interlocked.Increment(ref _version);

    internal sealed record Snapshot(long Version, DateTimeOffset LoadedAt, IReadOnlyList<PublicStation> Items, Dictionary<string, PublicStation> ByCode);

    internal async Task<Snapshot> GetAsync(Func<CancellationToken, Task<IReadOnlyList<PublicStation>>> load, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var s = _snap;
        if (Fresh(s, now)) return s!;
        await _gate.WaitAsync(ct);
        try
        {
            s = _snap;
            if (Fresh(s, now)) return s!;
            var version = Interlocked.Read(ref _version);
            var items = await load(ct);
            var byCode = items.GroupBy(x => x.MaTram, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            s = new Snapshot(version, now, items, byCode);
            _snap = s;
            return s;
        }
        finally { _gate.Release(); }
    }

    private bool Fresh(Snapshot? s, DateTimeOffset now) =>
        s != null && s.Version == Interlocked.Read(ref _version) && now - s.LoadedAt < Ttl;
}

public sealed class StationDirectory : IStationDirectory
{
    private readonly SystemDbFactory _dbf;
    private readonly StationDirectoryCache _cache;
    private readonly TimeProvider _clock;

    public StationDirectory(SystemDbFactory dbf, StationDirectoryCache cache, TimeProvider clock)
    {
        _dbf = dbf;
        _cache = cache;
        _clock = clock;
    }

    public async Task<IReadOnlyList<PublicStation>> AllAsync(CancellationToken ct = default) =>
        (await _cache.GetAsync(LoadAsync, _clock, ct)).Items;

    public async Task<IReadOnlyList<StationHit>> SearchAsync(StationSearchQuery query, CancellationToken ct = default) =>
        StationDirectoryRules.Search(await AllAsync(ct), query);

    public async Task<PublicStation?> FindAsync(string? maTram, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(maTram)) return null;
        var snap = await _cache.GetAsync(LoadAsync, _clock, ct);
        return snap.ByCode.GetValueOrDefault(maTram.Trim());
    }

    public static DirectorySummary Summarize(IReadOnlyList<PublicStation> all) => new(
        all.Count,
        all.Select(s => s.TinhThanh).Where(t => t != null).Distinct().Count(),
        all.Select(s => s.TenantId).Distinct().Count());

    /// <summary>Quy tắc hiện công khai: trạm bật HienThiCongKhai + đang hoạt động, chủ đầu tư đang hoạt động, gói chưa tạm ngưng.</summary>
    private async Task<IReadOnlyList<PublicStation>> LoadAsync(CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var tamNgung = SubscriptionRules.TamNgungNeuHetHanTruoc(DateTime.Now);
        var rows = await db.Stations.AsNoTracking().Include(s => s.Tenant).Include(s => s.Anh)
            .Where(s => s.HienThiCongKhai && s.DangHoatDong && s.Tenant!.DangHoatDong
                && (s.Tenant.HetHan == null || s.Tenant.HetHan >= tamNgung || s.Tenant.TamKichHoatDen >= DateTime.Today))
            .ToListAsync(ct);
        return rows.Select(ToPublic).OrderBy(s => s.TenTram, StringComparer.CurrentCulture).ToList();
    }

    public static PublicStation ToPublic(Station s) => new()
    {
        Id = s.Id,
        MaTram = s.MaTram,
        TenTram = s.TenTram,
        DiaChi = s.DiaChi,
        TinhThanh = s.TinhThanh,
        ViTri = s.ViTri,
        GioMoCua = s.GioMoCua,
        SoDienThoai = s.SoDienThoai,
        ZaloOaUrl = !string.IsNullOrWhiteSpace(s.ZaloOaUrl) ? s.ZaloOaUrl : s.Tenant?.ZaloOaUrl,
        MoTa = s.MoTa,
        SoCongSac = s.SoCongSac,
        CongSuatToiDaKw = s.CongSuatToiDaKw,
        TienIch = s.TienIch,
        DichVu = StationDirectoryRules.Services(s.Tenant!),
        Anh = s.Anh.OrderByDescending(p => p.LaAnhBia).ThenBy(p => p.ThuTu).ThenBy(p => p.Id)
            .Select(p => new PublicPhoto(StationPhotoRules.Url(s.Id, p.TenTep), StationPhotoRules.Url(s.Id, p.TenTep, thumb: true), p.ChuThich, p.Rong, p.Cao))
            .ToList(),
        TenantId = s.TenantId,
        ChuDauTu = s.Tenant!.Ten,
        SearchKey = StationDirectoryRules.BuildSearchKey(s.TenTram, s.MaTram, s.DiaChi, s.TinhThanh, s.Tenant!.Ten),
    };
}
