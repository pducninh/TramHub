using TramHub.Core.Shared;

namespace TramHub.Core.Pos;

/// <summary>Món bán tại quầy café / đồ ăn (chung chủ đầu tư hoặc riêng một trạm).</summary>
public class PosProduct : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>Null = bán ở mọi trạm.</summary>
    public int? StationId { get; set; }

    public string Ten { get; set; } = string.Empty;

    /// <summary>Nhóm hiển thị (VD "Cà phê", "Nước", "Đồ ăn").</summary>
    public string? Nhom { get; set; }

    public decimal Gia { get; set; }
    public int ThuTu { get; set; }
    public bool DangBan { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    /// <summary>Quán bán món này; null = quầy của chủ trạm (khi đó <see cref="StationId"/> null = mọi trạm).</summary>
    public int? ShopId { get; set; }

    /// <summary>
    /// Ảnh món: 32 hex ngẫu nhiên, tệp ở App_Data/pos-photos/{TenantId}/{AnhTep}.jpg (+ "_t" bản thu nhỏ).
    /// Null = chưa có ảnh (hiện ô màu theo nhóm). Đổi CHỈ qua <c>PosPhotos.SaveAsync</c>.
    /// </summary>
    public string? AnhTep { get; set; }

    /// <summary>Ảnh do AI vẽ — khách thấy dòng "Ảnh minh họa". Đổi sang ảnh tự chụp thì tắt.</summary>
    public bool AnhAi { get; set; }

    /// <summary>Mô tả ngắn cho khách (VD "Phin truyền thống, sữa đặc"), tối đa <see cref="PosPhotoRules.MaxMoTa"/> ký tự.</summary>
    public string? MoTa { get; set; }

    /// <summary>Món nổi bật / bán chạy — đứng đầu thực đơn của khách, có nhãn.</summary>
    public bool NoiBat { get; set; }

    /// <summary>Đang báo hết ở trạm đang xem (<see cref="PosSoldOut"/>). Không lưu trên bảng này — <c>PosService.MenuAsync</c> điền.</summary>
    public bool HetMon { get; set; }

    /// <summary>Giá vốn một phần (chưa gồm phần thêm của size / topping); null = chưa nhập. Nhập hàng thì tự tính bình quân.</summary>
    public decimal? GiaVon { get; set; }
    /// <summary>Hàng đếm được (chai, lon, bánh): bán ra tự trừ kho (<see cref="PosStock"/>).</summary>
    public bool TheoDoiKho { get; set; }
    /// <summary>Còn từ số này trở xuống thì báo sắp hết.</summary>
    public int MucSapHet { get; set; } = 5;
    /// <summary>Số còn ở trạm đang xem; null = không theo dõi. Không lưu — <c>PosService.MenuAsync</c> điền.</summary>
    public int? TonKho { get; set; }

    /// <summary>Thuế suất GTGT riêng của món (<see cref="PosEInvoiceRules.ThueSuat"/>); null = theo cài đặt hóa đơn điện tử.</summary>
    public int? ThueSuat { get; set; }

    /// <summary>Nhóm size / topping của món — đọc qua <see cref="PosOptionRules.Groups"/>.</summary>
    public List<PosProductOption> TuyChon { get; set; } = [];

    public Station? Station { get; set; }
    public PosShop? Shop { get; set; }
}

public enum PosOrderSource
{
    TaiQuay = 0,
    /// <summary>Khách quét QR tại trụ, gọi món mang ra xe.</summary>
    TaiXe = 1,
    /// <summary>Khách ngồi tại bàn quét QR của bàn (<see cref="PosTable"/>).</summary>
    TaiBan = 2,
}

public enum PosOrderStatus
{
    ChoThanhToan = 0,
    DaThanhToan = 1,
    DaHuy = 2,
}

/// <summary>Hình thức trả phần tiền còn lại sau khi trừ điểm.</summary>
public enum PosMoneyMethod
{
    TienMat = 0,
    ChuyenKhoan = 1,
    /// <summary>Một phần tiền mặt, phần còn lại chuyển khoản.</summary>
    CaHai = 2,
}

/// <summary>Hóa đơn bán hàng. <see cref="SoHoaDon"/> là ReferenceId của bút toán điểm (SourceModule.Pos).</summary>
public class PosOrder : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }

    /// <summary>Duy nhất toàn nền tảng, VD "POS261214AB3K".</summary>
    public string SoHoaDon { get; set; } = string.Empty;

    public PosOrderSource Nguon { get; set; }

    /// <summary>Vị trí giao món khi gọi tại xe (VD "Trụ 3").</summary>
    public string? ViTri { get; set; }

    public PosOrderStatus TrangThai { get; set; }

    /// <summary>Số khách phải trả = tiền hàng − <see cref="GiamGia"/> + <see cref="PhuThu"/>. Gán CHỈ qua <see cref="PosPriceRules"/>.</summary>
    public decimal TongTien { get; set; }
    public decimal TienHang => TongTien + GiamGia - PhuThu;
    public decimal GiamGia { get; set; }
    public string? LyDoGiam { get; set; }
    /// <summary>Giảm tay theo phần trăm / số tiền (hoặc phần giảm đã chốt khi gộp, tách). Cả hai null = theo chương trình.</summary>
    public int? GiamPhanTram { get; set; }
    public decimal? GiamSoTien { get; set; }
    /// <summary>Chương trình đang áp (<see cref="PosPromotion"/>, không khóa ngoại) — cũng để đếm lượt dùng mã.</summary>
    public int? KhuyenMaiId { get; set; }
    public decimal PhuThu { get; set; }
    public string? TenPhuThu { get; set; }
    public int SoDiemTru { get; set; }
    public decimal TienTruBangDiem { get; set; }
    public decimal TienMat { get; set; }
    public decimal ChuyenKhoan { get; set; }
    /// <summary>Tiền mặt khách đưa (để in tiền thối); null = không ghi.</summary>
    public decimal? TienKhachDua { get; set; }
    public decimal TienThoi => TienKhachDua is decimal d && d > TienMat ? d - TienMat : 0;
    public int SoDiemCong { get; set; }

    public int? CustomerId { get; set; }
    public string? SoDienThoai { get; set; }
    public string? GhiChu { get; set; }

    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public DateTime? ThanhToanLuc { get; set; }
    public string? NguoiThu { get; set; }

    /// <summary>Tài khoản đã thu tiền — để tính tiền mặt mỗi nhân viên đang giữ (chốt ca).</summary>
    public string? NguoiThuId { get; set; }

    /// <summary>Lần chốt ca đã nộp khoản tiền mặt này (<c>CashHandover.Id</c>, không khóa ngoại); null = nhân viên còn giữ.</summary>
    public long? ChotCaId { get; set; }

    /// <summary>Đã tự in phiếu bếp (đơn khách gọi tại xe) — tránh in lặp khi màn hình bán hàng tải lại.</summary>
    public DateTime? DaInBepLuc { get; set; }
    /// <summary>Đã in phiếu tạm tính đưa khách lần đầu lúc nào — bớt món / hủy sau đó được đánh dấu trong nhật ký.</summary>
    public DateTime? InTamTinhLuc { get; set; }
    public string? LyDoHuy { get; set; }
    /// <summary>Đã trừ kho cho hóa đơn này (<c>PosInventory.SellAsync</c>).</summary>
    public DateTime? TruKhoLuc { get; set; }

    /// <summary>Quán bán hóa đơn này; null = quầy của chủ trạm.</summary>
    public int? ShopId { get; set; }

    /// <summary>Bàn gọi đơn này (khách quét QR bàn hoặc nhân viên ghi hộ); <see cref="ViTri"/> lưu tên bàn lúc đó.</summary>
    public int? TableId { get; set; }

    /// <summary>Tên người gọi món tại bàn (khách tự nhập); hóa đơn gộp cả bàn thì là các tên nối nhau.</summary>
    public string? TenKhach { get; set; }
    public const int MaxTenKhachGop = 200;

    /// <summary>Quán bấm "Nhận đơn" (bắt đầu làm món).</summary>
    public DateTime? NhanDonLuc { get; set; }
    /// <summary>Đã mang đủ món ra cho khách.</summary>
    public DateTime? PhucVuXongLuc { get; set; }

    /// <summary>Đơn đã gộp vào hóa đơn này khi thu tiền cả bàn (trạng thái Đã hủy nhưng KHÔNG phải đơn hủy). Không khóa ngoại.</summary>
    public long? GopVaoId { get; set; }

    public Station? Station { get; set; }
    public PosShop? Shop { get; set; }
    public PosTable? Table { get; set; }
    public List<PosOrderLine> Lines { get; set; } = [];
}

public class PosOrderLine : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public long OrderId { get; set; }
    public int? ProductId { get; set; }
    public string TenMon { get; set; } = string.Empty;
    public decimal DonGia { get; set; }
    /// <summary>Lựa chọn lúc gọi (VD "Size L, Trân châu"); <see cref="DonGia"/> đã gồm tiền thêm.</summary>
    public string? TuyChon { get; set; }
    /// <summary>Ghi chú riêng của món (VD "ít đá").</summary>
    public string? GhiChu { get; set; }
    public int SoLuong { get; set; }
    /// <summary>Giá vốn một phần lúc bán (gồm size, topping); null = lúc đó chưa nhập giá vốn.</summary>
    public decimal? GiaVon { get; set; }

    /// <summary>Người gọi món này (đơn tại bàn) — giữ lại khi gộp hóa đơn cả bàn.</summary>
    public string? NguoiGoi { get; set; }

    public decimal ThanhTien => DonGia * SoLuong;
}

/// <summary>Cấu hình bán hàng của chủ đầu tư (một dòng / chủ đầu tư). Phần thu tiền & in áp cho QUẦY của trạm.</summary>
public class PosSetting : ITenantOwned, IPosCheckoutConfig
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>1 điểm trừ được bao nhiêu đồng khi thanh toán.</summary>
    public int GiaTriMotDiemVnd { get; set; } = 1000;

    /// <summary>Mỗi bao nhiêu đồng trả bằng tiền thì cộng 1 điểm (0 = không cộng điểm khi mua).</summary>
    public int TichDiemMoiVnd { get; set; } = 20000;

    /// <summary>Cho khách quét QR tại trụ để gọi món ra xe.</summary>
    public bool ChoGoiMonTaiXe { get; set; } = true;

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
}

public sealed record PosPayment(int SoDiem, decimal TienTruBangDiem, decimal TienConLai);

/// <summary>Quy tắc thuần của module POS (có test).</summary>
public static class PosRules
{
    public const int MaxQuantity = 99;
    public const int MaxLines = 30;

    public static readonly string[] NhomGoiY = ["Cà phê", "Trà", "Nước", "Đồ ăn", "Khác"];

    public static decimal Total(IEnumerable<PosOrderLine> lines) => lines.Sum(l => l.ThanhTien);

    /// <summary>
    /// Chia hóa đơn: khách muốn dùng <paramref name="soDiemMuonDung"/> điểm. Không dùng quá số điểm cần cho cả hóa đơn
    /// (làm tròn lên), phần tiền điểm không vượt tổng; phần còn lại trả tiền mặt / chuyển khoản.
    /// </summary>
    public static PosPayment Split(decimal tong, int soDiemMuonDung, int giaTriMotDiem)
    {
        if (tong <= 0 || soDiemMuonDung <= 0 || giaTriMotDiem <= 0) return new PosPayment(0, 0, Math.Max(0, tong));
        var canToiDa = (int)Math.Ceiling(tong / giaTriMotDiem);
        var diem = Math.Min(soDiemMuonDung, canToiDa);
        var tienDiem = Math.Min(tong, diem * (decimal)giaTriMotDiem);
        return new PosPayment(diem, tienDiem, tong - tienDiem);
    }

    /// <summary>Điểm cộng khi mua: chỉ tính trên phần trả bằng tiền.</summary>
    public static int EarnPoints(decimal tienDaTra, int tichDiemMoiVnd) =>
        tichDiemMoiVnd <= 0 || tienDaTra <= 0 ? 0 : (int)Math.Floor(tienDaTra / tichDiemMoiVnd);

    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>
    /// Số hóa đơn = mã xem đơn công khai (/goi-mon/don/{số}) → đuôi 6 ký tự từ bộ sinh ngẫu nhiên mật mã
    /// (~1 tỷ khả năng / ngày), người lạ không đoán được đơn của khách khác.
    /// </summary>
    public static string NewInvoiceNo(DateTime now)
    {
        var tail = System.Security.Cryptography.RandomNumberGenerator.GetString(Alphabet, 6);
        return $"POS{now:yyMMdd}{tail}";
    }

    public static string StatusLabel(PosOrderStatus s) => s switch
    {
        PosOrderStatus.ChoThanhToan => "Chờ thanh toán",
        PosOrderStatus.DaThanhToan => "Đã thanh toán",
        PosOrderStatus.DaHuy => "Đã hủy",
        _ => s.ToString(),
    };

    public static string StatusLabel(PosOrder o) => o.GopVaoId != null ? "Đã gộp" : StatusLabel(o.TrangThai);

    /// <summary>Đơn có nơi giao món (khách tự gọi, hoặc nhân viên ghi cho một bàn) — hiện vị trí và in phiếu bếp.</summary>
    public static bool CoNoiGiao(PosOrder o) => o.Nguon != PosOrderSource.TaiQuay || o.TableId != null;

    /// <summary>Biểu tượng nơi giao: bàn / ra xe / tự lấy tại quầy.</summary>
    public static string NoiGiaoIcon(PosOrder o) => o.TableId != null ? "bi-grid-3x3-gap" : o.ViTri == null ? "bi-shop" : "bi-car-front";

    public static string StatusBadge(PosOrderStatus s) => s switch
    {
        PosOrderStatus.ChoThanhToan => "text-bg-warning",
        PosOrderStatus.DaThanhToan => "text-bg-success",
        _ => "text-bg-secondary",
    };

    public static string Money(decimal v) => $"{v:N0} đ".Replace(',', '.');

    public const string LayTaiQuay = "Lấy tại quầy";

    /// <summary>Nơi giao món: vị trí xe khách ghi, hoặc "Lấy tại quầy" (khách vãng lai, không sạc).</summary>
    public static string NoiGiao(PosOrder o) => string.IsNullOrWhiteSpace(o.ViTri) ? LayTaiQuay : o.ViTri;

    /// <summary>Số gọi khách ngắn (4 ký tự cuối số hóa đơn) — đọc khi món xong.</summary>
    public static string SoGoi(PosOrder o) => o.SoHoaDon.Length > 4 ? o.SoHoaDon[^4..] : o.SoHoaDon;

    /// <summary>Đọc số tiền người dùng gõ: "25000", "25.000", "25,000 đ", "25 000" → 25000. Null nếu không có chữ số hoặc có ký tự lạ.</summary>
    public static decimal? ParseVnd(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Replace("vnđ", "", StringComparison.OrdinalIgnoreCase).Replace("vnd", "", StringComparison.OrdinalIgnoreCase).Trim().TrimEnd('đ', 'Đ');
        var digits = new string(t.Where(c => !(c is '.' or ',' or ' ' or '\u00A0')).ToArray());
        return digits.Length is > 0 and <= 12 && digits.All(char.IsAsciiDigit) ? decimal.Parse(digits) : null;
    }
}
