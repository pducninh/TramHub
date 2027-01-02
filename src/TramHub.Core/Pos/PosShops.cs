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
public class PosShop : ITenantOwned, IPosCheckoutConfig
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

    // Thu tiền & in (riêng từng quán). Quán của chủ khác: tài khoản của CHỦ QUÁN — để trống thì không hiện QR.
    public string? BankBin { get; set; }
    public string? BankAccountNo { get; set; }
    public string? BankAccountName { get; set; }
    public int KhoGiayMm { get; set; } = 80;
    public bool TuInHoaDon { get; set; }
    public bool InPhieuBep { get; set; }
    public string? ChanHoaDon { get; set; }
    public string? LogoTep { get; set; }
    public int GiamGiaToiDa { get; set; }
    public string? SePayKhoaHash { get; set; }
    public DateTime? SePayKhoaLuc { get; set; }
    public DateTime? SePayTinCuoiLuc { get; set; }

    /// <summary>Giới thiệu ngắn hiện cho khách (VD "Cà phê rang xay, bánh mì nóng").</summary>
    public string? MoTa { get; set; }

    /// <summary>Giờ mở cửa dạng chữ (VD "6:00 – 22:00").</summary>
    public string? GioMoCua { get; set; }

    /// <summary>Quán đối tác: chỉ tính chốt ca cho tiền thu từ lúc này (bỏ đơn cũ trước khi có chốt ca, hoặc lúc quán còn của chủ trạm). null = tính hết.</summary>
    public DateTime? ChotCaTu { get; set; }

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

/// <summary>Cấu hình thu tiền & in dùng chung kiểu cho quầy của trạm (<see cref="PosSetting"/>) và từng quán (<see cref="PosShop"/>).</summary>
public interface IPosCheckoutConfig
{
    /// <summary>Mã BIN ngân hàng VietQR (6 số).</summary>
    string? BankBin { get; set; }
    string? BankAccountNo { get; set; }
    string? BankAccountName { get; set; }
    /// <summary>Khổ giấy máy in nhiệt: 58 hoặc 80 (mm).</summary>
    int KhoGiayMm { get; set; }
    /// <summary>Thu tiền xong tự mở bản in hóa đơn.</summary>
    bool TuInHoaDon { get; set; }
    /// <summary>Đơn khách gọi tại xe: tự in phiếu bếp khi đơn tới màn hình bán hàng.</summary>
    bool InPhieuBep { get; set; }
    /// <summary>Dòng cuối hóa đơn (VD "Cảm ơn quý khách – Wifi: ...").</summary>
    string? ChanHoaDon { get; set; }
    /// <summary>Logo (32 hex, tệp ở pos-photos của chủ đầu tư) — in đầu hóa đơn, hiện ở màn hình bán hàng / gọi món. Đổi CHỈ qua <c>PosPhotos.SaveLogoAsync</c>.</summary>
    string? LogoTep { get; set; }
    /// <summary>Nhân viên được tự giảm tối đa bao nhiêu % một hóa đơn (0 = không được); chủ trạm / quản lý quán không giới hạn.</summary>
    int GiamGiaToiDa { get; set; }
    /// <summary>Khóa SePay gửi kèm khi báo tiền về (chỉ lưu bản băm); null = chưa kết nối.</summary>
    string? SePayKhoaHash { get; set; }
    DateTime? SePayKhoaLuc { get; set; }
    /// <summary>SePay gửi tin gần nhất lúc nào; null = kết nối chưa chạy (<see cref="PosBankRules.DangChay"/>).</summary>
    DateTime? SePayTinCuoiLuc { get; set; }
}

public sealed record PosBankAccount(string Bin, string AccountNo, string? AccountName);

/// <summary>Cấu hình thu tiền & in đã áp cho một người bán.</summary>
/// <param name="LogoUrl">Logo in đầu hóa đơn (bản lớn); null = chỉ in tên.</param>
public sealed record PosCheckout(string TenNoiBan, PosBankAccount? Bank, int KhoGiayMm, bool TuInHoaDon, bool InPhieuBep, string? ChanHoaDon, string? LogoUrl = null);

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

    public static readonly int[] KhoGiay = [58, 80];

    /// <summary>Tài khoản nhận tiền hợp lệ (BIN 6 số + số tài khoản) hoặc null.</summary>
    public static PosBankAccount? BankOf(IPosCheckoutConfig? c)
    {
        var bin = c?.BankBin?.Trim();
        var acc = c?.BankAccountNo?.Trim().Replace(" ", "");
        if (bin is not { Length: 6 } || !bin.All(char.IsAsciiDigit) || string.IsNullOrEmpty(acc)) return null;
        return new PosBankAccount(bin, acc, string.IsNullOrWhiteSpace(c!.BankAccountName) ? null : c.BankAccountName.Trim());
    }

    /// <summary>
    /// Cấu hình thu tiền & in cho người bán: quán dùng cấu hình của quán, quầy dùng cấu hình chung.
    /// Tài khoản nhận tiền: quán của chủ khác CHỈ dùng tài khoản của quán (không có thì không hiện QR — tiền không vào nhầm chủ trạm);
    /// quầy / quán của chủ trạm thiếu tài khoản thì dùng tài khoản chung, rồi tới <paramref name="ownerFallback"/> (VD tài khoản rửa xe).
    /// </summary>
    public static PosCheckout Checkout(PosShop? shop, PosSetting setting, string tenQuay, PosBankAccount? ownerFallback = null)
    {
        IPosCheckoutConfig cfg = shop != null ? shop : setting;
        var bank = BankOf(cfg);
        if (bank == null && BelongsToOwner(shop)) bank = (shop != null ? BankOf(setting) : null) ?? ownerFallback;
        return new PosCheckout(shop?.Ten ?? tenQuay, bank, cfg.KhoGiayMm == 58 ? 58 : 80, cfg.TuInHoaDon, cfg.InPhieuBep,
            string.IsNullOrWhiteSpace(cfg.ChanHoaDon) ? null : cfg.ChanHoaDon.Trim(), LogoOf(shop, setting, thumb: false));
    }

    /// <summary>
    /// Logo của người bán: quán dùng logo của quán; quán của chủ trạm chưa có logo thì dùng logo quầy của trạm;
    /// quán chủ khác KHÔNG mượn logo chủ trạm (tránh khách nhầm đơn vị bán). Null = chưa có.
    /// </summary>
    public static string? LogoOf(PosShop? shop, PosSetting? setting, bool thumb = true)
    {
        if (LogoTepOf(shop, setting) is not { } tep) return null;
        return PosPhotoRules.LogoUrl(shop?.TenantId ?? setting!.TenantId, tep, thumb);
    }

    /// <summary>Tên tệp logo theo cùng quy tắc với <see cref="LogoOf"/> (ghép vào ảnh món do AI vẽ).</summary>
    public static string? LogoTepOf(PosShop? shop, PosSetting? setting)
    {
        if (shop != null && PosPhotoRules.IsValidName(shop.LogoTep)) return shop.LogoTep;
        return BelongsToOwner(shop) && PosPhotoRules.IsValidName(setting?.LogoTep) ? setting!.LogoTep : null;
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
