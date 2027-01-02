using TramHub.Core.Loyalty;
using TramHub.Core.Shared.Discovery;
using TramHub.Infrastructure.Shared.Discovery;

namespace TramHub.Web.Models;

public sealed record ProvinceCount(string Tinh, int SoTram);

public class LandingViewModel
{
    public DirectorySummary TongQuan { get; init; } = new(0, 0, 0);
    public IReadOnlyList<ProvinceCount> TheoTinh { get; init; } = [];
    /// <summary>Danh sách in sẵn trong HTML (máy tìm kiếm đọc được, trình duyệt chặn JS vẫn thấy).</summary>
    public IReadOnlyList<PublicStation> Tram { get; init; } = [];
    /// <summary>Số trạm có dịch vụ tích điểm & đổi quà.</summary>
    public int SoTramTichDiem { get; init; }
}

public class TimTramViewModel
{
    public string? Q { get; init; }
    public string? Tinh { get; init; }
    public StationService? Dv { get; init; }
    public IReadOnlyList<StationHit> KetQua { get; init; } = [];
    public IReadOnlyList<ProvinceCount> TheoTinh { get; init; } = [];
    public int TongSoTram { get; init; }
}

public class TramCongKhaiViewModel
{
    public PublicStation Tram { get; init; } = null!;
    public IReadOnlyList<Reward> Qua { get; init; } = [];
    public string? UrlTheLe { get; init; }
    public IReadOnlyList<StationHit> GanDo { get; init; } = [];
    /// <summary>Khung giờ tính điểm đang bật áp cho trạm này (chung chủ đầu tư hoặc riêng trạm).</summary>
    public IReadOnlyList<PointRateRule> KhungGio { get; init; } = [];
    public IReadOnlyList<PublicReview> DanhGia { get; init; } = [];
    public double DiemTrungBinh { get; init; }
    public int SoDanhGia { get; init; }
    /// <summary>Thống kê độ đông theo kỳ 1 / 7 / 30 ngày (rỗng = chưa đủ dữ liệu, ẩn khối).</summary>
    public IReadOnlyList<TramHub.Core.Loyalty.StationBusyResult> DoDong { get; init; } = [];
}

public sealed record PublicReview(string Ten, int SoSao, string? NhanXet, DateTime Ngay, string? PhanHoi);

/// <summary>Bản ghi trạm trả cho bản đồ / ô tìm kiếm (JSON). Chỉ thông tin công khai.</summary>
public sealed record StationJson(
    string Ma, string Ten, string? DiaChi, string? Tinh, double? Lat, double? Lng, double? Km,
    string? Gio, int? SoCong, int? Kw, string ChuDauTu,
    IReadOnlyList<string[]> DichVu, IReadOnlyList<string[]> TienIch, string Url, string? ChiDuong, string? Anh)
{
    public static StationJson From(StationHit h, Func<string, string> url)
    {
        var s = h.Station;
        return new StationJson(
            s.MaTram, s.TenTram, s.DiaChi, s.TinhThanh, s.ViTri?.Lat, s.ViTri?.Lng, h.KhoangCachKm,
            s.GioMoCua, s.SoCongSac, s.CongSuatToiDaKw, s.ChuDauTu,
            s.DichVu.Select(d => { var x = StationDirectoryRules.Describe(d); return new[] { x.Label, x.Icon }; }).ToList(),
            StationAmenities.Of(s.TienIch).Select(a => new[] { a.Label, a.Icon }).ToList(),
            url(s.MaTram), s.ViTri?.DirectionsUrl(), s.AnhBia?.ThumbUrl);
    }
}

public static class ProvinceStats
{
    public static IReadOnlyList<ProvinceCount> Of(IEnumerable<PublicStation> all) =>
        all.Where(s => s.TinhThanh != null).GroupBy(s => s.TinhThanh!)
            .Select(g => new ProvinceCount(g.Key, g.Count()))
            .OrderByDescending(x => x.SoTram).ThenBy(x => x.Tinh, StringComparer.CurrentCulture).ToList();
}

/// <summary>Bộ tìm trạm (ô tìm + lọc + danh sách + bản đồ) dùng chung cho trang chủ và /tram.</summary>
public class TramFinderModel
{
    public string? Q { get; init; }
    public string? Tinh { get; init; }
    public StationService? Dv { get; init; }
    public StationAmenity TienIch { get; init; }
    public IReadOnlyList<ProvinceCount> TheoTinh { get; init; } = [];
    public IReadOnlyList<StationHit> BanDau { get; init; } = [];
    /// <summary>true = trang /tram: đổi bộ lọc thì cập nhật địa chỉ trình duyệt (chia sẻ được link kết quả).</summary>
    public bool DongBoDiaChi { get; init; }
    public int TongSoTram { get; init; }
}

/// <summary>Khối hướng dẫn 4 bước lấy ảnh phiên sạc (Views/Shared/Site/_HuongDanChupAnh).</summary>
public sealed record GuideBlockModel(string Id, bool Collapsible);

/// <summary>Thanh điều hướng dưới đáy của khách. Tab: "tich-diem" | "vi" | "huong-dan"; HuongDanSlug = chủ đầu tư của trạm đang xem.</summary>
public sealed record KhachNavModel(string Tab, string UrlTichDiem = "/TichDiem", string? HuongDanSlug = null, string? Lop = null)
{
    public string UrlHuongDan => "/huong-dan" + (string.IsNullOrEmpty(HuongDanSlug) ? "" : "?t=" + HuongDanSlug);
}

/// <summary>Hướng dẫn riêng cho tài xế xe dịch vụ (VD Xanh SM): ảnh lịch sử sạc hoặc màn hình trụ.</summary>
public sealed class HuongDanTaiXeViewModel
{
    /// <summary>Bài của Green SM hướng dẫn tài xế dùng ứng dụng VinFast để sạc (nguồn của Cách A, màn hình thật có thể đã đổi).</summary>
    public const string LinkGreenSm = "https://www.greensm.com/vn-vi/news/sac-xe-gsm-voi-ung-dung-vinfast";

    /// <summary>Trạm đang nhận ảnh của tài xế; null = bản chung, không có QR gửi ảnh.</summary>
    public string? MaTram { get; init; }
    public string? TenTram { get; init; }
    public string? SoDienThoaiTram { get; init; }
    public string? MauThuongHieu { get; init; }
    public IReadOnlyList<PointRateRule> KhungGio { get; init; } = [];
    public IReadOnlyList<Reward> Qua { get; init; } = [];
    /// <summary>OA đã kết nối (nhận ảnh được); null = chỉ hướng dẫn gửi trên web.</summary>
    public string? TenOa { get; init; }
    public string? LinkZalo { get; init; }
    public string? UrlGui => MaTram == null ? null : "/tai-xe/" + Uri.EscapeDataString(MaTram);
    public string ThamSo => MaTram == null ? "" : "?tram=" + Uri.EscapeDataString(MaTram);
}

/// <summary>Trang /huong-dan: hướng dẫn chung + ưu đãi của chủ đầu tư (nếu có ?t=slug).</summary>
public sealed class HuongDanViewModel
{
    public string? TenChuDauTu { get; init; }
    public string? TenantSlug { get; init; }
    public IReadOnlyList<PointRateRule> KhungGioUuDai { get; init; } = [];
    public IReadOnlyList<Reward> Qua { get; init; } = [];
    public string UrlGuiPhieu { get; init; } = "/TichDiem";
    public string? ZaloOaUrl { get; init; }
    public string? MauThuongHieu { get; init; }

    /// <summary>OA trả lời tin tự động được (đã kết nối API) — chưa thì không hướng dẫn khách làm qua Zalo.</summary>
    public bool CoZalo { get; init; }
    public string? TenOa { get; init; }
    public string? LinkZalo { get; init; }
    /// <summary>Thể lệ của chủ đầu tư (null = chưa có trang).</summary>
    public string? UrlTheLe { get; init; }
    public string UrlBanIn => "/huong-dan/in" + (TenantSlug == null ? "" : "?t=" + TenantSlug);
}
/// <summary>Trang /the-le/{slug}: thể lệ tích điểm tự dựng từ cấu hình của chủ đầu tư.</summary>
public sealed class TheLeViewModel
{
    public required string TenChuDauTu { get; init; }
    public required string Slug { get; init; }
    public string? MauThuongHieu { get; init; }
    public IReadOnlyList<PublicStation> Tram { get; init; } = [];
    public IReadOnlyList<TermsRate> MucDiem { get; init; } = [];
    public IReadOnlyList<Reward> Qua { get; init; } = [];
    public bool TamNgungDoiQua { get; init; }
    public IReadOnlyDictionary<int, string> NoiNhanQua { get; init; } = new Dictionary<int, string>();
    public IReadOnlyList<TermsSection> Muc { get; init; } = [];

    /// <summary>Chỉ có khi OA đã kết nối (trả lời tin tự động được).</summary>
    public string? TenOa { get; init; }
    public string? LinkZalo { get; init; }

    public string Url => Link(Slug)!;
    public string UrlGuiPhieu => "/s/" + Slug;
    public string UrlHuongDan => "/huong-dan?t=" + Slug;

    /// <summary>Đường dẫn thể lệ; null khi chủ đầu tư chưa có mã đường dẫn.</summary>
    public static string? Link(string? slug) => string.IsNullOrEmpty(slug) ? null : "/the-le/" + slug;
}
