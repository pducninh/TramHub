using System.Globalization;
using System.Text.RegularExpressions;
using TramHub.Core.Shared;

namespace TramHub.Core.Pos;

/// <summary>
/// Kết nối hóa đơn điện tử (SePay eInvoice) của MỘT người bán: <see cref="ShopId"/> null = chủ trạm (quầy mọi trạm + quán của chủ trạm),
/// có giá trị = quán của chủ khác (tự đứng tên hóa đơn). Chọn CHỈ qua <see cref="PosEInvoiceRules.SellerShopId"/>.
/// </summary>
public class PosEInvoiceConfig : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int? ShopId { get; set; }
    public bool DangBat { get; set; }
    /// <summary>Dùng môi trường thử của SePay (hóa đơn không có giá trị).</summary>
    public bool ChayThu { get; set; }
    public string ClientId { get; set; } = string.Empty;
    /// <summary>client_secret mã hóa bằng Data Protection (mất <c>dp-keys</c> thì nhập lại).</summary>
    public string SecretMaHoa { get; set; } = string.Empty;

    /// <summary>Tài khoản nhà cung cấp hóa đơn, mẫu số (1 = GTGT, 2 = bán hàng) và ký hiệu (VD C26TSE) lấy từ SePay.</summary>
    public string? TaiKhoanId { get; set; }
    public string? NhaCungCap { get; set; }
    public string? MauSo { get; set; }
    public string? KyHieu { get; set; }

    /// <summary>Thuế suất GTGT cho món chưa khai riêng (chỉ dùng với mẫu 1).</summary>
    public int ThueSuat { get; set; } = 8;
    /// <summary>Thu tiền xong tự xuất (sau <see cref="PosEInvoiceRules.PhutCho"/> phút); tắt = nhân viên bấm từng hóa đơn.</summary>
    public bool TuXuat { get; set; }
    public string? LoiCuoi { get; set; }

    public bool CoThue => MauSo == PosEInvoiceRules.MauGtgt;
    public bool SanSang => DangBat && TaiKhoanId != null && MauSo != null && KyHieu != null;
}

public enum PosEInvoiceStatus
{
    /// <summary>Đang chờ gửi (còn sửa được thông tin người mua).</summary>
    ChoGui = 0,
    /// <summary>Đã gửi nhưng chưa nhận trả lời (mất mạng, tắt máy giữa chừng) → tra lại trước, KHÔNG gửi lại ngay.</summary>
    DangGui = 1,
    /// <summary>SePay đã nhận, đang phát hành.</summary>
    ChoKetQua = 2,
    DaXuat = 3,
    /// <summary>Chắc chắn chưa có hóa đơn → sửa rồi gửi lại được.</summary>
    Loi = 4,
    /// <summary>Không chắc hóa đơn đã lên cơ quan thuế hay chưa → chỉ được tra lại, KHÔNG gửi lại (tránh hóa đơn trùng).</summary>
    CanKiemTra = 5,
    /// <summary>Hóa đơn bán hàng đã hủy trước khi gửi.</summary>
    DaBo = 6,
}

/// <summary>Hóa đơn điện tử của một hóa đơn bán hàng (mỗi đơn tối đa một). Mã tham chiếu gửi SePay = <see cref="SoHoaDon"/>.</summary>
public class PosEInvoice : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    /// <summary>Người đứng tên hóa đơn (<see cref="PosEInvoiceConfig.ShopId"/>).</summary>
    public int? ShopId { get; set; }
    public long OrderId { get; set; }
    public string SoHoaDon { get; set; } = string.Empty;
    public decimal TongTien { get; set; }
    public decimal TienThue { get; set; }
    /// <summary>Concurrency token: tiến trình nền và người bấm không cùng đổi một hóa đơn.</summary>
    public PosEInvoiceStatus TrangThai { get; set; }
    public bool ChayThu { get; set; }

    // Người mua — để trống = khách lẻ không lấy hóa đơn.
    public string? NguoiMua { get; set; }
    public string? TenDonVi { get; set; }
    public string? MaSoThue { get; set; }
    public string? DiaChi { get; set; }
    public string? Email { get; set; }

    public string? MaTheoDoi { get; set; }
    public string? SoHddt { get; set; }
    public string? MauSo { get; set; }
    public string? KyHieu { get; set; }
    public DateTime? NgayXuat { get; set; }
    public string? PdfUrl { get; set; }
    public string? Loi { get; set; }

    public DateTime TaoLuc { get; set; }
    /// <summary>Lần xử lý kế tiếp (gửi, tra trạng thái).</summary>
    public DateTime LanToi { get; set; }
    public DateTime? GuiLuc { get; set; }
    public int SoLanThu { get; set; }

    public PosOrder? Order { get; set; }
}

/// <summary>Thông tin người mua khách đưa; trống hết = khách lẻ.</summary>
public sealed record PosBuyer(string? NguoiMua, string? TenDonVi, string? MaSoThue, string? DiaChi, string? Email)
{
    public static readonly PosBuyer KhachLe = new(null, null, null, null, null);
}

/// <summary>Một dòng hóa đơn điện tử. <paramref name="TruocThue"/> + <paramref name="TienThue"/> = tiền khách trả cho dòng.</summary>
public sealed record PosEInvoiceLine(string Ten, int SoLuong, decimal DonGia, int? ThueSuat, decimal TruocThue, decimal TienThue);

/// <summary>Quy tắc thuần hóa đơn điện tử (có test).</summary>
public static partial class PosEInvoiceRules
{
    public const string MauGtgt = "1", MauBanHang = "2";
    public const string KhachLe = "Khách lẻ không lấy hóa đơn";
    /// <summary>Tự xuất sau khi thu bao lâu — để kịp nhập thông tin công ty hoặc hủy đơn thu nhầm.</summary>
    public const int PhutCho = 10;
    /// <summary>SePay xử lý một yêu cầu tối đa 2 giờ; qua mốc này mà không thấy hóa đơn thì chắc chắn chưa có.</summary>
    public static readonly TimeSpan HanXuLy = TimeSpan.FromHours(2.5);
    public const int SoLanThuToiDa = 8;

    /// <summary>Thuế suất SePay nhận; -2 không chịu thuế, -1 không kê khai.</summary>
    public static readonly int[] ThueSuat = [10, 8, 5, 0, -2, -1];

    public static string TaxLabel(int t) => t switch { -2 => "Không chịu thuế", -1 => "Không kê khai thuế", _ => $"{t}%" };

    /// <summary>Hóa đơn của quán chủ khác do chính quán đứng tên; quầy và quán của chủ trạm do chủ trạm đứng tên.</summary>
    public static int? SellerShopId(PosShop? shop) => PosShopRules.BelongsToOwner(shop) ? null : shop!.Id;

    /// <summary>
    /// Các dòng hóa đơn: giá bán đã gồm thuế, giảm giá và phụ thu chia đều theo tỷ lệ vào từng món. Cộng mọi dòng (trước thuế + thuế)
    /// đúng bằng <see cref="PosOrder.TongTien"/>. <paramref name="thue"/> null = hóa đơn bán hàng, không tách thuế.
    /// </summary>
    public static List<PosEInvoiceLine> Lines(PosOrder o, Func<int?, int>? thue) => PosSalesReports.Net(o).Select(x =>
    {
        var suat = thue?.Invoke(x.Dong.ProductId);
        var truoc = suat > 0 ? Math.Round(x.Tien * 100 / (100 + suat.Value), 0, MidpointRounding.AwayFromZero) : x.Tien;
        return new PosEInvoiceLine(x.Dong.TenMon + (x.Dong.TuyChon == null ? "" : $" ({x.Dong.TuyChon})"), x.Dong.SoLuong, Math.Round(truoc / Math.Max(1, x.Dong.SoLuong), 4), suat, truoc, x.Tien - truoc);
    }).ToList();

    public static string PaymentMethod(PosOrder o) =>
        o.TienTruBangDiem > 0 ? "KHAC" : (o.TienMat > 0, o.ChuyenKhoan > 0) switch { (true, true) => "TM/CK", (true, false) => "TM", (false, true) => "CK", _ => "KHAC" };

    /// <summary>Nội dung gửi SePay. Ngày lập bắt buộc là hôm nay; <c>total_amount</c> = đúng số khách trả.</summary>
    public static object Request(PosEInvoiceConfig c, PosEInvoice h, PosOrder o, IReadOnlyList<PosEInvoiceLine> lines, DateTime now)
    {
        var buyer = new Dictionary<string, object?> { ["type"] = h.MaSoThue != null ? "company" : "personal", ["name"] = h.NguoiMua ?? h.TenDonVi ?? KhachLe };
        void Add(string k, string? v) { if (v != null) buyer[k] = v; }
        Add("legal_name", h.TenDonVi); Add("tax_code", h.MaSoThue); Add("address", h.DiaChi); Add("email", h.Email);
        return new Dictionary<string, object?>
        {
            ["template_code"] = c.MauSo, ["invoice_series"] = c.KyHieu, ["provider_account_id"] = c.TaiKhoanId,
            ["issued_date"] = now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), ["currency"] = "VND",
            ["reference_code"] = h.SoHoaDon, ["payment_method"] = PaymentMethod(o), ["is_draft"] = false, ["buyer"] = buyer,
            ["items"] = lines.Select((l, i) =>
            {
                // Món tặng (0 đ) ghi là hàng khuyến mại.
                var d = new Dictionary<string, object?> { ["line_number"] = i + 1, ["line_type"] = l.TruocThue + l.TienThue > 0 ? 1 : 2, ["item_name"] = l.Ten, ["unit"] = "Phần", ["quantity"] = l.SoLuong, ["unit_price"] = l.DonGia };
                if (l.ThueSuat is int t) { d["tax_rate"] = t; d["tax_amount"] = (long)l.TienThue; }
                return d;
            }).ToList(),
            ["total_amount"] = (long)lines.Sum(l => l.TruocThue + l.TienThue),
        };
    }

    /// <summary>Lỗi nhập thông tin người mua, hoặc null kèm bản đã làm sạch.</summary>
    public static string? Clean(PosBuyer b, out PosBuyer sach)
    {
        static string? C(string? s) => string.IsNullOrWhiteSpace(s) ? null : string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        sach = new(C(b.NguoiMua), C(b.TenDonVi), C(b.MaSoThue)?.Replace(" ", ""), C(b.DiaChi), C(b.Email)?.ToLowerInvariant());
        if (sach.MaSoThue is { } mst && !MstRegex().IsMatch(mst)) return "Mã số thuế gồm 10 số, 12 số hoặc 10 số kèm -001.";
        if (sach.MaSoThue != null && (sach.TenDonVi == null || sach.DiaChi == null)) return "Có mã số thuế thì cần cả tên công ty và địa chỉ.";
        if (sach.TenDonVi != null && sach.MaSoThue == null) return "Nhập mã số thuế của công ty.";
        if (sach.Email is { } e && !EmailRegex().IsMatch(e)) return "Email chưa đúng, VD: ketoan@congty.vn.";
        if (sach.NguoiMua?.Length > 150 || sach.TenDonVi?.Length > 250 || sach.DiaChi?.Length > 300 || sach.Email?.Length > 150) return "Thông tin quá dài.";
        return null;
    }

    [GeneratedRegex(@"^(\d{10}(-?\d{3})?|\d{12})$")] private static partial Regex MstRegex();
    [GeneratedRegex(@"^[^\s@<>]+@[^\s@<>]+\.[^\s@<>]+$")] private static partial Regex EmailRegex();

    /// <summary>Lúc tự gửi: sau <see cref="PhutCho"/> phút nhưng vẫn trong ngày thu tiền (ngày hóa đơn = ngày gửi).</summary>
    public static DateTime AutoSendAt(DateTime thuLuc)
    {
        var cuoiNgay = thuLuc.Date.AddHours(23).AddMinutes(50);
        var t = thuLuc.AddMinutes(PhutCho);
        return t <= cuoiNgay ? t : thuLuc > cuoiNgay ? thuLuc : cuoiNgay;
    }

    /// <summary>Ký hiệu "C26TSE" mang năm 2026 → sang năm phải lấy ký hiệu mới từ SePay.</summary>
    public static bool SeriesOfYear(string? kyHieu, int nam) =>
        kyHieu is { Length: >= 3 } && kyHieu.Substring(1, 2) == (nam % 100).ToString("00");

    /// <summary>Ký hiệu năm nay thay cho <paramref name="cu"/>: cùng mẫu số và cùng phần đuôi; chỉ có một ký hiệu thì dùng luôn. Null = phải chọn tay.</summary>
    public static string? NextSeries(string cu, string mauSo, IEnumerable<(string MauSo, string KyHieu)> mau, int nam)
    {
        var ok = mau.Where(m => m.MauSo == mauSo && SeriesOfYear(m.KyHieu, nam)).Select(m => m.KyHieu).Distinct().ToList();
        return ok.FirstOrDefault(k => cu.Length >= 3 && k[0] == cu[0] && k[3..] == cu[3..]) ?? (ok.Count == 1 ? ok[0] : null);
    }

    public static TimeSpan PollDelay(TimeSpan daCho) =>
        daCho < TimeSpan.FromMinutes(2) ? TimeSpan.FromSeconds(15) : daCho < TimeSpan.FromMinutes(30) ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(5);

    public static TimeSpan RetryDelay(int lan) => TimeSpan.FromMinutes(lan switch { <= 1 => 1, 2 => 2, 3 => 5, 4 => 15, _ => 30 });

    /// <summary>Câu của SePay khi không biết hóa đơn đã lên cơ quan thuế hay chưa — tuyệt đối không gửi lại.</summary>
    public static bool KhongChac(string? message) => message?.Contains("chưa xác nhận được kết quả", StringComparison.OrdinalIgnoreCase) == true;

    public static bool SuaDuoc(PosEInvoice h) => h.TrangThai is PosEInvoiceStatus.ChoGui or PosEInvoiceStatus.Loi or PosEInvoiceStatus.DaBo;

    /// <summary>Hóa đơn bán hàng đã hủy nhưng hóa đơn điện tử đã (hoặc có thể đã) xuất → phải làm thủ tục điều chỉnh / thay thế.</summary>
    public static bool HuySauKhiXuat(PosEInvoice h, PosOrder? o) => o?.TrangThai == PosOrderStatus.DaHuy
        && h.TrangThai is (PosEInvoiceStatus.DaXuat or PosEInvoiceStatus.DangGui or PosEInvoiceStatus.ChoKetQua or PosEInvoiceStatus.CanKiemTra);

    public static string Label(PosEInvoiceStatus s) => s switch
    {
        PosEInvoiceStatus.ChoGui => "Chờ gửi",
        PosEInvoiceStatus.DangGui or PosEInvoiceStatus.ChoKetQua => "Đang phát hành",
        PosEInvoiceStatus.DaXuat => "Đã xuất",
        PosEInvoiceStatus.Loi => "Chưa xuất được",
        PosEInvoiceStatus.CanKiemTra => "Cần kiểm tra với SePay",
        _ => "Đã bỏ",
    };

    public static string Badge(PosEInvoiceStatus s) => s switch
    {
        PosEInvoiceStatus.DaXuat => "text-bg-success",
        PosEInvoiceStatus.Loi or PosEInvoiceStatus.CanKiemTra => "text-bg-danger",
        PosEInvoiceStatus.DaBo => "text-bg-secondary",
        _ => "text-bg-warning",
    };

    /// <summary>Mã lỗi SePay → câu nói rõ phải làm gì.</summary>
    public static string ErrorText(string? code, string? message) => code switch
    {
        "QUOTA_HAS_BEEN_USERD_UP" => "Đã hết số hóa đơn của gói SePay. Mua thêm ở SePay rồi bấm gửi lại.",
        "BILLING_IS_UNPAID" => "Gói hóa đơn ở SePay chưa thanh toán. Thanh toán rồi bấm gửi lại.",
        "REGISTRATION_NOT_TAX_APPROVED" => "Cơ quan thuế chưa duyệt đăng ký hóa đơn điện tử của bạn. Duyệt xong thì bấm gửi lại.",
        "REGISTRATION_NOT_COMPLETE" => "Bạn chưa hoàn tất đăng ký hóa đơn điện tử ở SePay.",
        "INVOICE_DATE_BEFORE_TAX_APPROVAL" => "Ngày hóa đơn sớm hơn ngày cơ quan thuế duyệt đăng ký.",
        "EINVOICE_ACCOUNT_NOT_FOUND" => "Tài khoản hóa đơn không còn ở SePay. Vào Cài đặt chọn lại.",
        "UNAUTHORIZED" => "SePay không nhận mã kết nối. Vào Cài đặt nhập lại Client ID và Client Secret.",
        _ => "SePay từ chối: " + (string.IsNullOrWhiteSpace(message) ? code ?? "không rõ lý do" : message.Trim()),
    };
}
