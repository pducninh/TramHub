using System.Globalization;
using TramHub.Core.Shared;

namespace TramHub.Core.Loyalty;

/// <summary>Tổng sạc trong tháng của một khách (chỉ lượt đã được cộng điểm).</summary>
public sealed record LeaderRow(int CustomerId, string SoDienThoai, string? HoTen, bool DaKichHoat, int SoPhien, decimal Kwh, DateTime LanCuoi);

public sealed record LeaderEntry(int Hang, LeaderRow Khach)
{
    /// <summary>Tên cho khách khác xem — không bao giờ là SĐT đầy đủ.</summary>
    public string TenCongKhai => LeaderboardRules.PublicName(Khach);
}

/// <summary>Vị trí của một khách; <see cref="ConThieuKwh"/> = số kWh cần thêm để bằng người đứng ngay trên (null khi đứng đầu).</summary>
public sealed record LeaderPosition(int Hang, int TongKhach, decimal Kwh, int SoPhien, decimal? ConThieuKwh);

/// <summary>Bảng xếp hạng khách sạc nhiều theo tháng: xếp theo kWh, không theo điểm (điểm khác nhau theo khung giờ, loại trụ, hệ số).</summary>
public static class LeaderboardRules
{
    public const int SoHangHien = 10;
    public const int SoHangZalo = 5;

    /// <summary>Ít khách hơn mức này thì chưa hiện bảng cho khách — quá ít người là dễ đoán ra ai.</summary>
    public const int SoKhachToiThieu = 3;

    public const int GiaiThuongToiDa = 200;

    public static DateTime Thang(DateTime d) => new(d.Year, d.Month, 1);

    /// <summary>"2027-01" → ngày đầu tháng, chỉ nhận trong <paramref name="soThangLui"/> tháng gần nhất; khác → tháng này.</summary>
    public static DateTime ParseThang(string? thang, DateTime homNay, int soThangLui)
    {
        var nay = Thang(homNay);
        return DateTime.TryParseExact(thang, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
               && t <= nay && t >= nay.AddMonths(-soThangLui) ? t : nay;
    }

    /// <summary>Ngày cuối của thời gian tạm tính: khách còn được gửi phiếu muộn cho lượt sạc cuối tháng.</summary>
    public static DateTime TamTinhDen(DateTime thang) => Thang(thang).AddMonths(1).AddDays(ClaimRules.HanGuiNgay);

    public static bool TamTinh(DateTime thang, DateTime homNay) => homNay.Date <= TamTinhDen(thang);

    public static List<LeaderEntry> Rank(IEnumerable<LeaderRow> rows) =>
        rows.Where(r => r.Kwh > 0)
            .OrderByDescending(r => r.Kwh).ThenByDescending(r => r.SoPhien).ThenBy(r => r.LanCuoi).ThenBy(r => r.CustomerId)
            .Select((r, i) => new LeaderEntry(i + 1, r)).ToList();

    public static LeaderPosition? Position(IReadOnlyList<LeaderEntry> bang, int customerId)
    {
        var e = bang.FirstOrDefault(x => x.Khach.CustomerId == customerId);
        return e == null ? null : new LeaderPosition(e.Hang, bang.Count, e.Khach.Kwh, e.Khach.SoPhien,
            e.Hang == 1 ? null : bang[e.Hang - 2].Khach.Kwh - e.Khach.Kwh);
    }

    /// <summary>Khách chưa kích hoạt ví thì chưa từng thấy chỗ ẩn tên → chỉ hiện 3 số cuối.</summary>
    public static string PublicName(LeaderRow r) => ReviewRules.PublicName(r.DaKichHoat ? r.HoTen : null, r.SoDienThoai);

    public static string KwhText(decimal kwh) => kwh.ToString("#,0.#", ProgramTerms.Vn) + " kWh";

    /// <summary>Cách xếp hạng — dùng chung cho trang khách, thể lệ.</summary>
    public static List<string> Rules(LeaderboardMode mode)
    {
        var ds = new List<string>
        {
            "Xếp theo tổng số kWh của các lượt sạc đã được cộng điểm trong tháng, tính theo ngày sạc xong.",
            "Bằng số kWh thì ai sạc nhiều lượt hơn đứng trên.",
            $"Kết quả còn thay đổi đến hết ngày {ClaimRules.HanGuiNgay + 1} tháng sau, vì khách còn được gửi ảnh muộn.",
        };
        if (mode == LeaderboardMode.KhongDoiXe) ds.Add("Không tính tài xế xe dịch vụ thuộc doanh nghiệp đã đăng ký với trạm.");
        ds.Add("Người khác chỉ thấy tên gọi hoặc 3 số cuối điện thoại của bạn. Bạn có thể ẩn mình; khi ẩn thì không được xếp hạng.");
        return ds;
    }
}
