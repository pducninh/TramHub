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

    /// <summary>Cho khách trả bằng điểm ở quán (chủ trạm trả quán khi đối soát). Tắt thì quán chỉ nhận tiền.</summary>
    public bool NhanTraBangDiem { get; set; } = true;

    /// <summary>Phần hóa đơn tối đa được trả bằng điểm (10–100 %). null = không giới hạn.</summary>
    public int? TraDiemToiDaPhanTram { get; set; }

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
    int DiemTru, decimal TienTruBangDiem, int DiemCong, decimal TienDiemCong,
    int SoQua = 0, decimal TienQua = 0)
{
    /// <summary>Dương: chủ trạm trả quán; âm: quán trả chủ trạm.</summary>
    public decimal ChuTramTraQuan => TienTruBangDiem + TienQua - TienDiemCong;
}

/// <summary>
/// Một tháng đối soát ĐÃ CHỐT với quán độc lập: lưu lại số liệu lúc chốt (không đổi khi giá trị điểm đổi sau này)
/// và bút toán sổ thu chi tương ứng. Mỗi quán một lần / tháng.
/// </summary>
public class PosShopPayout : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int ShopId { get; set; }
    /// <summary>Ngày 1 của tháng đối soát.</summary>
    public DateTime Thang { get; set; }

    public int SoDon { get; set; }
    public decimal DoanhThu { get; set; }
    public int DiemTru { get; set; }
    public decimal TienTruBangDiem { get; set; }
    public int DiemCong { get; set; }
    public decimal TienDiemCong { get; set; }
    public int SoQua { get; set; }
    public decimal TienQua { get; set; }
    public int GiaTriMotDiemVnd { get; set; }
    /// <summary>Dương: chủ trạm đã trả quán; âm: quán đã trả chủ trạm.</summary>
    public decimal SoTien { get; set; }

    /// <summary>Bút toán sổ thu chi tự tạo khi chốt (null khi số tiền = 0).</summary>
    public long? CashEntryId { get; set; }
    public string? GhiChu { get; set; }
    public string? NguoiChot { get; set; }
    public DateTime ChotLuc { get; set; } = DateTime.Now;

    public PosShop? Shop { get; set; }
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

    /// <summary>
    /// Số điểm tối đa được trừ cho hóa đơn: quầy chủ trạm = đủ cả hóa đơn; quán tắt nhận điểm = 0;
    /// quán giới hạn % = phần đó của tổng tiền (làm tròn xuống, không vượt quá giới hạn).
    /// </summary>
    public static int MaxPoints(PosShop? shop, decimal tongTien, int giaTriMotDiemVnd)
    {
        var gia = Math.Max(1, giaTriMotDiemVnd);
        if (shop is { NhanTraBangDiem: false }) return 0;
        if (shop?.TraDiemToiDaPhanTram is int pct and < 100)
            return (int)Math.Floor(tongTien * Math.Clamp(pct, 0, 100) / 100m / gia);
        return (int)Math.Ceiling(tongTien / gia);
    }

    /// <summary>Chỉ chốt được tháng đã kết thúc (hóa đơn tháng đó không còn đổi).</summary>
    public static bool CanClose(DateTime thang, DateTime today) =>
        new DateTime(thang.Year, thang.Month, 1).AddMonths(1) <= today.Date;

    /// <summary>Doanh thu hóa đơn có thuộc chủ trạm không (quầy chủ trạm hoặc quán của chủ trạm).</summary>
    public static bool BelongsToOwner(PosShop? shop) => shop == null || shop.LaCuaChuTram;

    /// <summary>
    /// Đối soát hóa đơn ĐÃ THU của một quán độc lập: khách trả bằng điểm → chủ trạm trả quán số tiền điểm đã trừ
    /// (theo giá trị điểm lúc bán, lưu ở hóa đơn); quán cộng điểm cho khách → quán trả chủ trạm điểm × giá trị 1 điểm;
    /// quà đổi điểm khách nhận tại quán (<paramref name="soQua"/>, <paramref name="tienQua"/> — module Tích điểm tính) → chủ trạm trả quán.
    /// </summary>
    public static PosShopSettlement Settle(PosShop shop, IEnumerable<PosOrder> orders, int giaTriMotDiemVnd, int soQua = 0, decimal tienQua = 0)
    {
        var paid = orders.Where(o => o.ShopId == shop.Id && o.TrangThai == PosOrderStatus.DaThanhToan).ToList();
        var diemCong = paid.Sum(o => o.SoDiemCong);
        return new PosShopSettlement(shop.Id, shop.Ten, paid.Count,
            paid.Sum(o => o.TongTien), paid.Sum(o => o.TienMat + o.ChuyenKhoan),
            paid.Sum(o => o.SoDiemTru), paid.Sum(o => o.TienTruBangDiem),
            diemCong, diemCong * (decimal)giaTriMotDiemVnd, soQua, tienQua);
    }
}
