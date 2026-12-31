using TramHub.Core.Shared;

namespace TramHub.Core.Pos;

/// <summary>Nhóm lựa chọn dùng chung cho nhiều món (VD "Size", "Đường", "Topping") của quầy chủ trạm hoặc một quán.</summary>
public class PosOptionGroup : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    /// <summary>Quán dùng nhóm này; null = quầy của chủ trạm (mọi trạm).</summary>
    public int? ShopId { get; set; }
    public string Ten { get; set; } = string.Empty;
    /// <summary>true = chọn nhiều (topping); false = chỉ chọn một (size).</summary>
    public bool ChonNhieu { get; set; }
    public bool BatBuoc { get; set; }
    public int ThuTu { get; set; }

    public PosShop? Shop { get; set; }
    public List<PosOption> Options { get; set; } = [];
    public List<PosProductOption> Products { get; set; } = [];
}

public class PosOption : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int GroupId { get; set; }
    public string Ten { get; set; } = string.Empty;
    public decimal GiaThem { get; set; }
    /// <summary>Giá vốn cộng thêm khi chọn (VD trân châu tốn 1.500 đ).</summary>
    public decimal GiaVon { get; set; }
    public int ThuTu { get; set; }
    /// <summary>false = tạm hết / ngưng (VD hết trân châu).</summary>
    public bool DangBan { get; set; } = true;
}

/// <summary>Món nào dùng nhóm lựa chọn nào.</summary>
public class PosProductOption : ITenantOwned
{
    public int TenantId { get; set; }
    public int ProductId { get; set; }
    public int GroupId { get; set; }
    public PosOptionGroup? Group { get; set; }
}

/// <summary>Một dòng trong giỏ: món + các lựa chọn + ghi chú riêng.</summary>
public sealed record PosCartItem(int ProductId, int Qty, IReadOnlyList<int>? Options = null, string? GhiChu = null);

/// <summary>Giỏ hàng đã gộp dòng trùng (cùng món, lựa chọn, ghi chú). Tạo từ dữ liệu gửi lên CHỈ qua <see cref="From"/>.</summary>
public sealed class PosCart
{
    private readonly Dictionary<string, PosCartItem> _items = [];
    public IReadOnlyCollection<PosCartItem> Items => _items.Values;

    /// <summary>Số lượng của một món không kèm lựa chọn.</summary>
    public int this[int productId]
    {
        get => _items.Values.Where(i => i.ProductId == productId).Sum(i => i.Qty);
        set => Add(new PosCartItem(productId, value));
    }

    private void Add(PosCartItem i)
    {
        if (i.ProductId <= 0 || i.Qty <= 0) return;
        var opts = (i.Options ?? []).Where(x => x > 0).Distinct().Order().ToList();
        var note = PosTableRules.Clean(i.GhiChu, PosOptionRules.MaxGhiChu);
        var key = $"{i.ProductId}|{string.Join(',', opts)}|{note}";
        var qty = (_items.TryGetValue(key, out var cu) ? cu.Qty : 0) + (long)i.Qty;
        _items[key] = new PosCartItem(i.ProductId, (int)Math.Min(PosRules.MaxQuantity, qty), opts, note);
    }

    /// <summary>Bỏ dòng sai, gộp dòng trùng; null nếu giỏ rỗng / quá dài.</summary>
    public static PosCart? From(IEnumerable<PosCartItem> items)
    {
        var c = new PosCart();
        foreach (var i in items) c.Add(i);
        return c._items.Count is 0 or > PosRules.MaxLines ? null : c;
    }

    public static implicit operator PosCart(Dictionary<int, int> d)
    {
        var c = new PosCart();
        foreach (var (id, sl) in d) c[id] = sl;
        return c;
    }
}

/// <summary>Quy tắc thuần của size / topping (có test). Giá LUÔN tính lại ở máy chủ từ thực đơn.</summary>
public static class PosOptionRules
{
    public const int MaxTen = 60;
    public const int MaxLuaChon = 20;
    public const int MaxGhiChu = 100;
    public const int MaxChuoi = 250;
    public const decimal MaxGiaThem = 1_000_000;

    /// <summary>Nhóm đang dùng được của món: cùng người bán, còn ít nhất một lựa chọn đang bán.</summary>
    public static List<PosOptionGroup> Groups(PosProduct p) => p.TuyChon.Select(x => x.Group)
        .Where(g => g != null && g.ShopId == p.ShopId && g.Options.Any(o => o.DangBan)).Select(g => g!)
        .OrderBy(g => g.ThuTu).ThenBy(g => g.Id).ToList();

    public static List<PosOption> Open(PosOptionGroup g) => g.Options.Where(o => o.DangBan).OrderBy(o => o.ThuTu).ThenBy(o => o.Id).ToList();

    /// <summary>Kiểm lựa chọn của khách và tính tiền thêm. <c>Loi</c> khác null = không nhận.</summary>
    public static (string? Loi, decimal GiaThem, string? Ten) Resolve(PosProduct p, IReadOnlyList<int>? chon)
    {
        var ids = (chon ?? []).ToHashSet();
        var picked = new List<PosOption>();
        foreach (var g in Groups(p))
        {
            var xs = Open(g).Where(o => ids.Contains(o.Id)).ToList();
            if (xs.Count == 0 && g.BatBuoc) return ($"Chọn {g.Ten} cho món {p.Ten}.", 0, null);
            if (xs.Count > 1 && !g.ChonNhieu) return ($"{g.Ten} của món {p.Ten} chỉ chọn một.", 0, null);
            picked.AddRange(xs);
        }
        if (picked.Count != ids.Count) return ($"Lựa chọn của món {p.Ten} vừa thay đổi. Vui lòng chọn lại.", 0, null);
        var ten = string.Join(", ", picked.Select(o => o.Ten));
        return (null, picked.Sum(o => o.GiaThem), ten.Length == 0 ? null : ten.Length > MaxChuoi ? ten[..(MaxChuoi - 1)] + "…" : ten);
    }

    /// <summary>Tên món kèm lựa chọn và ghi chú, một dòng: "Cà phê sữa (Size L, thêm shot) – ít đá".</summary>
    public static string FullName(PosOrderLine l) =>
        l.TenMon + (l.TuyChon == null ? "" : $" ({l.TuyChon})") + (l.GhiChu == null ? "" : $" – {l.GhiChu}");

    /// <summary>Mẫu tạo nhanh cho chủ quán.</summary>
    public static PosOptionGroup? Template(string? ma)
    {
        PosOptionGroup G(string ten, bool nhieu, bool batBuoc, int thuTu, params (string Ten, decimal Gia)[] xs) => new()
        {
            Ten = ten, ChonNhieu = nhieu, BatBuoc = batBuoc, ThuTu = thuTu,
            Options = xs.Select((x, i) => new PosOption { Ten = x.Ten, GiaThem = x.Gia, ThuTu = i }).ToList(),
        };
        return ma switch
        {
            "size" => G("Size", false, true, 1, ("Size M", 0), ("Size L", 5000)),
            "duong" => G("Đường", false, true, 2, ("Đường bình thường", 0), ("Ít đường", 0), ("Không đường", 0)),
            "da" => G("Đá", false, true, 3, ("Đá bình thường", 0), ("Ít đá", 0), ("Không đá", 0)),
            "topping" => G("Topping", true, false, 4, ("Trân châu", 5000), ("Thạch", 5000), ("Kem cheese", 10000)),
            _ => null,
        };
    }
}
