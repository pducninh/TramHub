namespace EVStation.Core.Shared.Directory;

/// <summary>
/// 34 tỉnh, thành phố sau sắp xếp đơn vị hành chính (hiệu lực 01/7/2025).
/// Lưu NGUYÊN VĂN tên trong danh sách này vào Station.TinhThanh để lọc chính xác.
/// </summary>
public static class Provinces
{
    public static readonly IReadOnlyList<string> All =
    [
        "Hà Nội", "TP Hồ Chí Minh", "Hải Phòng", "Đà Nẵng", "Cần Thơ", "Huế",
        "An Giang", "Bắc Ninh", "Cà Mau", "Cao Bằng", "Đắk Lắk", "Điện Biên", "Đồng Nai", "Đồng Tháp",
        "Gia Lai", "Hà Tĩnh", "Hưng Yên", "Khánh Hòa", "Lai Châu", "Lâm Đồng", "Lạng Sơn", "Lào Cai",
        "Nghệ An", "Ninh Bình", "Phú Thọ", "Quảng Ngãi", "Quảng Ninh", "Quảng Trị", "Sơn La", "Tây Ninh",
        "Thái Nguyên", "Thanh Hóa", "Tuyên Quang", "Vĩnh Long",
    ];

    /// <summary>Trả tên chuẩn trong danh sách (so không dấu, bỏ "Tỉnh"/"TP"/"Thành phố"), null nếu không khớp.</summary>
    public static string? Normalize(string? raw)
    {
        var k = Key(raw);
        if (k.Length == 0) return null;
        return All.FirstOrDefault(p => Key(p) == k);
    }

    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["hcm"] = "hochiminh", ["saigon"] = "hochiminh", ["thuathienhue"] = "hue",
    };

    private static string Key(string? s)
    {
        var k = Text.TextNormalizer.Key(s);
        foreach (var prefix in new[] { "thanhpho", "tinh", "tp" })
            if (k.StartsWith(prefix) && k.Length > prefix.Length) { k = k[prefix.Length..]; break; }
        return Aliases.TryGetValue(k, out var a) ? a : k;
    }
}
