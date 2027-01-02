using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using TramHub.Core.Shared;

namespace TramHub.Core.Pos;

public enum PosBankResult
{
    /// <summary>Đủ tiền cho hóa đơn (tự thu, hoặc nhân viên đã thu chuyển khoản trước đó).</summary>
    DaKhop = 1,
    /// <summary>Nội dung không có số hóa đơn — tiền khác của chủ tài khoản, hoặc khách sửa nội dung.</summary>
    KhongCoMa = 2,
    KhongThayDon = 3,
    /// <summary>Tiền về ít hơn tổng hóa đơn: khách trả một phần (kèm tiền mặt / điểm) hoặc chuyển thiếu.</summary>
    MotPhan = 4,
    /// <summary>Hóa đơn đã hủy hoặc đã trả đủ rồi (chuyển trùng).</summary>
    DonDaDong = 5,
    /// <summary>Khác tài khoản đã khai (gồm cả tin "Gửi thử" của SePay).</summary>
    KhacTaiKhoan = 6,
}

/// <summary>Khoản tiền vào SePay báo cho một người bán (mỗi giao dịch một dòng, chặn nhận lặp theo mã giao dịch).</summary>
public class PosBankPayment : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    /// <summary>Kết nối nhận tin: null = tài khoản chung của chủ trạm; có giá trị = tài khoản riêng của quán.</summary>
    public int? ShopId { get; set; }
    public string MaGiaoDich { get; set; } = string.Empty;
    public decimal SoTien { get; set; }
    /// <summary>Khớp được hóa đơn thì chỉ giữ số hóa đơn; còn lại giữ nguyên văn (có thể có tên người chuyển).</summary>
    public string? NoiDung { get; set; }
    public DateTime ThoiGianGiaoDich { get; set; }
    public DateTime NhanLuc { get; set; }
    /// <summary>Hóa đơn nhận tiền (đã đi theo hóa đơn gộp). Không khóa ngoại.</summary>
    public long? OrderId { get; set; }
    public PosBankResult KetQua { get; set; }
    public string? GhiChu { get; set; }
    public DateTime? XuLyLuc { get; set; }
    public string? NguoiXuLy { get; set; }
}

/// <param name="ThuNgay">Đủ tiền và hóa đơn còn chờ → tự thu bằng chuyển khoản.</param>
public sealed record PosBankMatch(PosBankResult KetQua, string? GhiChu = null, bool ThuNgay = false);

/// <summary>Quy tắc thuần tự nhận tiền chuyển khoản bán hàng (có test).</summary>
public static partial class PosBankRules
{
    public const string NguoiThu = "SePay (tự động)";
    /// <summary>Giữ khoản không liên quan bán hàng bao lâu rồi xóa.</summary>
    public const int NgayGiuKhoanLa = 30;
    /// <summary>Thu chuyển khoản quá chừng này phút mà SePay chưa báo thì liệt kê để chủ quán soát.</summary>
    public const int PhutChoTien = 15;

    /// <summary>Khóa SePay gửi kèm: 64 ký tự hex, chỉ lưu bản băm.</summary>
    public static string NewKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    public static string HashKey(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();

    public static bool VerifyKey(string? key, string? hash) => !string.IsNullOrWhiteSpace(key) && !string.IsNullOrEmpty(hash)
        && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(HashKey(key.Trim())), Encoding.ASCII.GetBytes(hash));

    /// <summary>Các số hóa đơn trong nội dung chuyển khoản. Ngân hàng hay chèn dấu cách, dấu gạch, đổi chữ hoa / thường.</summary>
    public static List<string> InvoiceNos(string? noiDung) => string.IsNullOrWhiteSpace(noiDung) ? []
        : InvoiceRegex().Matches(Account(noiDung)).Select(m => m.Value).Distinct().Take(5).ToList();

    [GeneratedRegex(@"POS\d{6}[A-Z0-9]{6}")]
    private static partial Regex InvoiceRegex();

    /// <summary>Chỉ giữ chữ và số, viết hoa — để so số tài khoản / tìm số hóa đơn.</summary>
    public static string Account(string? s) => new((s ?? "").Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    /// <summary>
    /// Kết nối SePay phục vụ người bán này: nơi khai tài khoản mà QR của hóa đơn đang dùng (cùng thứ tự với <see cref="PosShopRules.Checkout"/>).
    /// Quán chủ khác chưa có tài khoản → null, KHÔNG bao giờ dùng kết nối của chủ trạm.
    /// </summary>
    public static IPosCheckoutConfig? ConfigOf(PosShop? shop, PosSetting setting) =>
        PosShopRules.BankOf(shop) != null ? shop : PosShopRules.BelongsToOwner(shop) && PosShopRules.BankOf(setting) != null ? setting : null;

    /// <summary>SePay đã gửi ít nhất một tin — chỉ khi đó mới hứa "tự nhận tiền".</summary>
    public static bool DangChay(IPosCheckoutConfig? c) => c is { SePayKhoaHash: not null, SePayTinCuoiLuc: not null };

    /// <summary>
    /// Khoản <paramref name="soTien"/> vừa về cho hóa đơn đã nhận <paramref name="daNhan"/> trước đó. Chỉ tự thu khi đủ TOÀN BỘ hóa đơn;
    /// trả một phần thì để nhân viên thu nốt phần tiền mặt / điểm.
    /// </summary>
    public static PosBankMatch Match(PosOrder o, decimal daNhan, decimal soTien)
    {
        var tong = daNhan + soTien;
        string Du(decimal can) => $"Khách chuyển dư {PosRules.Money(tong - can)}.";
        switch (o.TrangThai)
        {
            case PosOrderStatus.ChoThanhToan:
                return tong >= o.TongTien
                    ? new(PosBankResult.DaKhop, tong > o.TongTien ? Du(o.TongTien) : null, ThuNgay: true)
                    : new(PosBankResult.MotPhan, $"Hóa đơn {PosRules.Money(o.TongTien)}, đã nhận {PosRules.Money(tong)}, còn thiếu {PosRules.Money(o.TongTien - tong)}.");
            case PosOrderStatus.DaThanhToan when daNhan < o.ChuyenKhoan:
                return tong >= o.ChuyenKhoan
                    ? new(PosBankResult.DaKhop, tong > o.ChuyenKhoan ? Du(o.ChuyenKhoan) : "Nhân viên đã bấm thu trước khi tiền báo về.")
                    : new(PosBankResult.MotPhan, $"Hóa đơn đã thu {PosRules.Money(o.ChuyenKhoan)} chuyển khoản nhưng mới về {PosRules.Money(tong)}.");
            case PosOrderStatus.DaThanhToan:
                return new(PosBankResult.DonDaDong, o.ChuyenKhoan > 0 ? "Hóa đơn đã trả đủ, khách chuyển trùng. Cần hoàn tiền." : "Hóa đơn đã thu tiền mặt / điểm mà khách vẫn chuyển khoản. Cần hoàn tiền.");
            default:
                return new(PosBankResult.DonDaDong, "Hóa đơn đã hủy trước khi tiền về. Cần hoàn tiền.");
        }
    }

    /// <summary>
    /// Khoản cần người xem: không tìm được đơn, đơn đã đóng, hoặc tiền về của hóa đơn (<paramref name="daNhan"/>, chỉ khoản đã khớp /
    /// một phần) khác số chuyển khoản đã ghi. Hóa đơn còn chờ thu thì để nhân viên thu nốt, quá 12 giờ mới nhắc.
    /// </summary>
    public static bool CanXuLy(PosBankPayment p, PosOrder? o, decimal daNhan, DateTime now) => p.XuLyLuc == null && p.KetQua switch
    {
        PosBankResult.KhongThayDon or PosBankResult.DonDaDong => true,
        PosBankResult.MotPhan or PosBankResult.DaKhop => o?.TrangThai switch
        {
            PosOrderStatus.DaHuy => true,
            PosOrderStatus.DaThanhToan => o.ChuyenKhoan != daNhan,
            PosOrderStatus.ChoThanhToan => p.NhanLuc < now.AddHours(-12),
            _ => false,
        },
        _ => false,
    };

    public static string Label(PosBankResult r) => r switch
    {
        PosBankResult.DaKhop => "Đã khớp",
        PosBankResult.KhongCoMa => "Không có số hóa đơn",
        PosBankResult.KhongThayDon => "Không tìm thấy hóa đơn",
        PosBankResult.MotPhan => "Trả một phần",
        PosBankResult.DonDaDong => "Hóa đơn đã đóng",
        PosBankResult.KhacTaiKhoan => "Khác tài khoản / gửi thử",
        _ => r.ToString(),
    };

    public static string Badge(PosBankResult r) => r switch
    {
        PosBankResult.DaKhop => "text-bg-success",
        PosBankResult.KhongCoMa or PosBankResult.KhacTaiKhoan => "text-bg-secondary",
        _ => "text-bg-warning",
    };
}
