using TramHub.Core.Shared;

namespace TramHub.Core.Pos;

/// <summary>Số lượng còn của một món ở MỘT trạm. Đổi CHỈ qua <c>PosInventory</c>, luôn kèm một dòng <see cref="PosStockMove"/>.</summary>
public class PosStock : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public int ProductId { get; set; }
    /// <summary>Có thể âm: bán trước khi ghi nhập hàng. Là concurrency token.</summary>
    public int Ton { get; set; }

    public PosProduct? Product { get; set; }
}

public enum PosStockKind
{
    Nhap = 1,
    HuyNhap = 2,
    Ban = 3,
    /// <summary>Hủy hóa đơn đã thu: hàng trở lại kho.</summary>
    HoanBan = 4,
    KiemKho = 5,
    /// <summary>Hỏng, hết hạn, dùng nội bộ.</summary>
    HaoHut = 6,
}

/// <summary>Sổ kho: chỉ thêm, không sửa / xóa.</summary>
public class PosStockMove : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public int ProductId { get; set; }
    public PosStockKind Loai { get; set; }
    /// <summary>Dương = vào kho, âm = ra kho.</summary>
    public int SoLuong { get; set; }
    public int TonSau { get; set; }
    /// <summary>Giá vốn một phần lúc đó (nhập: giá nhập).</summary>
    public decimal? DonGia { get; set; }
    /// <summary>Hóa đơn (không khóa ngoại); duy nhất theo (hóa đơn, món, loại) để không trừ hai lần.</summary>
    public long? OrderId { get; set; }
    public int? PurchaseId { get; set; }
    public string? GhiChu { get; set; }
    public string? NguoiLam { get; set; }
    public DateTime Luc { get; set; } = DateTime.Now;

    public PosProduct? Product { get; set; }
    public PosPurchase? Purchase { get; set; }
}

/// <summary>Phiếu nhập hàng của quầy ở một trạm / một quán. Các dòng hàng là <see cref="PosStockMove"/> loại Nhập.</summary>
public class PosPurchase : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public int? ShopId { get; set; }
    public string? NhaCungCap { get; set; }
    public decimal TongTien { get; set; }
    public string? NguoiNhap { get; set; }
    public DateTime Luc { get; set; } = DateTime.Now;
    public DateTime? HuyLuc { get; set; }
    public string? NguoiHuy { get; set; }
    /// <summary>Khoản chi đã ghi vào sổ thu chi (không khóa ngoại); null = không ghi.</summary>
    public long? CashEntryId { get; set; }

    public List<PosStockMove> Lines { get; set; } = [];
}

/// <summary>Quy tắc thuần của kho và giá vốn (có test).</summary>
public static class PosStockRules
{
    public const int MaxSoLuong = 100_000;
    public const int MaxDongNhap = 50;
    public const int MaxGhiChu = 200;
    public const decimal MaxTien = 1_000_000_000;

    /// <summary>
    /// Giá vốn bình quân sau khi nhập thêm. Kho trống / âm / chưa có giá vốn thì lấy luôn giá nhập mới.
    /// </summary>
    public static decimal Average(int ton, decimal? giaCu, int nhap, decimal giaNhap) =>
        Math.Round(ton <= 0 || giaCu is not decimal cu ? giaNhap : (ton * cu + nhap * giaNhap) / (ton + nhap), 0, MidpointRounding.AwayFromZero);

    /// <summary>Giá vốn sau khi hủy một lần nhập; không tính ngược được (đã bán gần hết) thì giữ giá đang có.</summary>
    public static decimal? Undo(int ton, decimal? gia, int nhap, decimal giaNhap)
    {
        var con = ton - nhap;
        if (con <= 0 || gia is not decimal g) return gia;
        var tien = ton * g - nhap * giaNhap;
        return tien < 0 ? gia : Math.Round(tien / con, 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>Số lượng người dùng gõ: "24", "1.200" (chấm hàng nghìn). "2,5", "1.5", chữ → null.</summary>
    public static int? ParseQty(string? s)
    {
        s = s?.Trim() ?? "";
        if (!System.Text.RegularExpressions.Regex.IsMatch(s, @"^([0-9]{1,7}|[0-9]{1,3}(\.[0-9]{3})+)$")) return null;
        return int.TryParse(s.Replace(".", ""), out var n) && n <= MaxSoLuong ? n : null;
    }

    public static bool SapHet(PosProduct p, int ton) => p.TheoDoiKho && ton <= p.MucSapHet;

    /// <summary>Giá vốn của một phần theo lựa chọn; null = món chưa nhập giá vốn.</summary>
    public static decimal? CostOf(PosProduct p, IReadOnlyCollection<int>? chon) => p.GiaVon is not decimal g ? null
        : g + PosOptionRules.Groups(p).SelectMany(PosOptionRules.Open).Where(o => chon?.Contains(o.Id) == true).Sum(o => o.GiaVon);

    public static string Label(PosStockKind k) => k switch
    {
        PosStockKind.Nhap => "Nhập hàng",
        PosStockKind.HuyNhap => "Hủy phiếu nhập",
        PosStockKind.Ban => "Bán",
        PosStockKind.HoanBan => "Hủy hóa đơn, trả lại kho",
        PosStockKind.KiemKho => "Kiểm kho",
        _ => "Hỏng, hao hụt",
    };
}
