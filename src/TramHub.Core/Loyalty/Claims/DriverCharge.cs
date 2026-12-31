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
/// Phiếu của tài xế xe dịch vụ KHÔNG có ứng dụng VinFast (VD Xanh SM): ảnh màn hình trụ, không có mã phiên.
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
    public static List<DriverSession> Candidates(DateTime guiLuc, decimal kwh, IEnumerable<DriverSession> sessions) =>
        sessions.Where(s => InWindow(guiLuc, s)).OrderBy(s => s.ThieuKwh)
            .ThenBy(s => kwh > 0 ? Math.Abs(s.Kwh - kwh) : (decimal)Math.Abs((guiLuc - (s.Dung ?? s.KetThuc)!.Value).TotalMinutes)).ToList();

    /// <param name="phut">Số phút sạc trên màn hình trụ (nếu đọc được).</param>
    /// <param name="excelDen">Giờ bắt đầu của phiên mới nhất trong Excel của trạm.</param>
    /// <param name="daTichBangUngDung">Mã phiên đã có phiếu tích điểm.</param>
    /// <param name="taiXeKhacNhan">Id phiên phiếu tài xế khác đã nhận.</param>
    public static DriverMatch Match(DateTime guiLuc, decimal kwh, int? phut, bool canKiemTra, IEnumerable<DriverSession> sessions, DateTime? excelDen,
        IReadOnlySet<string> daTichBangUngDung, IReadOnlySet<long> taiXeKhacNhan)
    {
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

    public static bool IsOpen(DriverChargeStatus s) =>
        s is DriverChargeStatus.ChoDoiSoat or DriverChargeStatus.CanChon or DriverChargeStatus.ChoCongDiem or DriverChargeStatus.KhongThay;
}

/// <param name="DangSac">Màn hình ghi rõ còn đang sạc: số kWh chưa phải số cuối.</param>
public sealed record ChargerScreen(bool LaManHinh, bool DangSac, decimal? Kwh, int? Phut);

/// <summary>Câu lệnh AI đọc ảnh màn hình trụ sạc.</summary>
public static class ChargerScreenPrompt
{
    public const string Instruction =
        "Đây là ảnh chụp màn hình của TRỤ SẠC xe điện (hoặc màn hình sạc trên xe) khi vừa sạc xong. Trả về JSON theo lược đồ. Quy tắc:\n" +
        "- la_man_hinh_sac: true nếu ảnh chụp màn hình trụ sạc hoặc màn hình sạc trên xe, false nếu không phải.\n" +
        "- da_xong: true nếu màn hình báo đã sạc xong (VD \"Hoàn thành sạc\"), false nếu còn đang sạc, null nếu không rõ.\n" +
        "- so_kwh: ĐIỆN NĂNG đã sạc của phiên, đơn vị kWh. KHÔNG lấy công suất (kW), phần trăm pin (%), điện áp (V), dòng điện (A), " +
        "đơn giá hay số tiền. Trên trụ, dấu chấm hoặc dấu phẩy trong số kWh đều là dấu thập phân: \"18.422kWh\" là 18.422 (mười tám phẩy bốn), không phải mười tám nghìn.\n" +
        "- so_phut: thời gian đã sạc đổi ra phút, VD \"0h34min\" là 34, \"1h05min\" là 65. KHÔNG lấy số giây đếm ngược trên nút bấm.\n" +
        "Không nhìn rõ thì để null, tuyệt đối không đoán.";

    public const string Schema = """
    {
      "type": "object",
      "properties": {
        "la_man_hinh_sac": { "type": "boolean" },
        "da_xong": { "type": ["boolean", "null"] },
        "so_kwh": { "type": ["number", "null"] },
        "so_phut": { "type": ["integer", "null"] }
      },
      "required": ["la_man_hinh_sac", "da_xong", "so_kwh", "so_phut"],
      "additionalProperties": false
    }
    """;

    public static readonly AiVisionTask AiTask = new("man_hinh_tru", Instruction, Schema, ["la_man_hinh_sac", "da_xong", "so_kwh", "so_phut"]);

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
            var dangSac = r.TryGetProperty("da_xong", out var x) && x.ValueKind == JsonValueKind.False;
            decimal? kwh = null;
            if (r.TryGetProperty("so_kwh", out var k))
                kwh = k.ValueKind == JsonValueKind.Number && k.TryGetDecimal(out var so) ? so : k.ValueKind == JsonValueKind.String ? ParseKwh(k.GetString()) : null;
            int? phut = r.TryGetProperty("so_phut", out var m) && m.ValueKind == JsonValueKind.Number && m.TryGetDouble(out var p) && p is > 0 and < 2880 ? (int)Math.Round(p) : null;
            // Số vô lý (VD AI hiểu 18.422 thành mười tám nghìn) coi như chưa đọc được, không tự sửa.
            return new(v.GetBoolean(), dangSac, kwh is > 0 and <= DriverChargeRules.KwhToiDa ? kwh : null, phut);
        }
        catch (JsonException) { return null; }
    }
}
