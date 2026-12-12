using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;

namespace TramHub.Core.Shared.Discovery;

/// <summary>Dịch vụ của trạm hiện trên tramhub.vn (suy từ gói của chủ đầu tư).</summary>
public enum StationService
{
    TichDiem = 1,
    GoiMon = 2,
    RuaXeTuDong = 3,
}

/// <summary>Ảnh trạm công khai (đường dẫn đã dựng sẵn).</summary>
public sealed record PublicPhoto(string Url, string ThumbUrl, string? ChuThich, int Rong, int Cao);

/// <summary>Bản ghi trạm công khai — chỉ thông tin được phép hiện cho người lạ (không đơn giá nhập, không tên nhận diện).</summary>
public sealed record PublicStation
{
    public required int Id { get; init; }
    public required string MaTram { get; init; }
    public required string TenTram { get; init; }
    public string? DiaChi { get; init; }
    public string? TinhThanh { get; init; }
    public GeoPoint? ViTri { get; init; }
    public string? GioMoCua { get; init; }
    public string? SoDienThoai { get; init; }
    /// <summary>Link Zalo OA hiệu lực (ưu tiên OA riêng của trạm, nếu chưa có thì dùng OA của chủ đầu tư).</summary>
    public string? ZaloOaUrl { get; init; }
    public string? MoTa { get; init; }
    public int? SoCongSac { get; init; }
    public int? CongSuatToiDaKw { get; init; }
    public StationAmenity TienIch { get; init; }
    public IReadOnlyList<StationService> DichVu { get; init; } = [];
    /// <summary>Ảnh giới thiệu — ảnh bìa đứng đầu, còn lại theo thứ tự chủ trạm xếp.</summary>
    public IReadOnlyList<PublicPhoto> Anh { get; init; } = [];
    public PublicPhoto? AnhBia => Anh.Count > 0 ? Anh[0] : null;
    public required int TenantId { get; init; }
    public required string ChuDauTu { get; init; }

    /// <summary>Chuỗi không dấu gộp tên / mã / địa chỉ / tỉnh / chủ đầu tư — dựng sẵn để tìm nhanh.</summary>
    public string SearchKey { get; init; } = string.Empty;
}

public sealed record StationSearchQuery
{
    public string? Q { get; init; }
    public string? TinhThanh { get; init; }
    public GeoPoint? GanToi { get; init; }
    /// <summary>Bán kính (km) khi tìm gần tôi; null = không giới hạn.</summary>
    public double? BanKinhKm { get; init; }
    public StationService? DichVu { get; init; }
    public StationAmenity TienIch { get; init; }
    public int Take { get; init; } = 50;
}

public sealed record StationHit(PublicStation Station, double? KhoangCachKm);

public static class StationDirectoryRules
{
    public const int MaxTake = 200;

    private static readonly (SourceModule Module, StationService Service)[] ModuleServices =
    [
        (SourceModule.Loyalty, StationService.TichDiem),
        (SourceModule.Pos, StationService.GoiMon),
        (SourceModule.CarWash, StationService.RuaXeTuDong),
    ];

    /// <summary>Dịch vụ đã phát hành (hiện thành bộ lọc trên tramhub.vn).</summary>
    public static IReadOnlyList<StationService> ReleasedServices() =>
        ModuleServices.Where(x => TenantModules.Released.Contains(x.Module)).Select(x => x.Service).ToList();

    /// <summary>Dịch vụ hiện công khai = module chủ đầu tư bật VÀ module đã phát hành.</summary>
    public static IReadOnlyList<StationService> Services(Tenant t) =>
        ModuleServices.Where(x => TenantModules.Released.Contains(x.Module) && TenantModules.IsEnabled(t, x.Module))
            .Select(x => x.Service).ToList();

    public static (string Label, string Icon) Describe(StationService s) => s switch
    {
        StationService.TichDiem => ("Tích điểm đổi quà", "bi-gift"),
        StationService.GoiMon => ("Gọi món tại trạm", "bi-cup-straw"),
        StationService.RuaXeTuDong => ("Rửa xe tự động", "bi-droplet-half"),
        _ => (s.ToString(), "bi-star"),
    };

    public static string BuildSearchKey(params string?[] parts) =>
        string.Join(' ', parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => TextNormalizer.Key(p)));

    /// <summary>
    /// Lọc + xếp hạng. Có vị trí người dùng → gần nhất trước (trạm chưa khai tọa độ xếp cuối);
    /// không có → khớp tên trước, rồi theo tên trạm.
    /// Từ khóa tách theo khoảng trắng, MỌI từ phải có trong SearchKey (không dấu): "le duan da nang" khớp "Lê Duẩn, Đà Nẵng".
    /// </summary>
    public static IReadOnlyList<StationHit> Search(IEnumerable<PublicStation> stations, StationSearchQuery q)
    {
        var words = (q.Q ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(TextNormalizer.Key).Where(w => w.Length > 0).ToArray();
        var province = Provinces.Normalize(q.TinhThanh);
        var take = Math.Clamp(q.Take, 1, MaxTake);

        var hits = new List<(StationHit Hit, int NameScore)>();
        foreach (var s in stations)
        {
            if (province != null && s.TinhThanh != province) continue;
            if (q.DichVu is StationService dv && !s.DichVu.Contains(dv)) continue;
            if (q.TienIch != StationAmenity.None && (s.TienIch & q.TienIch) != q.TienIch) continue;
            if (words.Length > 0 && !words.All(w => s.SearchKey.Contains(w, StringComparison.Ordinal))) continue;

            double? km = q.GanToi is GeoPoint me && s.ViTri is GeoPoint p ? Math.Round(me.DistanceKm(p), 1) : null;
            if (q.BanKinhKm is double r && q.GanToi != null && (km == null || km > r)) continue;

            var nameKey = TextNormalizer.Key(s.TenTram);
            var score = words.Length == 0 ? 0 : words.Count(w => nameKey.Contains(w, StringComparison.Ordinal) || TextNormalizer.Key(s.MaTram) == w);
            hits.Add((new StationHit(s, km), score));
        }

        IEnumerable<(StationHit Hit, int NameScore)> ordered = q.GanToi != null
            ? hits.OrderBy(h => h.Hit.KhoangCachKm == null).ThenBy(h => h.Hit.KhoangCachKm).ThenBy(h => h.Hit.Station.TenTram, StringComparer.CurrentCulture)
            : hits.OrderByDescending(h => h.NameScore).ThenBy(h => h.Hit.Station.TinhThanh, StringComparer.CurrentCulture).ThenBy(h => h.Hit.Station.TenTram, StringComparer.CurrentCulture);
        return ordered.Take(take).Select(h => h.Hit).ToList();
    }
}
