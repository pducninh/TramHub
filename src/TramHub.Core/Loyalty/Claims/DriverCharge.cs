using System.Globalization;
using System.Text.Json;
using TramHub.Core.Shared;

namespace TramHub.Core.Loyalty;

public enum DriverChargeStatus
{
    /// <summary>Chờ Excel có dữ liệu của thời điểm gửi.</summary>
    ChoDoiSoat = 0,
    /// <summary>Có vài phiên gần giống hoặc số kWh chưa chắc → nhân viên chọn.</summary>
    CanChon = 1,
    /// <summary>Đã rõ phiên, chờ hết hạn gửi phiếu của khách có ứng dụng rồi mới cộng điểm.</summary>
    ChoCongDiem = 2,
    DaCongDiem = 3,
    KhongThay = 4,
    /// <summary>Phiên đã được tích điểm bằng ảnh ứng dụng VinFast (bằng chứng mạnh hơn).</summary>
    NhuongUngDung = 5,
    TuChoi = 6,
}

public static class DriverChargeStatusText
{
    public static string Label(DriverChargeStatus s) => s switch
    {
        DriverChargeStatus.ChoDoiSoat => "Chờ đối soát",
        DriverChargeStatus.CanChon => "Cần chọn phiên",
        DriverChargeStatus.ChoCongDiem => "Chờ cộng điểm",
        DriverChargeStatus.DaCongDiem => "Đã cộng điểm",
        DriverChargeStatus.KhongThay => "Không thấy phiên",
        DriverChargeStatus.NhuongUngDung => "Khách khác đã tích",
        DriverChargeStatus.TuChoi => "Từ chối",
        _ => s.ToString(),
    };

    public static string Badge(DriverChargeStatus s) => s switch
    {
        DriverChargeStatus.CanChon => "bg-warning text-dark",
        DriverChargeStatus.ChoCongDiem or DriverChargeStatus.ChoDoiSoat => "bg-info",
        DriverChargeStatus.DaCongDiem => "bg-success",
        DriverChargeStatus.TuChoi => "bg-danger",
        _ => "bg-secondary",
    };
}

/// <summary>
/// Phiếu của tài xế xe dịch vụ (VD Xanh SM): ảnh màn hình trụ, hoặc ảnh "Lịch sử sạc" trong ứng dụng (mục Sạc xe - GSM không có mã dịch vụ).
/// Hệ thống dò phiên trong Excel; khi cộng điểm mới tạo <see cref="PointClaim"/> với mã phiên thật.
/// </summary>
public class DriverCharge : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public int CustomerId { get; set; }
    public DateTime GuiLuc { get; set; }

    public string AnhPath { get; set; } = string.Empty;
    public string AnhSha256 { get; set; } = string.Empty;
    public string? AiNhaCungCap { get; set; }
    public string? AiModel { get; set; }

    /// <summary>Số kWh AI đọc trên màn hình trụ (null = không đọc được).</summary>
    public decimal? KwhAi { get; set; }

    /// <summary>Số kWh dùng để dò phiên, 0 = chưa đọc được. KHÔNG dùng để tính điểm.</summary>
    public decimal Kwh { get; set; }

    /// <summary>Giờ cắm sạc trên ảnh "Lịch sử sạc" (chính xác đến phút). null = ảnh màn hình trụ, dò theo lúc gửi.</summary>
    public DateTime? AnhBatDau { get; set; }

    /// <summary>Mã dịch vụ trên ảnh "Lịch sử sạc", nếu ứng dụng có ghi.</summary>
    public string? AnhMaPhien { get; set; }

    /// <summary>Số phút sạc AI đọc trên màn hình trụ ("0h34min" = 34); chỉ dùng khi nhiều phiên trùng số kWh.</summary>
    public int? PhutSac { get; set; }

    /// <summary>AI không đọc được số kWh → không tự nhận phiên, nhân viên xem ảnh và chọn.</summary>
    public bool CanKiemTra { get; set; }

    public DriverChargeStatus TrangThai { get; set; }

    /// <summary>Phiên đã nhận; chỉ có khi chờ cộng / đã cộng điểm. Mỗi phiên tối đa một phiếu.</summary>
    public long? SessionId { get; set; }
    public int? DiemCong { get; set; }
    public string? GhiChu { get; set; }
    public DateTime? NgayXuLy { get; set; }
    public string? NguoiXuLyId { get; set; }
    public string? NguoiXuLyTen { get; set; }

    public Customer? Customer { get; set; }
    public Station? Station { get; set; }
    public ChargingSession? Session { get; set; }
}

public sealed record DriverSession(long Id, string MaPhien, DateTime BatDau, DateTime? Dung, DateTime? KetThuc, decimal Kwh, bool ThieuKwh)
{
    public double? Phut => (Dung ?? KetThuc) is { } d ? (d - BatDau).TotalMinutes : null;
}

/// <param name="Status">Trạng thái mới; <see cref="DriverChargeStatus.ChoDoiSoat"/> = chưa đủ dữ liệu, chờ tiếp.</param>
public sealed record DriverMatch(DriverChargeStatus Status, DriverSession? Session = null);

/// <summary>Quy tắc dò phiên cho ảnh màn hình trụ. Excel vẫn là nguồn sự thật: điểm tính theo kWh Excel.</summary>
public static class DriverChargeRules
{
    /// <summary>Lệch tối đa để tự nhận phiên (số trên trụ thường làm tròn).</summary>
    public const decimal LechTuNhan = 0.3m;
    /// <summary>Lệch tối đa để còn gợi ý cho nhân viên chọn.</summary>
    public const decimal LechGoiY = 3m;
    /// <summary>Lệch thời gian sạc tối đa khi phân biệt các phiên trùng số kWh (trụ tính từ lúc có điện, Excel từ lúc bắt đầu phiên).</summary>
    public const int LechPhut = 3;
    public const decimal KwhToiDa = 300m;
    public const int ToiDaMoiNgay = 5;
    public const int NgayTimLai = 14;

    /// <summary>Ảnh "Lịch sử sạc": phiên bắt đầu lệch giờ trên ảnh tối đa chừng này thì còn gợi ý cho nhân viên.</summary>
    public static readonly TimeSpan LechGioGoiY = TimeSpan.FromMinutes(30);

    /// <summary>Nhận ảnh chụp sớm hơn lúc dừng sạc một chút (đồng hồ trụ và máy chủ lệch nhau).</summary>
    public static readonly TimeSpan SomToiDa = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan MuonToiDa = TimeSpan.FromMinutes(30);

    /// <summary>Thời điểm gửi có thuộc lúc phiên vừa sạc xong (đến 30 phút sau khi rút sạc).</summary>
    public static bool InWindow(DateTime guiLuc, DriverSession s)
    {
        var dung = s.Dung ?? s.KetThuc;
        var rut = s.KetThuc ?? s.Dung;
        return dung is { } d && rut is { } r && guiLuc >= s.BatDau && guiLuc >= d - SomToiDa && guiLuc <= r + MuonToiDa;
    }

    /// <summary>Các phiên gợi ý cho nhân viên, gần số kWh nhất đứng trước; chưa đọc được số kWh thì gần lúc gửi ảnh nhất.</summary>
    /// <param name="anhBatDau">Giờ cắm sạc trên ảnh "Lịch sử sạc"; có thì tìm quanh giờ này thay vì quanh lúc gửi.</param>
    public static List<DriverSession> Candidates(DateTime guiLuc, decimal kwh, IEnumerable<DriverSession> sessions, DateTime? anhBatDau = null) =>
        anhBatDau is { } bd
        ? sessions.Where(s => (s.BatDau - bd).Duration() <= LechGioGoiY).OrderBy(s => (s.BatDau - bd).Duration()).ThenBy(s => Math.Abs(s.Kwh - kwh)).ToList()
        : sessions.Where(s => InWindow(guiLuc, s)).OrderBy(s => s.ThieuKwh)
            .ThenBy(s => kwh > 0 ? Math.Abs(s.Kwh - kwh) : (decimal)Math.Abs((guiLuc - (s.Dung ?? s.KetThuc)!.Value).TotalMinutes)).ToList();

    /// <param name="phut">Số phút sạc trên màn hình trụ (nếu đọc được).</param>
    /// <param name="excelDen">Giờ bắt đầu của phiên mới nhất trong Excel của trạm.</param>
    /// <param name="daTichBangUngDung">Mã phiên đã có phiếu tích điểm.</param>
    /// <param name="taiXeKhacNhan">Id phiên phiếu tài xế khác đã nhận.</param>
    public static DriverMatch Match(DateTime guiLuc, decimal kwh, int? phut, bool canKiemTra, IEnumerable<DriverSession> sessions, DateTime? excelDen,
        IReadOnlySet<string> daTichBangUngDung, IReadOnlySet<long> taiXeKhacNhan, DateTime? anhBatDau = null, string? anhMaPhien = null)
    {
        // Ảnh "Lịch sử sạc": giờ cắm + số kWh (+ mã nếu có) khớp đúng một phiên thì nhận ngay, không cần chờ Excel mới hơn lúc gửi.
        if (anhBatDau is { } bd)
        {
            var quanh = Candidates(guiLuc, kwh, sessions, bd);
            bool Khop(DriverSession s) => !s.ThieuKwh && Math.Abs(s.Kwh - kwh) <= LechTuNhan && (s.BatDau - bd).Duration() <= ClaimRules.TimeTolerance
                && (anhMaPhien == null || s.MaPhien == anhMaPhien);
            var khop = quanh.Where(Khop).ToList();
            if (khop.Count == 1 && daTichBangUngDung.Contains(khop[0].MaPhien)) return new(DriverChargeStatus.NhuongUngDung);
            if (khop.Count == 1 && !canKiemTra && !taiXeKhacNhan.Contains(khop[0].Id)) return new(DriverChargeStatus.ChoCongDiem, khop[0]);
            if (khop.Count == 0 && (excelDen is not { } moi || moi <= guiLuc)) return new(DriverChargeStatus.ChoDoiSoat);
            if (quanh.Any(s => !daTichBangUngDung.Contains(s.MaPhien) && (canKiemTra || s.ThieuKwh || Math.Abs(s.Kwh - kwh) <= LechGoiY)))
                return new(DriverChargeStatus.CanChon);
            return new(excelDen > guiLuc.AddDays(1) ? DriverChargeStatus.KhongThay : DriverChargeStatus.ChoDoiSoat);
        }

        // Excel xuất trước lúc gửi thì phiên của tài xế có thể chưa có trong tệp: không kết luận vội.
        if (excelDen is not { } den || den <= guiLuc) return new(DriverChargeStatus.ChoDoiSoat);

        var all = Candidates(guiLuc, kwh, sessions);
        bool Exact(DriverSession s) => !s.ThieuKwh && Math.Abs(s.Kwh - kwh) <= LechTuNhan;
        var free = all.Where(s => !daTichBangUngDung.Contains(s.MaPhien)).ToList();
        var exact = free.Where(Exact).ToList();
        if (exact.Count > 1 && phut is { } m && exact.Where(s => s.Phut is { } p && Math.Abs(p - m) <= LechPhut).ToList() is { Count: 1 } cungPhut)
            exact = cungPhut;
        if (exact.Count == 1 && !canKiemTra && !taiXeKhacNhan.Contains(exact[0].Id))
            return new(DriverChargeStatus.ChoCongDiem, exact[0]);
        if (free.Any(s => canKiemTra || s.ThieuKwh || Math.Abs(s.Kwh - kwh) <= LechGoiY))
            return new(DriverChargeStatus.CanChon);
        if (all.Any(Exact)) return new(DriverChargeStatus.NhuongUngDung);
        return new(den > guiLuc.AddDays(1) ? DriverChargeStatus.KhongThay : DriverChargeStatus.ChoDoiSoat);
    }

    /// <summary>Cộng điểm từ lúc này: khách có ảnh ứng dụng đã hết hạn gửi phiếu cho phiên đó.</summary>
    public static DateTime CongDiemTu(string maPhien, DateTime batDau)
    {
        var theoMa = SessionIdDecoder.DecodeStartLocal(maPhien) ?? batDau;
        return (theoMa > batDau ? theoMa : batDau).AddDays(ClaimRules.HanGuiNgay).AddMinutes(10);
    }

    /// <summary>Ảnh có đúng mã dịch vụ của phiên thì cộng ngay như phiếu thường; còn lại chờ hết hạn gửi phiếu.</summary>
    public static DateTime CongDiemTu(DriverCharge p, string maPhien, DateTime batDau) =>
        p.AnhMaPhien == maPhien ? batDau : CongDiemTu(maPhien, batDau);

    /// <summary>Lý do từ chối ảnh "Lịch sử sạc" ngay khi gửi (khách chụp lại được), null = nhận.</summary>
    public static string? CheckHistory(ChargerScreen s, DateTime now)
    {
        if (s.DangSac) return "Lượt sạc trên ảnh chưa xong. Đợi sạc xong rồi chụp lại.";
        if (s.BatDau is not { } bd || s.Kwh == null) return "Ảnh chưa rõ ngày, giờ cắm sạc hoặc số điện đã sạc. Chụp lại trọn màn hình chi tiết lượt sạc.";
        if (bd > now.AddMinutes(5)) return "Ngày giờ trên ảnh không hợp lệ. Vui lòng chụp lại.";
        return now - bd > TimeSpan.FromDays(ClaimRules.HanGuiNgay) ? $"Lượt sạc ngày {bd:dd/MM/yyyy} đã quá {ClaimRules.HanGuiNgay} ngày, không còn nhận tích điểm." : null;
    }

    /// <summary>Phiếu máy không đọc được, nhân viên được nhập giờ cắm và số kWh theo ảnh.</summary>
    public static bool NhapGioDuoc(DriverCharge p) =>
        p.CanKiemTra && p.AnhBatDau == null && p.TrangThai is DriverChargeStatus.CanChon or DriverChargeStatus.KhongThay;

    public static bool IsOpen(DriverChargeStatus s) =>
        s is DriverChargeStatus.ChoDoiSoat or DriverChargeStatus.CanChon or DriverChargeStatus.ChoCongDiem or DriverChargeStatus.KhongThay;
}

/// <summary>Nội dung AI đọc trên ảnh của tài xế: màn hình trụ / màn hình phiên đang chạy, hoặc "Lịch sử sạc" trong ứng dụng.</summary>
/// <param name="LaManHinh">Một trong các loại ảnh nhận được; false = ảnh khác.</param>
/// <param name="DangSac">Màn hình ghi rõ còn đang sạc: số kWh chưa phải số cuối.</param>
public sealed record ChargerScreen(bool LaManHinh, bool DangSac, decimal? Kwh, int? Phut)
{
    /// <summary>Màn hình chi tiết một lượt trong "Lịch sử sạc" (có ngày giờ; bản Sạc xe - GSM không có mã dịch vụ).</summary>
    public bool LaLichSu { get; init; }
    public DateTime? BatDau { get; init; }
    public string? DiaChi { get; init; }
    public string? MaPhien { get; init; }
}

/// <summary>Câu lệnh AI đọc ảnh của tài xế (màn hình trụ hoặc lịch sử sạc trong ứng dụng).</summary>
public static class ChargerScreenPrompt
{
    public const string Instruction =
        "Đây là ảnh tài xế xe điện gửi để chứng minh một lượt sạc. Ảnh thuộc một trong các loại sau:\n" +
        "(A) màn hình TRỤ SẠC, màn hình sạc trên xe, hoặc màn hình ứng dụng đang theo dõi lượt sạc (có \"Thời gian sạc\", \"Năng lượng tiêu thụ\");\n" +
        "(B) ứng dụng VinFast, mục \"Lịch sử sạc\", CHI TIẾT MỘT lượt sạc (có \"Cắm sạc từ\", \"Số điện đã sạc\", \"Địa chỉ\").\n" +
        "Trả về JSON theo lược đồ. Quy tắc:\n" +
        "- la_man_hinh_sac: true nếu là loại A. la_lich_su_sac: true nếu là loại B. Danh sách nhiều lượt sạc, hóa đơn, ảnh khác: cả hai đều false.\n" +
        "- da_xong: true nếu ghi đã xong (VD \"Hoàn thành sạc\", \"Đã sạc xong\", \"Đã dừng sạc\"), false nếu còn đang sạc, null nếu không rõ.\n" +
        "- so_kwh: ĐIỆN NĂNG đã sạc, đơn vị kWh. KHÔNG lấy công suất (kW), phần trăm pin (%), điện áp (V), dòng điện (A), đơn giá hay số tiền. " +
        "Riêng loại B lấy số ở dòng \"Số điện đã sạc\", kể cả khi ứng dụng ghi đơn vị là KW. " +
        "Dấu chấm hoặc dấu phẩy trong số kWh đều là dấu thập phân: \"18.422kWh\" là 18.422 (mười tám phẩy bốn), không phải mười tám nghìn.\n" +
        "- so_phut: thời gian đã sạc đổi ra phút, VD \"0h34min\" là 34, \"01:05:20\" là 65. KHÔNG lấy số giây đếm ngược trên nút bấm. Loại B để null.\n" +
        "- Chỉ loại B: ngay là ngày của lượt sạc dạng dd/MM/yyyy (\"12 tháng 10, 2021\" là 12/10/2021); gio_cam, gio_rut là giờ ở dòng \"Cắm sạc từ\" dạng HH:mm " +
        "(không lấy giờ ở dòng phí sạc); dia_chi là toàn bộ dòng \"Địa chỉ\"; ma_dich_vu là chuỗi ở dòng \"Mã dịch vụ\", không có dòng này thì null.\n" +
        "Không nhìn rõ thì để null, tuyệt đối không đoán.";

    public const string Schema = """
    {
      "type": "object",
      "properties": {
        "la_man_hinh_sac": { "type": "boolean" },
        "la_lich_su_sac": { "type": "boolean" },
        "da_xong": { "type": ["boolean", "null"] },
        "so_kwh": { "type": ["number", "null"] },
        "so_phut": { "type": ["integer", "null"] },
        "ngay": { "type": ["string", "null"] },
        "gio_cam": { "type": ["string", "null"] },
        "gio_rut": { "type": ["string", "null"] },
        "dia_chi": { "type": ["string", "null"] },
        "ma_dich_vu": { "type": ["string", "null"] }
      },
      "required": ["la_man_hinh_sac", "la_lich_su_sac", "da_xong", "so_kwh", "so_phut", "ngay", "gio_cam", "gio_rut", "dia_chi", "ma_dich_vu"],
      "additionalProperties": false
    }
    """;

    public static readonly AiVisionTask AiTask = new("anh_tai_xe", Instruction, Schema,
        ["la_man_hinh_sac", "la_lich_su_sac", "da_xong", "so_kwh", "so_phut", "ngay", "gio_cam", "gio_rut", "dia_chi", "ma_dich_vu"]);

    /// <summary>Số kWh trên trụ: chỉ có một dấu chấm / phẩy thì đó là dấu thập phân ("18.422" = 18,422), khác số tiền kiểu Việt Nam.</summary>
    public static decimal? ParseKwh(string? s)
    {
        var t = new string((s ?? "").Where(c => char.IsAsciiDigit(c) || c is '.' or ',').ToArray()).Replace(',', '.');
        return decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    public static ChargerScreen? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        var from = json.IndexOf('{');
        var to = json.LastIndexOf('}');
        if (from < 0 || to <= from) return null;
        try
        {
            using var doc = JsonDocument.Parse(json[from..(to + 1)]);
            var r = doc.RootElement;
            if (!r.TryGetProperty("la_man_hinh_sac", out var v) || v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
            var lichSu = r.TryGetProperty("la_lich_su_sac", out var l) && l.ValueKind == JsonValueKind.True;
            var dangSac = r.TryGetProperty("da_xong", out var x) && x.ValueKind == JsonValueKind.False;
            decimal? kwh = null;
            if (r.TryGetProperty("so_kwh", out var k))
                kwh = k.ValueKind == JsonValueKind.Number && k.TryGetDecimal(out var so) ? so : k.ValueKind == JsonValueKind.String ? ParseKwh(k.GetString()) : null;
            int? phut = r.TryGetProperty("so_phut", out var m) && m.ValueKind == JsonValueKind.Number && m.TryGetDouble(out var p) && p is > 0 and < 2880 ? (int)Math.Round(p) : null;
            // Số vô lý (VD AI hiểu 18.422 thành mười tám nghìn) coi như chưa đọc được, không tự sửa.
            kwh = kwh is > 0 and <= DriverChargeRules.KwhToiDa ? kwh : null;
            if (!lichSu) return new(v.GetBoolean(), dangSac, kwh, phut);

            var ngay = ReceiptJson.ParseDate(ReceiptJson.Str(r, "ngay"));
            var cam = ReceiptJson.Combine(ngay, ReceiptJson.Str(r, "gio_cam"));
            var rut = ReceiptJson.Combine(ngay, ReceiptJson.Str(r, "gio_rut"));
            if (rut < cam) rut = rut.Value.AddDays(1);   // sạc qua nửa đêm
            return new(true, dangSac, kwh, rut is { } b && cam is { } a && b > a ? (int)(b - a).TotalMinutes : null)
            {
                LaLichSu = true, BatDau = cam, DiaChi = ReceiptJson.Str(r, "dia_chi"), MaPhien = SessionIdDecoder.Normalize(ReceiptJson.Str(r, "ma_dich_vu")),
            };
        }
        catch (JsonException) { return null; }
    }
}
