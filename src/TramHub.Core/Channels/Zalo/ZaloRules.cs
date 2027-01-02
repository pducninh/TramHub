using System.Security.Cryptography;
using System.Text;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Fleet;
using TramHub.Core.Shared.Text;

namespace TramHub.Core.Channels.Zalo;

public enum ZaloCommandKind
{
    Khac = 0,
    HuongDan,
    Diem,
    Qua,
    Ma,
    Otp,
    LienKet,
    HuyLienKet,
    XacNhan,
    Huy,
    SoDienThoai,
    BaoCao,
    CachTichDiem,

    /// <summary>"kich hoat" = tự xác minh chủ ví bằng ảnh phiên sạc cũ.</summary>
    KichHoat,

    /// <summary>"dang ky" = mở tài khoản không cần phiếu sạc (Value = SĐT nếu nhắn kèm).</summary>
    DangKy,

    /// <summary>"xe" = xem xe của tôi; "xe 51K12345" = chọn xe đang sạc (Value = biển số chuẩn hóa, "" = biển số sai).</summary>
    Xe,

    /// <summary>"xep hang" = xem bảng xếp hạng tháng; "an xep hang" / "hien xep hang" (Value = "an" / "hien").</summary>
    XepHang,
}

public sealed record ZaloCommand(ZaloCommandKind Kind, string? Value = null);

/// <summary>Đọc lệnh khách / nhân viên nhắn vào OA (không phân biệt dấu, hoa thường).</summary>
public static class ZaloCommandParser
{
    /// <summary>Tin chỉ là một số thứ tự nhỏ (1–99, cho phép "số 3", "3."); khác → null.</summary>
    public static int? Number(string? text)
    {
        var t = TextNormalizer.Key(text ?? "");
        if (t.StartsWith("so")) t = t[2..];
        return t.Length is >= 1 and <= 2 && t.All(char.IsAsciiDigit) ? int.Parse(t) : null;
    }

    public static ZaloCommand Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new(ZaloCommandKind.Khac);
        var raw = text.Trim();
        var words = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var first = TextNormalizer.Key(words[0]);
        var all = TextNormalizer.Key(raw);

        if (all is "1" or "co" or "dongy" or "xacnhan" or "ok") return new(ZaloCommandKind.XacNhan);
        if (all is "0" or "huy" or "khong" or "thoi") return new(ZaloCommandKind.Huy);

        // "LK ABC234", "lienket ABC234", "LKABC234"
        if (first is "lk" or "lienket" && words.Length >= 2)
            return new(ZaloCommandKind.LienKet, LinkCodeRules.Normalize(string.Concat(words.Skip(1))));
        if (all.StartsWith("lk") && all.Length == 2 + LinkCodeRules.Length && LinkCodeRules.Normalize(all[2..]) is { } c)
            return new(ZaloCommandKind.LienKet, c);
        if (all.StartsWith("lienket") && LinkCodeRules.Normalize(all[7..]) is { } c2) return new(ZaloCommandKind.LienKet, c2);
        if (all is "huylk" or "huylienket" or "golienket") return new(ZaloCommandKind.HuyLienKet);

        var phone = TextNormalizer.Phone(raw);
        if (phone != null && raw.Count(char.IsLetter) == 0) return new(ZaloCommandKind.SoDienThoai, phone);

        // "dang ky", "dang ky 0912345678" (có chữ khác phía sau thì không phải lệnh này)
        if (all is "dangky" or "dangkytaikhoan" or "taotaikhoan" or "motaikhoan" or "movi") return new(ZaloCommandKind.DangKy);
        if (all.StartsWith("dangky") && TextNormalizer.Phone(all[6..]) is { } dk) return new(ZaloCommandKind.DangKy, dk);

        // "xe", "xe cua toi", "xe 51K-123.45", "bien so 51K12345"
        if (all is "xe" or "xecuatoi" or "xetoi" or "bienso") return new(ZaloCommandKind.Xe);
        if (first is "xe" or "bs" && words.Length >= 2)
            return new(ZaloCommandKind.Xe, VehiclePlate.Normalize(string.Concat(words.Skip(1))) ?? "");
        if (all.StartsWith("bienso") && words.Length >= 2)
            return new(ZaloCommandKind.Xe, VehiclePlate.Normalize(all[6..]) ?? "");

        if (first is "bc" or "baocao" or "baocaongay" && words.Length >= 2)
            return new(ZaloCommandKind.BaoCao, string.Join(' ', words.Skip(1)));

        return all switch
        {
            "diem" or "xemdiem" or "sodiem" or "vidiem" or "tradiem" => new(ZaloCommandKind.Diem),
            "qua" or "doiqua" or "xemqua" or "danhmucqua" or "uudai" => new(ZaloCommandKind.Qua),
            "ma" or "makhuyenmai" or "makm" or "xemma" or "macuatoi" => new(ZaloCommandKind.Ma),
            "otp" or "maotp" or "dangnhap" or "laymadangnhap" or "quenmatkhau" => new(ZaloCommandKind.Otp),
            "xephang" or "bangxephang" or "hang" or "thuhang" => new(ZaloCommandKind.XepHang),
            "anxephang" => new(ZaloCommandKind.XepHang, "an"),
            "hienxephang" => new(ZaloCommandKind.XepHang, "hien"),
            "kichhoat" or "kichhoatvi" or "kichhoattaikhoan" => new(ZaloCommandKind.KichHoat),
            "bc" or "baocao" or "baocaongay" => new(ZaloCommandKind.BaoCao),
            "cachtichdiem" or "tichdiem" or "huongdanchup" or "cachchup" or "chupanh" or "guianh" or "lamsaotichdiem" => new(ZaloCommandKind.CachTichDiem),
            "menu" or "hd" or "huongdan" or "help" or "trogiup" or "batdau" or "xinchao" or "chao" or "hi" or "hello" => new(ZaloCommandKind.HuongDan),
            _ => new(ZaloCommandKind.Khac),
        };
    }

    /// <summary>Đọc tham số ngày sau lệnh "bc" (VD: "hôm qua", "14/12", "14/12/2026"); trống → hôm nay; sai định dạng → null.</summary>
    public static DateTime? ParseReportDay(string? arg, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(arg)) return today.Date;
        var key = TextNormalizer.Key(arg);
        if (key is "homnay" or "nay") return today.Date;
        if (key is "homqua" or "qua") return today.Date.AddDays(-1);

        var raw = arg.Trim().Replace('-', '/');
        if (DateTime.TryParseExact(raw, ["d/M/yyyy", "dd/MM/yyyy"], System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var full))
            return full.Date;
        if (DateTime.TryParseExact($"{raw}/{today.Year}", ["d/M/yyyy", "dd/MM/yyyy"], System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var shortDate))
            return shortDate.Date > today.Date ? shortDate.Date.AddYears(-1) : shortDate.Date;
        return null;
    }
}

/// <summary>
/// Menu số trên OA: khách chỉ cần gõ MỘT chữ số (dễ trên điện thoại hơn gõ lệnh chữ).
/// Thứ tự mục phải khớp <see cref="ZaloText.Help"/>.
/// </summary>
public static class ZaloMenu
{
    public static readonly IReadOnlyList<(int So, ZaloCommandKind Lenh, string Nhan)> Items =
    [
        (1, ZaloCommandKind.Diem, "Xem điểm của tôi"),
        (2, ZaloCommandKind.Qua, "Xem quà & đổi điểm"),
        (3, ZaloCommandKind.Ma, "Mã khuyến mãi của tôi"),
        (4, ZaloCommandKind.Otp, "Lấy mã đăng nhập trang tích điểm"),
        (5, ZaloCommandKind.CachTichDiem, "Hướng dẫn chụp ảnh tích điểm"),
        (6, ZaloCommandKind.BaoCao, "Báo cáo hôm nay (chủ trạm)"),
    ];

    /// <summary>Tin chỉ gồm một chữ số 1–6 → lệnh tương ứng; mục 6 chỉ dành cho quản trị. Không phải số menu → null.</summary>
    public static ZaloCommandKind? Choice(string? text, bool laChuTram)
    {
        var t = text?.Trim().TrimEnd('.', ')');
        if (t is not { Length: 1 } || !char.IsAsciiDigit(t[0])) return null;
        var item = Items.FirstOrDefault(i => i.So == t[0] - '0');
        if (item.So == 0) return null;
        if (item.Lenh == ZaloCommandKind.BaoCao && !laChuTram) return null;
        return item.Lenh;
    }
}

/// <summary>Chữ ký webhook Zalo: X-ZEvent-Signature = "mac=" + sha256(appId + body + timestamp + OA secret key).</summary>
public static class ZaloSignature
{
    public static string Compute(string appId, string body, string timestamp, string oaSecretKey) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(appId + body + timestamp + oaSecretKey))).ToLowerInvariant();

    public static bool Verify(string? header, string appId, string body, string timestamp, string oaSecretKey)
    {
        if (string.IsNullOrWhiteSpace(header)) return false;
        var mac = header.Trim();
        var eq = mac.IndexOf('=');
        if (mac.StartsWith("mac", StringComparison.OrdinalIgnoreCase) && eq > 0) mac = mac[(eq + 1)..].Trim();
        var expected = Compute(appId, body, timestamp, oaSecretKey);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(mac.ToLowerInvariant()));
    }
}

public static class ZaloWindow
{
    /// <summary>Tin tư vấn miễn phí chỉ gửi được trong 7 ngày kể từ lần người dùng tương tác gần nhất.</summary>
    public static readonly TimeSpan FreeReply = TimeSpan.FromDays(7);

    public static bool CanSendFree(DateTime? lastInteraction, DateTime now) =>
        lastInteraction != null && now - lastInteraction.Value < FreeReply;

    /// <summary>Mã lỗi Zalo: người dùng quá hạn tương tác / không còn quan tâm OA.</summary>
    public static bool IsOutOfWindowError(int code) => code is -230 or -213 or -201;

    /// <summary>Access token hết hạn / không hợp lệ → làm mới rồi thử lại 1 lần.</summary>
    public static bool IsTokenError(int code) => code is -216 or -124 or -14014;
}

/// <summary>Chỉ tải ảnh từ máy chủ của Zalo (chống bị lợi dụng tải đường dẫn nội bộ).</summary>
public static class ZaloMediaUrl
{
    private static readonly string[] Hosts = { "zadn.vn", "zdn.vn", "zalo.me", "zaloapp.com", "zalo.vn" };

    public static bool IsAllowed(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return false;
        var host = u.Host.ToLowerInvariant();
        return Hosts.Any(h => host == h || host.EndsWith("." + h));
    }
}

public static class OtpRules
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    public const int MaxAttempts = 5;
    public const int MaxPerHour = 5;

    public static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    public static string? Normalize(string? raw)
    {
        var d = new string((raw ?? "").Where(char.IsDigit).ToArray());
        return d.Length == 6 ? d : null;
    }
}

public static class LinkCodeRules
{
    public const int Length = 6;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    public static string NewCode()
    {
        Span<char> c = stackalloc char[Length];
        for (var i = 0; i < Length; i++) c[i] = RedemptionCode.Alphabet[RandomNumberGenerator.GetInt32(RedemptionCode.Alphabet.Length)];
        return new string(c);
    }

    public static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = new string(raw.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        return s.Length == Length && s.All(ch => RedemptionCode.Alphabet.Contains(ch)) ? s : null;
    }
}

/// <summary>Loại tin gửi đi (cột ZaloOutbound.Loai).</summary>
public static class ZaloKinds
{
    public const string TraLoi = "tra-loi";
    public const string CongDiem = "cong-diem";
    public const string TuChoi = "tu-choi";
    public const string KhongTimThay = "khong-tim-thay";
    public const string PhieuXemLai = "phieu-xem-lai";
    public const string MaHetHan = "ma-het-han";
    public const string NhacExcel = "nhac-excel";
    public const string BaoCao = "bao-cao";
    public const string GiaHan = "gia-han";
    public const string SuCo = "su-co";
    public const string ChienDich = "chien-dich";
    /// <summary>Báo khách tài khoản ví vừa đặt / đổi mật khẩu (phát hiện người khác chiếm tài khoản).</summary>
    public const string BaoMat = "bao-mat";
    /// <summary>Báo chủ trạm có tiền rửa xe chuyển khoản không tự xử lý được.</summary>
    public const string TienRuaXe = "tien-rua-xe";
    /// <summary>Báo chủ trạm có tiền bán hàng chuyển khoản cần xem lại.</summary>
    public const string TienBanHang = "tien-ban-hang";
    /// <summary>Báo chủ trạm nhân viên vừa nộp tiền mặt cuối ca.</summary>
    public const string ChotCa = "chot-ca";
    /// <summary>Báo khách tiền trong ví thay đổi (nạp, trạm trả lại) — gửi ngay để khách phát hiện ghi sai.</summary>
    public const string ViTien = "vi-tien";

    /// <summary>Loại tin báo khách liên quan điểm — kèm số dư ví khi gửi.</summary>
    public static bool ShowsBalance(string loai) => loai is CongDiem or TuChoi or KhongTimThay;

    public static string Label(string loai) => loai switch
    {
        TraLoi => "Trả lời", CongDiem => "Cộng điểm", TuChoi => "Từ chối phiếu", KhongTimThay => "Không tìm thấy phiên",
        PhieuXemLai => "Phiếu cần xem lại", MaHetHan => "Mã sắp hết hạn", NhacExcel => "Nhắc nhập Excel", BaoCao => "Báo cáo ngày", GiaHan => "Gói dịch vụ", SuCo => "Sự cố trụ", ChienDich => "Chiến dịch", BaoMat => "Bảo mật tài khoản", TienRuaXe => "Tiền rửa xe", TienBanHang => "Tiền bán hàng", ChotCa => "Chốt ca tiền mặt", ViTien => "Ví tiền",
        "otp" => "Mã OTP", "anh" => "Ảnh", "xin-sdt" => "Mời chia sẻ SĐT", _ => loai,
    };
}

/// <summary>
/// Giờ yên lặng: tin báo thường ngày cho khách (cộng điểm, phiếu, mã sắp hết hạn, chiến dịch) phát sinh từ 21:00 đến trước 7:00
/// — VD nhập Excel đối soát ban đêm — được giữ lại, 7:00 sáng mới gửi (vẫn gom 1 tin / người). Tin bảo mật, trả lời trực tiếp
/// và tin cho chủ trạm không chờ.
/// </summary>
public static class ZaloQuietHours
{
    public const int BatDau = 21, KetThuc = 7;

    public static readonly string[] LoaiCho =
        [ZaloKinds.CongDiem, ZaloKinds.TuChoi, ZaloKinds.KhongTimThay, ZaloKinds.PhieuXemLai, ZaloKinds.MaHetHan, ZaloKinds.ChienDich];

    public static bool IsQuiet(DateTime now) => now.Hour >= BatDau || now.Hour < KetThuc;
}

public sealed record WalletLine(string TenChuDauTu, int SoDu, int DiemCho);

public sealed record RewardLine(string Ten, int SoDiem, string? MoTa);

/// <summary>Quà của một chủ đầu tư trong danh sách đổi quà đánh số trên Zalo.</summary>
public sealed record RewardGroup(string TenChuDauTu, int SoDu, IReadOnlyList<RewardLine> Rewards);

public sealed record CodeLine(string Ma, string TenQua, DateTime HetHan, string TenChuDauTu);

public sealed record StationDailyStat(string TenTram, int SoPhien, decimal Kwh, decimal DoanhThu);

public sealed record DailyReport
{
    public required string TenChuDauTu { get; init; }
    public required DateTime Ngay { get; init; }
    public int PhieuGui { get; init; }
    public int PhieuCongDiem { get; init; }
    public int DiemDaCong { get; init; }
    public int ChoDoiSoat { get; init; }
    public int CanXemLai { get; init; }
    public int MaDaDung { get; init; }
    public int KhachLanDauTichDiem { get; init; }
    public int KhachCuQuayLai { get; init; }
    public int DiemDoiQua { get; init; }
    public int DiemDungPos { get; init; }
    public int DiemDungRuaXe { get; init; }
    public int PhienSacTrongNgay { get; init; }
    public decimal KwhTrongNgay { get; init; }
    public decimal DoanhThuSacTrongNgay { get; init; }
    public IReadOnlyList<StationDailyStat> TheoTram { get; init; } = Array.Empty<StationDailyStat>();
    public DateTime? NgayDuLieuMoiNhat { get; init; }
    public int PhienNgayMoiNhat { get; init; }
    public decimal KwhNgayMoiNhat { get; init; }
}

/// <summary>Tóm tắt kết quả nhập file Excel V-Green qua Zalo để trả lời chủ trạm.</summary>
public sealed record ExcelImportSummary
{
    public required string TenFile { get; init; }
    public int SoMoi { get; init; }
    public int SoTrung { get; init; }
    public int SoLoi { get; init; }
    public decimal TongKwhMoi { get; init; }
    public DateTime? TuNgay { get; init; }
    public DateTime? DenNgay { get; init; }
    public int DoiSoatXacNhan { get; init; }
    public int DoiSoatDiemCong { get; init; }
    public int DoiSoatCanXemLai { get; init; }
    public int DoiSoatKhongTimThay { get; init; }
    public IReadOnlyDictionary<string, int> TramChuaKhaiBao { get; init; } = new Dictionary<string, int>();
    public string? LoiDauTien { get; init; }
    public string? LinkChiTiet { get; init; }
}

/// <summary>Soạn nội dung tin nhắn Zalo (thuần — kiểm thử được).</summary>
public static class ZaloText
{
    /// <summary>Zalo giới hạn tin chữ 2000 ký tự.</summary>
    public const int MaxLength = 2000;

    public static string Truncate(string s) => s.Length <= MaxLength ? s : s[..(MaxLength - 1)] + "…";

    /// <summary>
    /// Câu chào + menu số — gửi khi khách quan tâm OA và MỖI KHI tin nhắn không đúng cú pháp
    /// (khách không bao giờ bị bỏ lơ hay nhận câu "sai lệnh" khô khan).
    /// </summary>
    public static string Help(string tenOa, bool laChuTram, bool daLienKet, string? tenKhach = null, string? thongTinTichDiem = null)
    {
        var sb = new StringBuilder();
        var ten = string.IsNullOrWhiteSpace(tenKhach) ? "bạn" : tenKhach.Trim();
        sb.AppendLine($"👋 Chào {ten}! {tenOa} tích điểm mỗi lần sạc, đổi điểm lấy quà.");
        sb.AppendLine();
        sb.AppendLine(thongTinTichDiem ?? PointRateDescription(null));
        sb.AppendLine();
        sb.AppendLine("📸 Muốn tích điểm: gửi ngay ẢNH chụp chi tiết phiên sạc vào đây.");
        sb.AppendLine();
        sb.AppendLine("Hoặc nhắn MỘT SỐ để chọn:");
        foreach (var (so, lenh, nhan) in ZaloMenu.Items)
        {
            if (lenh == ZaloCommandKind.BaoCao && !laChuTram) continue;
            sb.AppendLine($"{so}️⃣ {nhan}");
        }
        sb.AppendLine();
        sb.AppendLine("🚗 Đổi xe đang sạc: nhắn xe + biển số (VD: xe 51K12345).");
        if (laChuTram)
        {
            sb.AppendLine();
            sb.AppendLine("📊 Chủ trạm: gửi thẳng file Excel (.xlsx) từ V-Green vào đây để nhập & đối soát.");
        }
        if (!daLienKet)
        {
            sb.AppendLine();
            sb.AppendLine("🔗 Lần đầu dùng: gửi ảnh phiếu sạc rồi nhắn số điện thoại, ví điểm được mở ngay trên Zalo.");
            sb.Append("🚿 Không sạc xe, chỉ rửa xe hay mua hàng: nhắn DANG KY để mở tài khoản.");
        }
        return sb.ToString().TrimEnd();
    }

    public static string PointRateDescription(IReadOnlyList<PointRateRule>? rules, DateTime? homNay = null)
    {
        var ngay = homNay ?? DateTime.Today;
        var activeRules = rules?
            .Where(r => r.DangBat && r.DiemMoiKwh > 0 && !PointRates.DaKetThuc(r, ngay))
            .OrderByDescending(r => r.StationId != null)
            .ThenBy(r => r.UuTien)
            .ThenBy(r => r.TuGio)
            .ToList();
        if (activeRules == null || activeRules.Count == 0)
            return "Tỷ lệ mặc định: 1 kWh = 1 điểm.";

        var sb = new StringBuilder("Điểm được tính theo giờ sạc và cấu hình của trạm:");
        foreach (var rule in activeRules)
        {
            var tram = string.IsNullOrWhiteSpace(rule.Station?.TenTram)
                ? rule.StationId == null ? "Mọi trạm" : "Trạm riêng"
                : rule.Station.TenTram;
            var tenKhung = string.IsNullOrWhiteSpace(rule.Ten) ? "Khung giờ" : rule.Ten.Trim();
            sb.AppendLine();
            sb.Append($"• {tram}: {tenKhung} ({PointRates.PhamVi(rule, ngay)}) — {rule.DiemMoiKwh:0.##} điểm/kWh");
        }
        sb.AppendLine();
        sb.Append("Ngoài các khung giờ đã cấu hình: 1 kWh = 1 điểm.");
        return sb.ToString();
    }

    /// <summary>Mục 5 — hướng dẫn chụp ảnh đúng trang để AI đọc được.</summary>
    /// <summary>Tài xế không có phiếu ứng dụng nên không tự kích hoạt được bằng ảnh phiên cũ → nhờ nhân viên trạm.</summary>
    public static string DriverReceived(string tenTram, DriverCharge p, bool daLienKet) =>
        $"✅ Đã nhận ảnh {(p.AnhBatDau != null ? "lịch sử sạc" : "màn hình trụ")} tại {tenTram}{(p.CanKiemTra ? "" : $": {p.Kwh:0.##} kWh")}" +
        $"{(p.AnhBatDau is { } bd ? $", cắm sạc lúc {bd:HH:mm dd/MM}" : "")}.\n" +
        (p.CanKiemTra ? "Ảnh chưa rõ số kWh, nhân viên trạm sẽ xem lại.\n" : "") +
        (p.AnhMaPhien != null ? "⏳ Điểm được cộng sau khi trạm nhập dữ liệu sạc, thường 1–2 ngày."
            : $"⏳ Điểm được cộng khoảng {ClaimRules.HanGuiNgay} ngày sau khi sạc, nếu khớp dữ liệu của trạm.") +
        (daLienKet ? "" : "\n\n🔐 Để xem điểm và đổi quà, nhờ nhân viên trạm kích hoạt ví và liên kết Zalo này. Miễn phí, chỉ làm một lần.");

    public static string DriverNotFound(string tenTram, DateTime guiLuc, decimal kwh) =>
        $"🔍 Không tìm thấy lượt sạc {(kwh > 0 ? $"{kwh:0.##} kWh " : "")}gửi lúc {guiLuc:HH:mm dd/MM} trong dữ liệu của {tenTram}. Bạn hỏi nhân viên trạm để được kiểm tra.";

    public static string DriverYielded(string tenTram, DateTime guiLuc) =>
        $"⛔ Ảnh sạc gửi lúc {guiLuc:HH:mm dd/MM} tại {tenTram} không được cộng điểm: lượt sạc này đã được tích bằng ảnh ứng dụng VinFast. Nếu có nhầm lẫn, bạn hỏi nhân viên trạm.";

    public static string DriverRejected(string tenTram, DateTime guiLuc, string lyDo) =>
        $"⛔ Ảnh sạc gửi lúc {guiLuc:HH:mm dd/MM} tại {tenTram} không được nhận: {lyDo}";

    public static string DriverToReview(string tenTram, DateTime guiLuc, decimal kwh) =>
        $"🚕 Phiếu tài xế cần chọn phiên: {tenTram}, gửi lúc {guiLuc:HH:mm dd/MM}, {(kwh > 0 ? $"{kwh:0.##} kWh" : "chưa đọc được số kWh")}. Mở mục Tích điểm → Phiếu tài xế.";

    public static string Guide(string tenOa, string? linkHuongDan = null)
    {
        var msg =
            "📸 Cách tích điểm:\n" +
            "1. Mở ứng dụng VinFast → Pin và Sạc → Lịch sử sạc → chọn phiên đã sạc xong.\n" +
            "2. Chụp màn hình trang CHI TIẾT phiên sạc (thấy rõ mã dịch vụ, ngày giờ, số kWh và địa chỉ trạm).\n" +
            $"3. Gửi ảnh vào {tenOa}. Lần đầu sẽ được hỏi số điện thoại.\n\n" +
            "⏳ Điểm được cộng sau khi trạm đối soát dữ liệu sạc — bạn sẽ nhận tin báo ngay trên Zalo.\n" +
            "Mỗi phiên sạc chỉ tích điểm 1 lần. Nhắn \"menu\" để xem các lựa chọn khác.";
        if (!string.IsNullOrWhiteSpace(linkHuongDan))
            msg += "\n\n👉 Xem ảnh minh họa 4 bước: " + linkHuongDan;
        return msg;
    }

    /// <summary>
    /// KHÔNG dùng biểu mẫu "chia sẻ thông tin" của Zalo: khách sửa được số trong biểu mẫu nên không chứng minh được chủ số.
    /// </summary>
    public static string NeedLink(string tenOa) =>
        "🔒 Zalo của bạn chưa liên kết với ví điểm.\n" +
        "• Chưa từng tích điểm: gửi ảnh phiếu sạc vào đây, ví được mở và liên kết luôn.\n" +
        "• Không có xe điện: nhắn DANG KY để mở tài khoản.\n" +
        "• Đã có điểm: nhắn KICH HOAT để tự xác minh bằng ảnh phiên sạc cũ, hoặc nhờ nhân viên tại trạm cấp mã liên kết.\n" +
        $"• Đã có mật khẩu ví: đăng nhập trang tích điểm → \"Liên kết Zalo\" → nhắn mã vào {tenOa}.";

    public const string RegisterAskPhone =
        "📱 Mở tài khoản: nhắn SỐ ĐIỆN THOẠI của bạn (VD 0912345678). Nhắn 0 để thôi.";

    /// <summary>Hiện ĐỦ số để khách soát lại — gõ nhầm là mở tài khoản cho số của người khác.</summary>
    public static string RegisterConfirm(string phone, string linkChinhSach) =>
        $"Mở tài khoản cho số {phone}. Bạn kiểm tra đúng số của mình rồi nhắn 1 để đồng ý, nhắn 0 để thôi.\n" +
        $"(Nhắn 1 là bạn đồng ý Chính sách quyền riêng tư: {linkChinhSach})";

    public static string RegisterExists(string phone) =>
        $"Số {Masking.Phone(phone)} đã có tài khoản rồi. Nhắn KICH HOAT để tự xác minh bằng ảnh phiên sạc cũ, hoặc nhờ nhân viên tại trạm cấp mã liên kết Zalo.";

    public static string Registered(string phone) =>
        $"🎉 Đã mở tài khoản {Masking.Phone(phone)} và liên kết với Zalo này.\n" +
        "• Rửa xe, mua hàng tại trạm: đọc số điện thoại cho nhân viên để được ghi nhận.\n" +
        "• Nhắn 1 xem điểm, 2 xem quà, 4 lấy mã đăng nhập trang web.";

    public const string ProofAskPhone =
        "🔐 Kích hoạt ví: nhắn SỐ ĐIỆN THOẠI bạn dùng để tích điểm (VD 0912345678). Nhắn 0 để thôi.";

    public static string ProofAskImages(string phone, IReadOnlyList<DateTime> ngay) =>
        $"🔐 Kích hoạt ví {Masking.Phone(phone)}.\n" +
        "Mở ứng dụng VinFast → Pin và Sạc → Lịch sử sạc, chụp màn hình chi tiết phiên sạc:\n" +
        string.Join('\n', ngay.Select(d => $"• Ngày {d:dd/MM/yyyy}")) +
        (ngay.Count > 1 ? "\nGửi lần lượt từng ảnh vào đây." : "\nGửi ảnh vào đây.") +
        " Không phải số này thì nhắn số khác, nhắn 0 để thôi.";

    public static string VehicleChosen(string bienSo) =>
        $"🚗 Đã chọn xe {bienSo}.\nCác phiếu tích điểm gửi từ bây giờ sẽ ghi cho xe này. Đổi xe khác: nhắn xe + biển số.";

    public static string Vehicles(IReadOnlyList<string> bienSo)
    {
        if (bienSo.Count == 0)
            return "🚗 Bạn chưa lưu xe nào.\nNhắn xe + biển số để chọn xe đang sạc (VD: xe 51K12345).";
        var sb = new StringBuilder("🚗 Xe của bạn:\n");
        for (var i = 0; i < bienSo.Count; i++)
            sb.AppendLine($"• {bienSo[i]}{(i == 0 ? " (đang dùng)" : "")}");
        sb.Append("Đổi xe: nhắn xe + biển số (VD: xe 51K12345).");
        return sb.ToString();
    }

    private static string Vnd(decimal v) => $"{v:N0} đ".Replace(',', '.');

    public static string MoneyToppedUp(decimal soTien, decimal soDu) =>
        $"💵 Đã nạp {Vnd(soTien)} vào ví. Số dư: {Vnd(soDu)}.\nTiền này dùng để rửa xe tại trạm. Số tiền không đúng? Báo ngay nhân viên trạm.";

    public static string MoneyReturned(decimal soTien, decimal soDu) =>
        $"💵 Trạm đã trả lại bạn {Vnd(soTien)} từ ví. Số dư còn {Vnd(soDu)}.\nBạn chưa nhận được tiền? Báo ngay chủ trạm.";

    public static string MoneyBalances(IEnumerable<(string Ten, decimal SoDu)> vi) =>
        "💵 Tiền trong ví:\n" + string.Join("\n", vi.Select(v => $"• {v.Ten}: {Vnd(v.SoDu)}"));

    /// <summary>Bảng xếp hạng tháng của một chủ đầu tư, kèm vị trí của khách. Tên đã rút gọn qua <see cref="LeaderboardRules.PublicName"/>.</summary>
    public static string Leaderboard(string tenChuDauTu, DateTime thang, IReadOnlyList<LeaderEntry> bang, int customerId, bool dangAn, string? giaiThuong)
    {
        var sb = new StringBuilder($"🏆 Khách sạc nhiều tháng {thang:M/yyyy}, {tenChuDauTu}\n");
        if (bang.Count < LeaderboardRules.SoKhachToiThieu) sb.Append("Tháng này chưa đủ khách để xếp hạng.\n");
        else
        {
            foreach (var e in bang.Take(LeaderboardRules.SoHangZalo))
                sb.Append($"{e.Hang}. {(e.Khach.CustomerId == customerId ? "Bạn" : e.TenCongKhai)}: {LeaderboardRules.KwhText(e.Khach.Kwh)}\n");
            if (!dangAn)
                sb.Append(LeaderboardRules.Position(bang, customerId) is { } p
                    ? $"Bạn đứng hạng {p.Hang}/{p.TongKhach}, {LeaderboardRules.KwhText(p.Kwh)}.\n"
                    : "Bạn chưa có lượt sạc nào được cộng điểm tháng này.\n");
        }
        if (!string.IsNullOrWhiteSpace(giaiThuong)) sb.Append($"Giải thưởng: {giaiThuong.Trim()}\n");
        return sb.ToString().TrimEnd();
    }

    public static string Wallets(IReadOnlyList<WalletLine> wallets, string? linkVi)
    {
        if (wallets.Count == 0)
            return "Bạn chưa có điểm. Gửi ảnh chụp chi tiết phiên sạc vào đây để bắt đầu tích điểm nhé! ⚡\nKhông sạc xe: đọc số điện thoại khi mua hàng, rửa xe tại trạm.";
        var sb = new StringBuilder("💰 Điểm của bạn:\n");
        foreach (var w in wallets)
        {
            sb.Append($"• {w.TenChuDauTu}: {w.SoDu:N0} điểm");
            if (w.DiemCho > 0) sb.Append($" (+{w.DiemCho:N0} chờ đối soát)");
            sb.AppendLine();
        }
        if (linkVi != null) sb.Append($"Xem chi tiết: {linkVi}");
        return sb.ToString().TrimEnd();
    }

    public static string Rewards(string tenChuDauTu, int soDu, IReadOnlyList<RewardLine> rewards, string linkDoi)
    {
        if (rewards.Count == 0) return $"{tenChuDauTu} hiện chưa mở quà đổi điểm.";
        var sb = new StringBuilder($"🎁 Quà của {tenChuDauTu} (bạn có {soDu:N0} điểm):\n");
        foreach (var r in rewards.Take(15))
            sb.AppendLine($"• {r.Ten} — {r.SoDiem:N0} điểm{(soDu >= r.SoDiem ? " ✅" : "")}");
        sb.Append($"Đổi quà: {linkDoi}");
        return sb.ToString();
    }

    /// <summary>Tổng số món tối đa trong một danh sách đổi quà trên Zalo (tin ngắn, chọn bằng số).</summary>
    public const int MaxRewardChoices = 20;

    /// <summary>Danh sách quà đánh số liên tục qua các chủ đầu tư (thứ tự = thứ tự trong <paramref name="groups"/>).</summary>
    public static string RewardChoices(IReadOnlyList<RewardGroup> groups, string linkWeb)
    {
        var sb = new StringBuilder();
        var so = 0;
        var duDiem = false;
        foreach (var g in groups)
        {
            if (sb.Length > 0) sb.AppendLine();
            if (g.Rewards.Count == 0)
            {
                sb.AppendLine($"{g.TenChuDauTu} hiện chưa mở quà đổi điểm.");
                continue;
            }
            sb.AppendLine($"🎁 Quà của {g.TenChuDauTu} (bạn có {g.SoDu:N0} điểm):");
            foreach (var r in g.Rewards)
            {
                var du = g.SoDu >= r.SoDiem;
                duDiem |= du;
                sb.AppendLine($"{++so}. {r.Ten} — {r.SoDiem:N0} điểm{(du ? " ✅" : "")}");
            }
        }
        sb.AppendLine();
        if (duDiem) sb.Append("👉 Nhắn SỐ món quà muốn đổi (VD 1) — món có ✅ là đủ điểm. Nhắn 0 để thôi.");
        else if (so > 0) sb.Append($"Bạn chưa đủ điểm đổi quà nào — tiếp tục gửi ảnh phiếu sạc để tích thêm nhé! ⚡\nXem trên web: {linkWeb}");
        return sb.ToString().TrimEnd();
    }

    public static string ConfirmRedeem(string tenQua, int soDiem, int soDu, string tenChuDauTu, int soNgayHieuLuc) =>
        $"🎁 Đổi \"{tenQua}\" của {tenChuDauTu} với {soDiem:N0} điểm?\n" +
        $"Sau khi đổi bạn còn {soDu - soDiem:N0} điểm. Mã dùng được trong {soNgayHieuLuc} ngày.\n\n" +
        "👉 Nhắn 1 để ĐỔI, nhắn 0 để thôi.";

    public static string Redeemed(string ma, string tenQua, DateTime hetHan, string tenChuDauTu, int soDuConLai) =>
        "✅ Đổi quà thành công!\n" +
        $"🎟️ Mã: {RedemptionCode.Display(ma)} — {tenQua} ({tenChuDauTu})\n" +
        $"Hạn dùng: {hetHan:dd/MM/yyyy}. Khi dùng, đưa nhân viên tại trạm quét mã QR bên dưới.\n" +
        $"Bạn còn {soDuConLai:N0} điểm. Nhắn 3 để xem lại mã.";

    public static string Codes(IReadOnlyList<CodeLine> codes, string linkMa)
    {
        if (codes.Count == 0) return "Bạn chưa có mã khuyến mãi nào còn hạn. Nhắn \"qua\" để xem quà đổi điểm.";
        var sb = new StringBuilder("🎟️ Mã khuyến mãi còn hạn (đưa nhân viên quét khi dùng):\n");
        foreach (var c in codes.Take(10))
            sb.AppendLine($"• {RedemptionCode.Display(c.Ma)} — {c.TenQua} ({c.TenChuDauTu}), hạn {c.HetHan:dd/MM/yyyy}");
        sb.Append($"Mở mã QR: {linkMa}");
        return sb.ToString();
    }

    public static string Otp(string code, string linkDangNhap) =>
        $"🔑 Mã đăng nhập của bạn: {code}\nHiệu lực {OtpRules.Lifetime.TotalMinutes:0} phút. Tuyệt đối không đưa mã này cho người khác, kể cả nhân viên.\nĐăng nhập: {linkDangNhap}";

    /// <summary>Ghi nhật ký thay cho tin OTP — không lưu mã.</summary>
    public const string OtpLog = "🔑 [Mã đăng nhập — đã ẩn khỏi nhật ký]";

    /// <summary>Báo khách mật khẩu ví vừa được đặt / đổi — nếu không phải khách làm thì lấy OTP đặt lại ngay.</summary>
    public static string PasswordChanged(DateTime at, string linkDatLai) =>
        $"🔐 Mật khẩu ví điểm của bạn vừa được đặt lúc {at:HH:mm dd/MM}.\n" +
        $"Nếu KHÔNG phải bạn: nhắn \"4\" lấy mã OTP rồi đặt lại mật khẩu ngay, và báo nhân viên trạm.\n{linkDatLai}";

    /// <summary>
    /// Dòng "tài khoản nhận điểm" trong tin về phiếu tích điểm. SĐT luôn che bớt; tên chỉ hiện đủ khi Zalo đã liên kết
    /// (<paramref name="daXacMinh"/>) — SĐT khách tự gõ có thể là số của người khác nên tên cũng phải che.
    /// </summary>
    public static string Account(string? phone, string? hoTen, bool daXacMinh)
    {
        var ten = string.IsNullOrWhiteSpace(hoTen) ? null : daXacMinh ? hoTen.Trim() : Masking.Name(hoTen);
        return $"👤 Khách hàng: {(ten == null ? "" : ten + " – ")}{Masking.Phone(phone)}";
    }

    /// <param name="taiKhoan">Dòng <see cref="Account"/> của khách được ghi phiếu.</param>
    /// <param name="soDu">null = Zalo chưa liên kết (SĐT tự gõ) → không cho xem số dư, không hứa báo tin.</param>
    /// <param name="nhacKichHoat">Câu <see cref="ActivationNudge"/> đặt cuối tin.</param>
    public static string ClaimResult(ClaimDecision d, string? tenTram, string? tenChuDauTu, int? soDu, string? taiKhoan = null, string? nhacKichHoat = null)
    {
        if (d.BiTuChoi)
            return "❌ Phiếu chưa được nhận:\n" + string.Join('\n', d.LyDoTuChoi.Select(x => "• " + x));
        var sb = new StringBuilder();
        var khach = taiKhoan == null ? "" : taiKhoan + "\n";
        var phien = d.MaPhien == null ? "" : $" (phiên …{d.MaPhien[^6..]})";
        switch (d.Status)
        {
            case ClaimStatus.DaXacNhan:
                sb.AppendLine($"✅ Đã cộng {d.DiemCong:N0} điểm{phien} tại {tenTram}.");
                sb.Append(khach);
                if (soDu is { } du) sb.Append($"Số dư {tenChuDauTu}: {du:N0} điểm.");
                break;
            case ClaimStatus.CanXemLai:
                sb.AppendLine($"📝 Đã nhận phiếu{phien}, dự kiến {d.DiemDuKien:N0} điểm.");
                sb.Append(khach);
                sb.AppendLine("Nhân viên trạm sẽ kiểm tra lại:");
                sb.Append(string.Join('\n', d.CanXemLai.Select(x => "• " + x)));
                break;
            default:
                sb.AppendLine($"📥 Đã nhận phiếu{phien} tại {tenTram}, dự kiến {d.DiemDuKien:N0} điểm.");
                sb.Append(khach);
                if (d.BatDauTheoMa?.Date == DateTime.Today)
                    sb.Append("Phiên sạc hôm nay sẽ được đối soát sau khi VinFast cập nhật dữ liệu chính xác, thường sau khi hết ngày. "
                        + (soDu == null ? "Dự kiến có điểm từ ngày mai." : "Hệ thống sẽ báo bạn qua Zalo, dự kiến từ ngày mai."));
                else
                    sb.Append("Điểm được cộng sau khi trạm đối soát dữ liệu (thường 1–2 ngày)" + (soDu == null ? "." : ", hệ thống sẽ báo bạn qua Zalo."));
                break;
        }
        var text = sb.ToString().TrimEnd();
        return nhacKichHoat == null ? text : text + "\n\n" + nhacKichHoat;
    }

    /// <summary>
    /// Nhắc khách kích hoạt ví để giữ quyền lợi (gắn cuối tin trả lời phiếu). Đã liên kết Zalo và đã đặt mật khẩu → null.
    /// Zalo đã liên kết tự lấy OTP được (menu 4); chưa liên kết thì chỉ nhân viên hoặc trang đã đăng nhập cấp được mã LK.
    /// </summary>
    public static string? ActivationNudge(bool daLienKet, bool daKichHoat) => (daLienKet, daKichHoat) switch
    {
        (true, true) => null,
        (true, false) => "🔐 Ví chưa kích hoạt. Nhắn 4 để lấy mã và đặt mật khẩu: giúp bạn giữ điểm khi đổi Zalo và đổi quà cả trên web.",
        (false, false) => "⚠️ Ví chưa kích hoạt nên bạn chưa xem điểm và đổi quà được. Để giữ quyền lợi, nhắn KICH HOAT để tự làm ngay tại đây, hoặc nhờ nhân viên tại trạm. Miễn phí, chỉ làm một lần.",
        (false, true) => "🔗 Zalo này chưa liên kết ví. Đăng nhập trang tích điểm → \"Liên kết Zalo\" để lấy mã, rồi xem điểm và đổi quà ngay tại đây.",
    };

    public static string ConfirmPhone(string phone, bool khachMoi, string? tenChe) => khachMoi
        ? $"Số {Masking.Phone(phone)} chưa có tài khoản tích điểm. Nhắn 1 để TẠO TÀI KHOẢN và tích điểm, nhắn 0 để hủy."
        : $"Số {Masking.Phone(phone)} đã có tài khoản{(tenChe == null ? "" : $" ({tenChe})")}. Có đúng là bạn? Nhắn 1 để tích điểm vào tài khoản này, 0 để hủy.";

    /// <summary>Số trạm tối đa trong danh sách chọn trạm (tin ngắn, chọn bằng số).</summary>
    public const int MaxStationChoices = 15;

    /// <summary>Phiếu trùng tên nhiều trạm, hoặc chưa nhận ra trạm → khách nhắn số thứ tự trạm đã sạc.</summary>
    public static string StationChoices(IReadOnlyList<StationCandidate> stations, string? linkWeb, bool khongNhanRa = false)
    {
        var sb = new StringBuilder(khongNhanRa
            ? "📍 Mình chưa nhận ra trạm trên ảnh. Bạn đã sạc ở trạm nào?\n"
            : "📍 Có nhiều trạm trùng tên. Bạn vừa sạc ở trạm nào?\n");
        for (var i = 0; i < stations.Count; i++)
        {
            var diaChi = stations[i].DiaChi?.Trim();
            if (diaChi?.Length > 70) diaChi = diaChi[..69] + "…";
            sb.Append($"\n{i + 1}. {stations[i].TenTram}{(string.IsNullOrEmpty(diaChi) ? "" : " — " + diaChi)}");
        }
        sb.Append("\n\n👉 Nhắn SỐ của trạm (VD 1), nhắn 0 để hủy.");
        if (linkWeb != null) sb.Append("\nKhông thấy trạm của bạn? Gửi phiếu tại: " + linkWeb);
        return sb.ToString();
    }

    /// <summary>Ảnh màn hình trụ không ghi tên trạm → tài xế nhắn số thứ tự trạm vừa sạc.</summary>
    public static string DriverStationChoices(IReadOnlyList<StationCandidate> stations, bool conNua)
    {
        var sb = new StringBuilder("🚕 Đã nhận ảnh. Bạn vừa sạc ở trạm nào?\n");
        for (var i = 0; i < stations.Count; i++) sb.Append($"\n{i + 1}. {stations[i].TenTram}");
        sb.Append("\n\n👉 Nhắn SỐ của trạm (VD 1), nhắn 0 để hủy.");
        if (conNua) sb.Append("\nKhông thấy trạm của bạn? Quét mã QR tích điểm tại trạm để gửi ảnh.");
        return sb.ToString();
    }

    public static string ReceiptSummary(ReceiptData r)
    {
        var sb = new StringBuilder("🔎 Đã đọc ảnh:");
        if (r.BatDau != null) sb.Append($"\n• Ngày {r.BatDau:dd/MM/yyyy}, cắm {r.BatDau:HH:mm}{(r.KetThuc != null ? $", rút {r.KetThuc:HH:mm}" : "")}");
        if (r.Kwh != null) sb.Append($"\n• {r.Kwh:0.##} kWh");
        if (!string.IsNullOrWhiteSpace(r.DiaChi)) sb.Append($"\n• {r.DiaChi}");
        sb.Append("\nĐiểm sẽ tính theo giờ sạc và cấu hình của trạm, sau khi đối soát phiên.");
        return sb.ToString();
    }

    /// <summary>Gom nhiều thông báo đang chờ của cùng một người thành 1 tin.</summary>
    public static string Digest(IReadOnlyList<string> items)
    {
        if (items.Count == 1) return Truncate(items[0]);
        var sb = new StringBuilder($"🔔 Bạn có {items.Count} thông báo mới:\n");
        foreach (var i in items) sb.AppendLine("\n" + i);
        return Truncate(sb.ToString().TrimEnd());
    }

    public static string Credited(int diem, string maPhien, string tenTram, string taiKhoan) =>
        $"✅ Đã cộng {diem:N0} điểm cho phiên sạc …{maPhien[^6..]} tại {tenTram}.\n{taiKhoan}";

    public static string Balance(string tenChuDauTu, int soDu) => $"💰 Số dư {tenChuDauTu}: {soDu:N0} điểm.";

    public static string Rejected(string maPhien, string tenTram, string? lyDo, string taiKhoan) =>
        $"❌ Phiếu phiên sạc …{maPhien[^6..]} tại {tenTram} không được cộng điểm.\n{taiKhoan}{(string.IsNullOrWhiteSpace(lyDo) ? "" : "\nLý do: " + lyDo)}";

    public static string NotFound(string maPhien, string tenTram, string taiKhoan) =>
        $"⚠️ Chưa tìm thấy phiên sạc …{maPhien[^6..]} trong dữ liệu của {tenTram}. Nhân viên trạm sẽ kiểm tra; nếu cần bạn hãy liên hệ trạm kèm ảnh phiếu.\n{taiKhoan}";

    public static string ExpiringCode(string ma, string tenQua, DateTime hetHan) =>
        $"⏰ Mã {RedemptionCode.Display(ma)} ({tenQua}) hết hạn ngày {hetHan:dd/MM/yyyy}. Nhớ dùng trước hạn nhé — quá hạn điểm sẽ được hoàn lại.";

    public static string ToReview(string maPhien, string tenTram, string? vanDe) =>
        $"📝 Phiếu …{maPhien[^6..]} tại {tenTram} cần xem lại{(string.IsNullOrWhiteSpace(vanDe) ? "" : ": " + vanDe)}";

    /// <summary>Nhắc chủ đầu tư gia hạn gói (ngắn, link cuối tin).</summary>
    public static string RenewalReminder(string tenChuDauTu, TenantAccess a, string link)
    {
        var icon = a.TrangThai is TenantLifecycle.ChiXem or TenantLifecycle.TamNgung ? "⛔" : a.TrangThai == TenantLifecycle.AnHan ? "⚠️" : "🔔";
        var action = a.TrangThai == TenantLifecycle.DungThu ? "Chọn gói để tiếp tục dùng" : "Gia hạn";
        return Truncate($"{icon} {tenChuDauTu}: {SubscriptionRules.Describe(a)}\n{action} (quét mã QR chuyển khoản, kích hoạt ngay khi nhận tiền): {link}");
    }

    public static string PaymentConfirmed(string maHoaDon, decimal soTien, string tenGoi, DateTime hetHan) =>
        $"✅ Đã nhận {soTien:N0} đ cho hóa đơn {maHoaDon}. Gói {tenGoi} dùng đến hết {hetHan:dd/MM/yyyy}. Cảm ơn bạn!";

    public static string PaymentPartial(string maHoaDon, decimal soTien, decimal conThieu, string link) =>
        $"💳 Đã nhận {soTien:N0} đ cho hóa đơn {maHoaDon}, còn thiếu {conThieu:N0} đ. Chuyển nốt để kích hoạt gói: {link}";

    public static string ImportReminder(string tenChuDauTu, DateTime ngay, string link) =>
        $"📊 {tenChuDauTu}: chưa có dữ liệu phiên sạc ngày {ngay:dd/MM/yyyy}. Gửi thẳng file Excel (.xlsx) vào đây hoặc nhập trên web: {link}";

    public static string ExcelImportResult(ExcelImportSummary s)
    {
        var sb = new StringBuilder($"📊 Đã nhập file {s.TenFile}:\n");
        sb.AppendLine($"• Phiên mới: {s.SoMoi:N0} ({s.TongKwhMoi:0.##} kWh)");
        if (s.TuNgay != null && s.DenNgay != null)
        {
            var khoang = s.TuNgay.Value.Date == s.DenNgay.Value.Date
                ? $"{s.TuNgay:dd/MM/yyyy}"
                : $"{s.TuNgay:dd/MM} – {s.DenNgay:dd/MM/yyyy}";
            sb.AppendLine($"• Ngày dữ liệu: {khoang}");
        }
        if (s.SoTrung > 0) sb.AppendLine($"• Đã có sẵn (bỏ qua): {s.SoTrung:N0}");
        if (s.SoLoi > 0) sb.AppendLine($"• Dòng lỗi / bỏ qua: {s.SoLoi:N0}");

        if (s.DoiSoatXacNhan > 0 || s.DoiSoatCanXemLai > 0 || s.DoiSoatKhongTimThay > 0)
        {
            sb.AppendLine();
            if (s.DoiSoatXacNhan > 0)
                sb.AppendLine($"✅ Đối soát xong: {s.DoiSoatXacNhan:N0} phiếu (+{s.DoiSoatDiemCong:N0} điểm cho khách).");
            if (s.DoiSoatCanXemLai > 0)
                sb.AppendLine($"📝 Cần xem lại: {s.DoiSoatCanXemLai:N0} phiếu.");
            if (s.DoiSoatKhongTimThay > 0)
                sb.AppendLine($"⚠️ Không tìm thấy phiên: {s.DoiSoatKhongTimThay:N0} phiếu.");
        }

        if (s.TramChuaKhaiBao.Count > 0)
        {
            var list = string.Join(", ", s.TramChuaKhaiBao.Take(3).Select(x => $"{x.Key} ({x.Value} phiên)"));
            sb.AppendLine($"⚠️ Mã trạm chưa khai báo: {list}. Vào mục Trạm sạc thêm rồi gửi lại file.");
        }
        else if (s.SoLoi > 0 && !string.IsNullOrWhiteSpace(s.LoiDauTien))
        {
            sb.AppendLine($"⚠️ {s.LoiDauTien}");
        }

        if (!string.IsNullOrWhiteSpace(s.LinkChiTiet))
            sb.Append($"Chi tiết: {s.LinkChiTiet}");
        return Truncate(sb.ToString().TrimEnd());
    }

    public static string Report(DailyReport r)
    {
        var sb = new StringBuilder($"📊 Báo cáo ngày {r.Ngay:dd/MM/yyyy} — {r.TenChuDauTu}\n");
        if (r.PhienSacTrongNgay > 0)
        {
            var rev = r.DoanhThuSacTrongNgay > 0 ? $", {r.DoanhThuSacTrongNgay:N0} đ" : "";
            sb.AppendLine($"• Sạc điện trong ngày: {r.PhienSacTrongNgay:N0} phiên, {r.KwhTrongNgay:N1} kWh{rev}");
            if (r.TheoTram.Count > 1)
            {
                foreach (var st in r.TheoTram.Take(5))
                {
                    var stRev = st.DoanhThu > 0 ? $", {st.DoanhThu:N0} đ" : "";
                    sb.AppendLine($"  - {st.TenTram}: {st.SoPhien:N0} phiên, {st.Kwh:N1} kWh{stRev}");
                }
                if (r.TheoTram.Count > 5)
                    sb.AppendLine($"  - … và {r.TheoTram.Count - 5:N0} trạm khác");
            }
        }
        sb.AppendLine($"• Phiếu khách gửi: {r.PhieuGui:N0}");
        sb.AppendLine($"• Phiếu được cộng điểm: {r.PhieuCongDiem:N0} ({r.DiemDaCong:N0} điểm)");
        sb.AppendLine($"• Đang chờ đối soát: {r.ChoDoiSoat:N0}");
        sb.AppendLine($"• Cần xem lại: {r.CanXemLai:N0}");
        sb.AppendLine($"• Mã khuyến mãi đã dùng: {r.MaDaDung:N0}");
        sb.AppendLine($"• Khách lần đầu tích điểm: {r.KhachLanDauTichDiem:N0}");
        sb.AppendLine($"• Khách cũ quay lại tích điểm: {r.KhachCuQuayLai:N0}");
        sb.AppendLine("• Điểm đổi/dùng trong ngày:");
        sb.AppendLine($"  - Đổi quà, mã dịch vụ: {r.DiemDoiQua:N0}");
        sb.AppendLine($"  - Thanh toán POS: {r.DiemDungPos:N0}");
        sb.AppendLine($"  - Rửa xe: {r.DiemDungRuaXe:N0}");
        sb.AppendLine("(Khách tính theo phiếu được cộng điểm trong ngày.)");
        if (r.NgayDuLieuMoiNhat != null)
            sb.Append($"• Dữ liệu Excel mới nhất: ngày {r.NgayDuLieuMoiNhat:dd/MM}, {r.PhienNgayMoiNhat:N0} phiên, {r.KwhNgayMoiNhat:N1} kWh");
        else
            sb.Append("• Chưa nhập dữ liệu Excel.");
        return Truncate(sb.ToString().TrimEnd());
    }
}
