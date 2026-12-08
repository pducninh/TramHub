namespace EVStation.Core.Shared.Discovery;

/// <summary>
/// Tiện ích chủ trạm tự khai báo (hiện trên tramhub.vn).
/// Dịch vụ có module riêng (tích điểm, gọi món POS, rửa xe IoT) KHÔNG khai ở đây — suy từ gói dịch vụ
/// của chủ đầu tư qua <see cref="StationDirectoryRules.Services"/>.
/// Chỉ THÊM giá trị mới ở cuối, không đổi số đã dùng (lưu dạng bit trong CSDL).
/// </summary>
[Flags]
public enum StationAmenity
{
    None = 0,
    Wifi = 1,
    NhaVeSinh = 2,
    Cafe = 4,
    AnUong = 8,
    RuaXe = 16,
    PhongCho = 32,
    BaiDoRong = 64,
    CuaHangTienLoi = 128,
    Mo24h = 256,
}

public static class StationAmenities
{
    public static readonly IReadOnlyList<(StationAmenity Value, string Label, string Icon)> All =
    [
        (StationAmenity.Mo24h, "Mở 24/7", "bi-clock-history"),
        (StationAmenity.Wifi, "Wi-Fi miễn phí", "bi-wifi"),
        (StationAmenity.NhaVeSinh, "Nhà vệ sinh", "bi-badge-wc"),
        (StationAmenity.Cafe, "Cà phê", "bi-cup-hot"),
        (StationAmenity.AnUong, "Ăn uống", "bi-egg-fried"),
        (StationAmenity.RuaXe, "Rửa xe", "bi-droplet"),
        (StationAmenity.PhongCho, "Phòng chờ / máy lạnh", "bi-snow"),
        (StationAmenity.BaiDoRong, "Bãi đỗ rộng", "bi-p-square"),
        (StationAmenity.CuaHangTienLoi, "Cửa hàng tiện lợi", "bi-shop"),
    ];

    public static IEnumerable<(StationAmenity Value, string Label, string Icon)> Of(StationAmenity flags) =>
        All.Where(a => flags.HasFlag(a.Value));

    public static StationAmenity Combine(IEnumerable<StationAmenity>? values) =>
        values?.Aggregate(StationAmenity.None, (acc, v) => acc | v) ?? StationAmenity.None;
}
