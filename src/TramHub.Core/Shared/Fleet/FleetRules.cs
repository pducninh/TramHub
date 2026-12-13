using TramHub.Core.Shared.Text;

namespace TramHub.Core.Shared.Fleet;

/// <summary>Một dòng chủ trạm dán vào (chép từ Excel/Zalo): biển số và/hoặc SĐT tài xế, có thể kèm tên.</summary>
public sealed record FleetPasteEntry(int Dong, string? BienSo, string? SoDienThoai, string? Ten);

public sealed class FleetPasteResult
{
    public List<FleetPasteEntry> Entries { get; } = new();

    /// <summary>Dòng không đọc được biển số hay SĐT (số dòng, nội dung).</summary>
    public List<(int Dong, string NoiDung)> Loi { get; } = new();
}

/// <summary>Chỉ mục tra nhanh: biển số / SĐT tài xế → doanh nghiệp.</summary>
public sealed class FleetIndex
{
    private readonly Dictionary<string, int> _plates;
    private readonly Dictionary<string, int> _phones;

    public FleetIndex(IEnumerable<(string BienSo, int CompanyId)> plates, IEnumerable<(string SoDienThoai, int CompanyId)> phones)
    {
        _plates = new(StringComparer.Ordinal);
        foreach (var (p, id) in plates) _plates.TryAdd(p, id);
        _phones = new(StringComparer.Ordinal);
        foreach (var (p, id) in phones) _phones.TryAdd(p, id);
    }

    public static FleetIndex Empty { get; } = new([], []);

    public int PlateCount => _plates.Count;

    /// <summary>Biển số trên phiếu ưu tiên (xe của doanh nghiệp); không có thì theo SĐT tài xế đã đăng ký.</summary>
    public int? Resolve(string? bienSo, string? soDienThoai)
    {
        if (bienSo != null && _plates.TryGetValue(bienSo, out var byPlate)) return byPlate;
        if (soDienThoai != null && _phones.TryGetValue(soDienThoai, out var byPhone)) return byPhone;
        return null;
    }

    public bool HasPlate(string bienSo) => _plates.ContainsKey(bienSo);
}

public static class FleetRules
{
    public const decimal HeSoToiThieu = 1m;
    public const decimal HeSoToiDa = 3m;

    /// <summary>Lựa chọn hệ số điểm gợi ý trên giao diện.</summary>
    public static readonly decimal[] HeSoGoiY = [1m, 1.1m, 1.2m, 1.5m, 2m];

    /// <summary>Số ngày không thấy xe doanh nghiệp sạc thì coi là "lâu không quay lại".</summary>
    public const int SoNgayVangCanhBao = 14;

    /// <summary>Tối đa dòng mỗi lần dán danh sách.</summary>
    public const int ToiDaDongMoiLan = 500;

    public static decimal ClampHeSo(decimal heSo) => Math.Round(Math.Clamp(heSo, HeSoToiThieu, HeSoToiDa), 2);

    /// <summary>
    /// Ngưỡng gợi ý "xe sạc nhiều, có thể là xe dịch vụ": tương đương ≥ 12 lần / 30 ngày, tối thiểu 3 lần.
    /// </summary>
    public static int NguongGoiY(int soNgayTrongKy) =>
        Math.Max(3, (int)Math.Ceiling(12d * Math.Max(1, soNgayTrongKy) / 30d));

    /// <summary>
    /// Đọc danh sách dán vào: mỗi dòng một xe / một tài xế. Các ô cách nhau bởi Tab, dấu phẩy, chấm phẩy hoặc "|".
    /// Ô nào là biển số → biển số; là SĐT → SĐT; còn lại ghép thành tên/ghi chú.
    /// </summary>
    public static FleetPasteResult ParsePaste(string? text)
    {
        var result = new FleetPasteResult();
        if (string.IsNullOrWhiteSpace(text)) return result;
        var lines = text.Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length && result.Entries.Count + result.Loi.Count < ToiDaDongMoiLan; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0) continue;

            string? plate = null, phone = null;
            var names = new List<string>();
            foreach (var cell in line.Split(['\t', ',', ';', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (plate == null && VehiclePlate.Normalize(cell) is { } p) { plate = p; continue; }
                if (phone == null && TextNormalizer.Phone(cell) is { } ph && !cell.Any(char.IsLetter)) { phone = ph; continue; }

                // Ô có nhiều từ: "51K-123.45 0912345678 Nguyễn Văn A" hoặc "51K 123.45"
                var words = cell.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                var used = new bool[words.Length];
                for (var w = 0; w < words.Length; w++)
                {
                    if (plate == null && w + 1 < words.Length && VehiclePlate.Normalize(words[w] + words[w + 1]) is { } p2
                        && !(TextNormalizer.Phone(words[w + 1]) != null && VehiclePlate.Normalize(words[w]) != null))
                    {
                        plate = p2; used[w] = used[w + 1] = true; w++; continue;
                    }
                    if (plate == null && VehiclePlate.Normalize(words[w]) is { } p1) { plate = p1; used[w] = true; continue; }
                    if (phone == null && TextNormalizer.Phone(words[w]) is { } ph2 && !words[w].Any(char.IsLetter)) { phone = ph2; used[w] = true; }
                }
                var rest = string.Join(' ', words.Where((_, idx) => !used[idx]));
                if (rest.Length > 0) names.Add(rest);
            }

            if (plate == null && phone == null)
            {
                result.Loi.Add((i + 1, line.Length > 60 ? line[..60] + "…" : line));
                continue;
            }
            var ten = names.Count == 0 ? null : string.Join(' ', names).Trim();
            if (ten is { Length: > 100 }) ten = ten[..100];
            result.Entries.Add(new FleetPasteEntry(i + 1, plate, phone, string.IsNullOrEmpty(ten) ? null : ten));
        }
        return result;
    }
}
