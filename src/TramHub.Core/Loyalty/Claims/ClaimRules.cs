using TramHub.Core.Shared.Text;

namespace TramHub.Core.Loyalty;

public sealed record StationCandidate(int Id, int TenantId, string TenTram, string? DiaChi, string? TenNhanDien, decimal? DonGiaKwh);

public sealed record SessionFacts(long Id, DateTime BatDau, decimal Kwh, DateTime? KetThuc = null, bool ThieuKwh = false, string? Model = null);

/// <summary>Dữ liệu đầu vào để quyết định một phiếu tích điểm — mọi tra cứu CSDL đã làm trước.</summary>
public sealed record ClaimInput
{
    public required ReceiptData Receipt { get; init; }
    public required DateTime Now { get; init; }
    public bool KhachSuaTay { get; init; }
    public StationCandidate? Station { get; init; }
    public string? StationProblem { get; init; }
    public bool MaPhienDaTichDiem { get; init; }
    public bool AnhDaGui { get; init; }
    public SessionFacts? Session { get; init; }
    public int SoPhieuCuaKhachHomNay { get; init; }
    public bool TrungGioPhieuKhac { get; init; }
    public IReadOnlyList<PointRateRule>? RateRules { get; init; }

    /// <summary>Hệ số điểm doanh nghiệp của tài xế (theo SĐT doanh nghiệp đã đăng ký); 1 = không thưởng.</summary>
    public decimal HeSoDiem { get; init; } = 1m;
}

public sealed class ClaimDecision
{
    public ClaimStatus Status { get; set; }
    public string? MaPhien { get; set; }
    public DateTime? BatDauTheoMa { get; set; }
    public List<string> LyDoTuChoi { get; } = new();
    public List<string> CanXemLai { get; } = new();
    public int DiemDuKien { get; set; }
    public int? DiemCong { get; set; }

    public bool BiTuChoi => Status == ClaimStatus.TuChoi;
    public string? GhiChu => BiTuChoi
        ? string.Join('\n', LyDoTuChoi)
        : CanXemLai.Count > 0 ? string.Join('\n', CanXemLai) : null;
}

/// <summary>
/// Quy tắc chống gian lận khi khách gửi ảnh. Excel là nguồn sự thật: chỉ cộng điểm khi phiên
/// trên ảnh khớp phiên trong Excel; điểm tính theo kWh trong Excel.
/// </summary>
public static class ClaimRules
{
    public static readonly TimeSpan TimeTolerance = TimeSpan.FromMinutes(2);
    public const decimal KwhTolerance = 0.05m;
    public const int HanGuiNgay = 7;
    public const int SoPhieuToiDaMoiNgay = 5;

    public static ClaimDecision Evaluate(ClaimInput x)
    {
        var d = new ClaimDecision();
        var r = x.Receipt;

        if (r.LaPhieuSac == false)
            d.LyDoTuChoi.Add("Ảnh không phải màn hình chi tiết phiên sạc. Vui lòng chụp màn hình \"Lịch sử sạc\" của phiên vừa sạc.");

        var id = SessionIdDecoder.Normalize(r.MaPhien);
        d.MaPhien = id;
        if (id == null)
            d.LyDoTuChoi.Add("Không đọc được \"Mã dịch vụ\" trên ảnh (cần đủ 24 ký tự). Vui lòng chụp rõ toàn bộ màn hình.");

        if (x.Station == null)
            d.LyDoTuChoi.Add(x.StationProblem ?? "Phiên sạc không thuộc trạm tham gia chương trình tích điểm.");

        if (x.MaPhienDaTichDiem) d.LyDoTuChoi.Add("Phiên sạc này đã được gửi tích điểm trước đó.");
        if (x.AnhDaGui) d.LyDoTuChoi.Add("Ảnh này đã được gửi trước đó.");

        if (id != null)
        {
            var start = SessionIdDecoder.DecodeStartLocal(id)!.Value;
            d.BatDauTheoMa = start;
            if (ValidateSessionTime(id, x.Now) is { } timeErr)
                d.LyDoTuChoi.Add(timeErr);

            if (r.BatDau == null)
                d.CanXemLai.Add("Không đọc được giờ cắm sạc trên ảnh.");
            else if ((r.BatDau.Value - start).Duration() > TimeTolerance)
                d.CanXemLai.Add($"Giờ cắm sạc trên ảnh ({r.BatDau:dd/MM/yyyy HH:mm}) không khớp mã phiên ({start:dd/MM/yyyy HH:mm}).");
        }

        if (d.LyDoTuChoi.Count > 0)
        {
            d.Status = ClaimStatus.TuChoi;
            return d;
        }

        if (r.Kwh is not > 0 && x.Session == null)
            d.CanXemLai.Add("Không đọc được số kWh trên ảnh.");

        if (r.Kwh is > 0 && r.TongTien is > 0 && x.Station?.DonGiaKwh is > 0)
        {
            var expected = r.Kwh.Value * x.Station.DonGiaKwh.Value;
            if (Math.Abs(r.TongTien.Value - expected) > Math.Max(expected * 0.01m, 1000m))
                d.CanXemLai.Add($"Số tiền trên ảnh ({r.TongTien:N0} đ) không khớp số kWh × đơn giá ({expected:N0} đ).");
        }

        if (x.KhachSuaTay) d.CanXemLai.Add("Khách đã sửa thông tin AI đọc được.");
        if (x.SoPhieuCuaKhachHomNay >= SoPhieuToiDaMoiNgay)
            d.CanXemLai.Add($"Khách đã gửi {x.SoPhieuCuaKhachHomNay} phiếu trong hôm nay.");
        if (x.TrungGioPhieuKhac) d.CanXemLai.Add("Trùng giờ sạc với một phiếu khác của cùng khách.");

        if (x.Session != null) d.CanXemLai.AddRange(CompareWithSession(r.Kwh, r.BatDau, x.Session));

        var calcStart = x.Session?.BatDau ?? r.BatDau ?? d.BatDauTheoMa;
        var calcEnd = x.Session?.KetThuc ?? r.KetThuc;
        d.DiemDuKien = x.Session != null
            ? PointRules.Calculate(x.Session.Kwh, calcStart, calcEnd, x.RateRules, x.Station?.Id, x.HeSoDiem, x.Session.Model)
            : PointRules.Estimate(r.Kwh ?? 0, calcStart, calcEnd, x.RateRules, x.Station?.Id, x.HeSoDiem);
        if (d.CanXemLai.Count > 0) d.Status = ClaimStatus.CanXemLai;
        else if (x.Session != null)
        {
            d.Status = ClaimStatus.DaXacNhan;
            d.DiemCong = PointRules.Calculate(x.Session.Kwh, x.Session.BatDau, x.Session.KetThuc, x.RateRules, x.Station?.Id, x.HeSoDiem, x.Session.Model);
        }
        else d.Status = ClaimStatus.ChoDoiSoat;
        return d;
    }

    /// <summary>Kiểm tra sớm thời gian từ mã phiên 24 hex (trước khi hỏi SĐT / tạo tài khoản). Trả null nếu hợp lệ.</summary>
    public static string? ValidateSessionTime(string? normalizedId, DateTime now)
    {
        if (normalizedId == null) return null;
        var start = SessionIdDecoder.DecodeStartLocal(normalizedId);
        if (start == null) return null;
        if (start.Value > now.AddMinutes(5))
            return "Thời gian phiên sạc không hợp lệ.";
        if (now - start.Value > TimeSpan.FromDays(HanGuiNgay))
            return $"Phiên sạc ngày {start.Value:dd/MM/yyyy} đã quá {HanGuiNgay} ngày — không còn nhận tích điểm.";
        return null;
    }

    /// <summary>So thông tin trên ảnh với dòng Excel; trả danh sách điểm lệch (rỗng = khớp).</summary>
    public static List<string> CompareWithSession(decimal? anhKwh, DateTime? anhBatDau, SessionFacts s)
    {
        var issues = new List<string>();
        if (s.ThieuKwh)
            issues.Add("Dữ liệu Excel chưa có số kWh; chưa thể xác nhận hoặc cộng điểm cho phiên này.");
        else if (anhKwh is > 0 && Math.Abs(anhKwh.Value - s.Kwh) > KwhTolerance)
            issues.Add($"Số kWh trên ảnh ({anhKwh:0.##}) khác dữ liệu trạm ({s.Kwh:0.##}).");
        if (anhBatDau != null && (anhBatDau.Value - s.BatDau).Duration() > TimeTolerance)
            issues.Add($"Giờ bắt đầu trên ảnh ({anhBatDau:dd/MM HH:mm}) khác dữ liệu trạm ({s.BatDau:dd/MM HH:mm}).");
        return issues;
    }
}

/// <summary>Kết quả tìm trạm của phiếu: đã rõ trạm, có vấn đề, hoặc cần khách chọn trong <see cref="CanChon"/>.</summary>
public sealed class StationResolution
{
    /// <summary>Kênh chung toàn nền tảng: quá số trạm này thì không liệt kê cho khách chọn, mời quét QR tại trạm.</summary>
    public const int SoTramToiDaKenhChung = 15;

    public StationCandidate? Station { get; init; }
    public string? Problem { get; init; }

    /// <summary>Nhiều trạm cùng tên trên ảnh, hoặc không nhận ra trạm → khách chọn một trạm trong danh sách này.</summary>
    public IReadOnlyList<StationCandidate> CanChon { get; init; } = [];

    /// <summary>Danh sách <see cref="CanChon"/> là do không nhận ra trạm (không phải trùng tên) — chọn xong phiếu phải được nhân viên xem lại.</summary>
    public bool KhongNhanRaTram { get; init; }

    /// <summary>Câu giải thích vì sao không nhận ra trạm: ảnh không đọc được địa chỉ, hoặc địa chỉ không khớp trạm nào.</summary>
    public static string LyDoKhongNhanRa(string? diaChi) => string.IsNullOrWhiteSpace(diaChi)
        ? "Không đọc được địa chỉ trạm trên ảnh."
        : $"Địa chỉ trên ảnh (\"{(diaChi.Trim().Length > 120 ? diaChi.Trim()[..119] + "…" : diaChi.Trim())}\") không khớp tên trạm nào đã khai báo.";

    /// <summary>Điểm nhân viên cần xem lại (phiếu vẫn được nhận).</summary>
    public string? CanXemLai { get; init; }
}

/// <summary>Nhận ra trạm từ dòng "Địa chỉ" trên ảnh.</summary>
public static class StationMatcher
{
    private const int MinKeyLength = 8;

    public static List<StationCandidate> Match(string? diaChi, IEnumerable<StationCandidate> stations)
    {
        var key = TextNormalizer.Key(diaChi);
        if (key.Length < MinKeyLength) return new();
        return stations.Where(s => Keys(s).Any(k => key.Contains(k) || (k.Contains(key) && key.Length >= MinKeyLength * 2))).ToList();
    }

    public static bool Matches(string? diaChi, StationCandidate s) => Match(diaChi, new[] { s }).Count == 1;

    /// <summary>
    /// Địa chỉ trên ảnh chỉ rõ trạm KHÁC với trạm ghi trong Excel (dấu hiệu ảnh bị sửa hoặc khai nhầm tên trạm).
    /// Không nhận ra trạm nào (chủ trạm chưa khai tên) thì không coi là mâu thuẫn.
    /// </summary>
    public static bool Conflicts(string? diaChi, int excelStationId, IEnumerable<StationCandidate> stations)
    {
        var matches = Match(diaChi, stations);
        return matches.Count > 0 && matches.All(s => s.Id != excelStationId);
    }

    private static IEnumerable<string> Keys(StationCandidate s)
    {
        var raw = new List<string?> { s.TenTram };
        if (s.TenNhanDien != null) raw.AddRange(s.TenNhanDien.Split('\n'));
        return raw.Select(TextNormalizer.Key).Where(k => k.Length >= MinKeyLength);
    }
}
