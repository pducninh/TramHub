using TramHub.Core.Shared;

namespace TramHub.Core.Pos;

public enum PosExpenseKind
{
    NguyenLieu = 1,
    NhanCong = 2,
    MatBang = 3,
    DienNuoc = 4,
    SuaChua = 5,
    Khac = 9,
}

/// <summary>
/// Khoản chi của quán đối tác (chủ khác). TÁCH HẲN sổ thu chi của chủ trạm (<see cref="CashEntry"/>): chủ trạm không xem được.
/// Không xóa dòng, chỉ đánh dấu <see cref="XoaLuc"/>.
/// </summary>
public class PosShopExpense : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int ShopId { get; set; }
    public DateTime Ngay { get; set; }
    public PosExpenseKind Loai { get; set; } = PosExpenseKind.NguyenLieu;
    public decimal SoTien { get; set; }
    public string? GhiChu { get; set; }

    /// <summary>Nhân viên lấy tiền mặt bán hàng đang giữ để chi: trừ vào tiền phải nộp khi chốt ca.</summary>
    public bool TuTienBan { get; set; }
    public string NguoiTaoId { get; set; } = string.Empty;
    public string? NguoiTao { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.Now;

    /// <summary>Lần chốt ca đã trừ khoản này (không khóa ngoại); có rồi thì không xóa được nữa.</summary>
    public long? ChotCaId { get; set; }
    public DateTime? XoaLuc { get; set; }
    public string? NguoiXoa { get; set; }

    public PosShop? Shop { get; set; }
}

public static class PosExpenseRules
{
    public const int MaxGhiChu = 200;
    public const decimal MaxTien = 1_000_000_000;

    public static readonly IReadOnlyList<PosExpenseKind> All =
        [PosExpenseKind.NguyenLieu, PosExpenseKind.NhanCong, PosExpenseKind.MatBang, PosExpenseKind.DienNuoc, PosExpenseKind.SuaChua, PosExpenseKind.Khac];

    public static string Label(PosExpenseKind k) => k switch
    {
        PosExpenseKind.NguyenLieu => "Nguyên liệu, hàng bán",
        PosExpenseKind.NhanCong => "Lương nhân viên",
        PosExpenseKind.MatBang => "Mặt bằng",
        PosExpenseKind.DienNuoc => "Điện, nước, internet",
        PosExpenseKind.SuaChua => "Dụng cụ, sửa chữa",
        _ => "Chi khác",
    };

    public static string Icon(PosExpenseKind k) => k switch
    {
        PosExpenseKind.NguyenLieu => "bi-basket",
        PosExpenseKind.NhanCong => "bi-people",
        PosExpenseKind.MatBang => "bi-shop",
        PosExpenseKind.DienNuoc => "bi-lightning-charge",
        PosExpenseKind.SuaChua => "bi-tools",
        _ => "bi-three-dots",
    };

    /// <summary>null = hợp lệ. Nhân viên chi từ tiền bán hàng thì bắt buộc ghi mua gì.</summary>
    public static string? Validate(PosExpenseKind loai, decimal? soTien, DateTime ngay, string? ghiChu, bool tuTienBan, DateTime homNay)
    {
        if (!Enum.IsDefined(loai)) return "Chọn khoản chi.";
        if (soTien is not > 0 || soTien > MaxTien) return "Nhập số tiền chi.";
        if (ngay.Date > homNay.Date) return "Ngày chi không được ở tương lai.";
        if (ngay.Date < homNay.Date.AddYears(-1)) return "Ngày chi quá cũ (chỉ ghi trong 1 năm gần đây).";
        return tuTienBan && string.IsNullOrWhiteSpace(ghiChu) ? "Ghi rõ đã mua gì." : null;
    }
}

/// <summary>Một dòng chi trong tháng. <paramref name="Id"/> null = tự lấy từ phiếu nhập kho (sửa ở trang Kho).</summary>
public sealed record PosBookLine(long? Id, DateTime Ngay, PosExpenseKind Loai, decimal SoTien, string? GhiChu, string? Nguoi, bool TuTienBan, bool DaChotCa, bool DaXoa);

/// <summary>Sổ tháng của quán đối tác theo tiền thật vào – ra: tiền bán + đối soát điểm − chi.</summary>
public sealed record PosShopBook(decimal TienMat, decimal ChuyenKhoan, decimal DoiSoat, IReadOnlyList<PosBookLine> Dong)
{
    public decimal TienBan => TienMat + ChuyenKhoan;
    public decimal Chi => Dong.Where(d => !d.DaXoa).Sum(d => d.SoTien);
    public decimal ConLai => TienBan + DoiSoat - Chi;
    public IReadOnlyList<(PosExpenseKind Loai, decimal Tien)> TheoLoai =>
        Dong.Where(d => !d.DaXoa).GroupBy(d => d.Loai).Select(g => (g.Key, g.Sum(x => x.SoTien))).OrderByDescending(x => x.Item2).ToList();

    /// <summary>Phiếu nhập kho chưa hủy tự là khoản chi nguyên liệu, không phải ghi lại.</summary>
    public static PosShopBook Build(decimal tienMat, decimal chuyenKhoan, decimal doiSoat, IEnumerable<PosShopExpense> chi, IEnumerable<PosPurchase> nhap) =>
        new(tienMat, chuyenKhoan, doiSoat,
            chi.Select(c => new PosBookLine(c.Id, c.Ngay, c.Loai, c.SoTien, c.GhiChu, c.NguoiTao, c.TuTienBan, c.ChotCaId != null, c.XoaLuc != null))
                .Concat(nhap.Where(p => p.HuyLuc == null && p.TongTien > 0)
                    .Select(p => new PosBookLine(null, p.Luc.Date, PosExpenseKind.NguyenLieu, p.TongTien, p.NhaCungCap, p.NguoiNhap, false, false, false)))
                .OrderByDescending(d => d.Ngay).ThenByDescending(d => d.Id ?? long.MaxValue).ToList());
}
