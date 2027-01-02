using System.Globalization;
using TramHub.Core.Shared;

namespace TramHub.Core.Loyalty;

/// <summary>
/// Khung giờ quy đổi điểm theo kWh của chủ đầu tư (VD: giờ điện mặt trời 09:00–16:00 → 1,5 điểm/kWh,
/// giờ thấp điểm đêm 22:00–06:00 → 1,5 điểm/kWh). StationId = null áp dụng cho mọi trạm của chủ đầu tư.
/// </summary>
public class PointRateRule : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>Null = áp dụng chung mọi trạm của chủ đầu tư; có giá trị = riêng cho trạm đó (ưu tiên hơn).</summary>
    public int? StationId { get; set; }

    public string Ten { get; set; } = string.Empty;

    /// <summary>Giờ bắt đầu (VD 09:00). Nếu TuGio &gt; DenGio thì hiểu là khung xuyên nửa đêm (VD 22:00 → 06:00).</summary>
    public TimeSpan TuGio { get; set; }

    /// <summary>Giờ kết thúc (VD 16:00).</summary>
    public TimeSpan DenGio { get; set; }

    /// <summary>Số điểm nhận được cho mỗi 1 kWh sạc trong khung giờ này (VD 1.5, 2.0, 0.5).</summary>
    public decimal DiemMoiKwh { get; set; } = 1m;

    /// <summary>Số nhỏ ưu tiên hơn khi có khung giờ chồng nhau.</summary>
    public int UuTien { get; set; } = 1;

    public bool DangBat { get; set; } = true;

    /// <summary>Chỉ áp dụng cho trụ có công suất này (kW, đọc từ cột "Model Trụ" trong Excel); null = mọi loại trụ.</summary>
    public decimal? CongSuatKw { get; set; }

    /// <summary>Ngày đầu áp dụng (null = từ trước tới nay). Xét theo thời điểm SẠC, không theo lúc đối soát.</summary>
    public DateTime? TuNgay { get; set; }

    /// <summary>Ngày cuối còn áp dụng (null = đến khi thay đổi).</summary>
    public DateTime? DenNgay { get; set; }

    public Station? Station { get; set; }

    public PointRateRule Copy() => (PointRateRule)MemberwiseClone();
}

/// <summary>Ngày hiệu lực của mức điểm và câu chữ mô tả — dùng chung mọi nơi hiện khung giờ.</summary>
public static class PointRates
{
    public static bool HieuLuc(PointRateRule r, DateTime ngay) =>
        (r.TuNgay == null || ngay.Date >= r.TuNgay.Value.Date) && (r.DenNgay == null || ngay.Date <= r.DenNgay.Value.Date);

    public static bool SapApDung(PointRateRule r, DateTime homNay) => r.TuNgay is DateTime tu && tu.Date > homNay.Date;

    public static bool DaKetThuc(PointRateRule r, DateTime homNay) => r.DenNgay is DateTime den && den.Date < homNay.Date;

    /// <summary>Lọc mức đang hoặc sắp áp dụng — để HIỆN cho khách. KHÔNG dùng khi tính điểm (phiên cũ cần cả mức đã kết thúc).</summary>
    public static IQueryable<PointRateRule> ConHien(this IQueryable<PointRateRule> q, DateTime homNay)
    {
        var ngay = homNay.Date;
        return q.Where(r => r.DangBat && (r.DenNgay == null || r.DenNgay >= ngay));
    }

    /// <summary>"09:00–16:00", hoặc "cả ngày" khi hai giờ bằng nhau.</summary>
    public static string Gio(PointRateRule r) => r.TuGio == r.DenGio ? "cả ngày" : $"{r.TuGio:hh\\:mm}–{r.DenGio:hh\\:mm}";

    public static string Tru(decimal kw) => $"trụ {kw.ToString("0.#", CultureInfo.GetCultureInfo("vi-VN"))} kW";

    /// <summary>"09:00–16:00, trụ 120 kW, từ 05/01, đến 31/01" — ngày bắt đầu chỉ nêu khi chưa tới.</summary>
    public static string PhamVi(PointRateRule r, DateTime homNay)
    {
        var s = Gio(r);
        if (r.CongSuatKw is decimal kw) s += ", " + Tru(kw);
        if (SapApDung(r, homNay)) s += $", từ {r.TuNgay:dd/MM}";
        if (r.DenNgay is DateTime den) s += $", đến {den:dd/MM}";
        return s;
    }

    /// <summary>
    /// Đổi mức từ một ngày: mức cũ kết thúc vào hôm trước, trả về bản mới bắt đầu từ <paramref name="apDungTu"/>.
    /// Nhờ vậy phiên sạc trước ngày đó (kể cả phiếu đang chờ đối soát) vẫn tính theo mức cũ.
    /// </summary>
    public static PointRateRule DoiTuNgay(PointRateRule cu, PointRateRule moi, DateTime apDungTu)
    {
        var ketThuc = apDungTu.Date.AddDays(-1);
        if (cu.DenNgay == null || cu.DenNgay > ketThuc) cu.DenNgay = ketThuc;
        moi.Id = 0;
        moi.TenantId = cu.TenantId;
        moi.TuNgay = apDungTu.Date;
        moi.DangBat = true;
        return moi;
    }

    /// <summary>Thay đổi có làm khác số điểm không (đổi tên hay ngày kết thúc thì không cần tách mức mới).</summary>
    public static bool KhacCachTinh(PointRateRule a, PointRateRule b) =>
        a.StationId != b.StationId || a.CongSuatKw != b.CongSuatKw || a.TuGio != b.TuGio || a.DenGio != b.DenGio
        || a.DiemMoiKwh != b.DiemMoiKwh || a.UuTien != b.UuTien;
}
