namespace TramHub.Core.Loyalty;

/// <summary>Một khoảng thời gian xe cắm sạc tại trạm (bắt đầu → kết thúc).</summary>
public readonly record struct BusyInterval(DateTime BatDau, DateTime KetThuc, decimal Kwh = 0);

/// <summary>Kết quả thống kê độ đông của trạm trong một kỳ (hiện công khai trên trang trạm).</summary>
public sealed record StationBusyResult
{
    public required int SoNgay { get; init; }
    public required DateTime TuNgay { get; init; }
    public required DateTime DenNgay { get; init; }
    /// <summary>24 cột: số ô tô đang sạc trung bình theo từng giờ trong ngày (0h → 23h).</summary>
    public required double[] TheoGio { get; init; }
    /// <summary>Số ô tô sạc cùng lúc nhiều nhất trong kỳ.</summary>
    public required int CaoDiem { get; init; }
    /// <summary>Số ô tô sạc cùng lúc trung bình trong các giờ có xe.</summary>
    public required double TrungBinh { get; init; }
    /// <summary>Giờ đông xe nhất (0–23), null khi không có phiên nào.</summary>
    public int? GioCaoDiem { get; init; }
    /// <summary>Tỷ lệ lấp đầy theo số cổng sạc (0–100), null khi trạm chưa khai số cổng.</summary>
    public double? TyLeLapDay { get; init; }
    public required int SoPhien { get; init; }
    /// <summary>Số kWh bán trong kỳ (phiên cắt mép kỳ chia theo tỷ lệ thời gian).</summary>
    public double TongKwh { get; init; }
    /// <summary>Lấp đầy theo điện (0–100) = kWh ÷ (tổng công suất × 24 giờ × số ngày); null khi không biết công suất.</summary>
    public double? LapDayTheoDien { get; init; }
    /// <summary>Công suất dùng làm mẫu số là ước tính (số cổng × công suất tối đa) chứ không phải tổng chủ trạm khai.</summary>
    public bool CongSuatUocTinh { get; init; }
}

/// <summary>
/// Thống kê độ đông trạm (giống ứng dụng trạm sạc): biểu đồ số xe theo giờ, cao điểm, trung bình,
/// giờ cao điểm, tỷ lệ lấp đầy. Dữ liệu Excel nhập trễ nên kỳ tính lùi từ NGÀY CÓ DỮ LIỆU MỚI NHẤT.
/// Phân tích giờ trong ngày dùng giờ bắt đầu → kết thúc thật của phiên (không theo SessionDay).
/// </summary>
public static class StationBusyStats
{
    public static readonly int[] Ky = [1, 7, 30];
    /// <summary>Phiên dài bất thường (quên rút súng, lỗi dữ liệu) chỉ tính tối đa 12 giờ.</summary>
    public static readonly TimeSpan PhienToiDa = TimeSpan.FromHours(12);
    /// <summary>Ít phiên quá thì không hiện để tránh số liệu gây hiểu nhầm.</summary>
    public const int SoPhienToiThieu = 3;

    /// <summary>Ngày cuối của kỳ = ngày kết thúc phiên mới nhất.</summary>
    public static DateTime? NgayMoiNhat(IEnumerable<BusyInterval> phien) =>
        phien.Select(p => (DateTime?)p.KetThuc.Date).Max();

    public static StationBusyResult Compute(IReadOnlyCollection<BusyInterval> phien, DateTime denNgay, int soNgay, int? soCong,
        double? congSuatKw = null, bool congSuatUocTinh = false)
    {
        if (soNgay < 1) throw new ArgumentOutOfRangeException(nameof(soNgay));
        var tu = denNgay.Date.AddDays(1 - soNgay);
        var den = denNgay.Date.AddDays(1); // mốc loại trừ

        var phut = new double[24];          // tổng số phút-xe theo giờ trong ngày
        var events = new List<(DateTime T, int D)>();
        var soPhien = 0;
        double kwh = 0;
        foreach (var p in phien)
        {
            var end = p.KetThuc > p.BatDau + PhienToiDa ? p.BatDau + PhienToiDa : p.KetThuc;
            var a = p.BatDau < tu ? tu : p.BatDau;
            var b = end > den ? den : end;
            if (b <= a) continue;
            soPhien++;
            var dai = (end - p.BatDau).TotalMinutes;
            if (dai > 0) kwh += (double)p.Kwh * Math.Min(1, (b - a).TotalMinutes / dai);
            events.Add((a, 1));
            events.Add((b, -1));
            // Rải số phút vào từng giờ.
            var t = a;
            while (t < b)
            {
                var hetGio = t.Date.AddHours(t.Hour + 1);
                var cuoi = hetGio < b ? hetGio : b;
                phut[t.Hour] += (cuoi - t).TotalMinutes;
                t = cuoi;
            }
        }

        var theoGio = phut.Select(m => Math.Round(m / 60.0 / soNgay, 2)).ToArray();

        // Cao điểm: quét sự kiện, kết thúc xử lý trước bắt đầu cùng lúc.
        var dang = 0; var caoDiem = 0;
        foreach (var e in events.OrderBy(e => e.T).ThenBy(e => e.D))
        {
            dang += e.D;
            if (dang > caoDiem) caoDiem = dang;
        }

        var coXe = theoGio.Where(v => v > 0).ToArray();
        var max = theoGio.Max();
        double? lapDay = soCong is > 0
            ? Math.Round(Math.Min(100, phut.Sum() / 60.0 / (soCong.Value * 24.0 * soNgay) * 100), 1)
            : null;

        return new StationBusyResult
        {
            SoNgay = soNgay,
            TuNgay = tu,
            DenNgay = denNgay.Date,
            TheoGio = theoGio,
            CaoDiem = caoDiem,
            TrungBinh = coXe.Length == 0 ? 0 : Math.Round(coXe.Average(), 1),
            GioCaoDiem = max > 0 ? Array.IndexOf(theoGio, max) : null,
            TyLeLapDay = lapDay,
            SoPhien = soPhien,
            TongKwh = Math.Round(kwh, 1),
            LapDayTheoDien = congSuatKw is > 0 ? Math.Round(Math.Min(100, kwh / (congSuatKw.Value * 24.0 * soNgay) * 100), 1) : null,
            CongSuatUocTinh = congSuatKw is > 0 && congSuatUocTinh,
        };
    }

    /// <summary>Tính đủ các kỳ (1 / 7 / 30 ngày); kỳ quá ít phiên bị bỏ.</summary>
    public static IReadOnlyList<StationBusyResult> ComputeAll(IReadOnlyCollection<BusyInterval> phien, int? soCong,
        double? congSuatKw = null, bool congSuatUocTinh = false)
    {
        if (NgayMoiNhat(phien) is not DateTime den) return [];
        return Ky.Select(k => Compute(phien, den, k, soCong, congSuatKw, congSuatUocTinh)).Where(r => r.SoPhien >= SoPhienToiThieu).ToList();
    }
}

/// <summary>Mẫu số công suất cho "lấp đầy theo điện": ưu tiên tổng chủ trạm khai, không có thì số cổng × công suất tối đa (ước tính).</summary>
public static class StationCapacity
{
    public static (double? Kw, bool UocTinh) Of(int? tongCongSuatKw, int? soCong, int? congSuatToiDaKw) =>
        tongCongSuatKw is > 0 ? (tongCongSuatKw.Value, false)
        : soCong is > 0 && congSuatToiDaKw is > 0 ? (soCong.Value * (double)congSuatToiDaKw.Value, true)
        : (null, false);
}
