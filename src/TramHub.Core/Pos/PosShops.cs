using TramHub.Core.Shared;

namespace TramHub.Core.Pos;

public enum PosShopKind
{
    CaPhe = 1,
    DoAn = 2,
    TapHoa = 3,
    Khac = 9,
}

/// <summary>
/// Quán bán hàng đặt tại một trạm sạc (café, quán ăn, tạp hóa…). Quán có thể là của chủ trạm (<see cref="LaCuaChuTram"/>)
/// hoặc của chủ khác thuê mặt bằng / hợp tác. Khách dùng chung ví điểm của chủ đầu tư; điểm trừ / cộng ở quán độc lập
/// được đối soát tiền giữa chủ trạm và chủ quán (<see cref="PosShopRules.Settle"/>).
/// </summary>
public class PosShop : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public string Ten { get; set; } = string.Empty;
    public PosShopKind Loai { get; set; } = PosShopKind.CaPhe;

    /// <summary>Chủ trạm tự kinh doanh: doanh thu quán tính vào sổ của chủ trạm, không cần đối soát điểm.</summary>
    public bool LaCuaChuTram { get; set; }

    public string? ChuQuan { get; set; }
    public string? SoDienThoai { get; set; }

    /// <summary>Mỗi bao nhiêu đồng khách trả bằng tiền thì cộng 1 điểm. null = theo cấu hình chung; 0 = không cộng điểm.</summary>
    public int? TichDiemMoiVnd { get; set; }

    /// <summary>Nhận đơn khách quét QR gọi món ra xe.</summary>
    public bool NhanGoiMonTaiXe { get; set; } = true;

    public bool DangHoatDong { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public Station? Station { get; set; }
}

/// <summary>Tài khoản nhân viên của quán (vai trò <c>NhanVienQuan</c>): chỉ bán hàng cho quán được gán.</summary>
public class PosShopStaff : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int ShopId { get; set; }
    public string UserId { get; set; } = string.Empty;

    /// <summary>Quản lý quán: sửa thực đơn, xem đối soát của quán.</summary>
    public bool LaQuanLy { get; set; }

    public PosShop? Shop { get; set; }
}

/// <summary>Đối soát một quán độc lập trong kỳ.</summary>
public sealed record PosShopSettlement(
    int ShopId, string TenQuan, int SoDon, decimal DoanhThu, decimal TienKhachTra,
    int DiemTru, decimal TienTruBangDiem, int DiemCong, decimal TienDiemCong)
{
    /// <summary>Dương: chủ trạm trả quán; âm: quán trả chủ trạm.</summary>
    public decimal ChuTramTraQuan => TienTruBangDiem - TienDiemCong;
}

public static class PosShopRules
{
    public static string KindLabel(PosShopKind k) => k switch
    {
        PosShopKind.CaPhe => "Cà phê / đồ uống",
        PosShopKind.DoAn => "Quán ăn",
        PosShopKind.TapHoa => "Tạp hóa / tiện lợi",
        _ => "Khác",
    };

    public static string KindIcon(PosShopKind k) => k switch
    {
        PosShopKind.CaPhe => "bi-cup-hot",
        PosShopKind.DoAn => "bi-egg-fried",
        PosShopKind.TapHoa => "bi-basket",
        _ => "bi-shop",
    };

    /// <summary>Mức cộng điểm áp cho hóa đơn: quán có mức riêng thì dùng, không thì theo cấu hình chung.</summary>
    public static int EarnRate(PosShop? shop, PosSetting setting) => shop?.TichDiemMoiVnd ?? setting.TichDiemMoiVnd;

    /// <summary>Doanh thu hóa đơn có thuộc chủ trạm không (quầy chủ trạm hoặc quán của chủ trạm).</summary>
    public static bool BelongsToOwner(PosShop? shop) => shop == null || shop.LaCuaChuTram;

    /// <summary>
    /// Đối soát hóa đơn ĐÃ THU của một quán độc lập: khách trả bằng điểm → chủ trạm trả quán số tiền điểm đã trừ
    /// (theo giá trị điểm lúc bán, lưu ở hóa đơn); quán cộng điểm cho khách → quán trả chủ trạm điểm × giá trị 1 điểm.
    /// </summary>
    public static PosShopSettlement Settle(PosShop shop, IEnumerable<PosOrder> orders, int giaTriMotDiemVnd)
    {
        var paid = orders.Where(o => o.ShopId == shop.Id && o.TrangThai == PosOrderStatus.DaThanhToan).ToList();
        var diemCong = paid.Sum(o => o.SoDiemCong);
        return new PosShopSettlement(shop.Id, shop.Ten, paid.Count,
            paid.Sum(o => o.TongTien), paid.Sum(o => o.TienMat + o.ChuyenKhoan),
            paid.Sum(o => o.SoDiemTru), paid.Sum(o => o.TienTruBangDiem),
            diemCong, diemCong * (decimal)giaTriMotDiemVnd);
    }
}
