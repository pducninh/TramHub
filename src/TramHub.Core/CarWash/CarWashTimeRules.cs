namespace TramHub.Core.CarWash;

/// <summary>Thời gian riêng từng máy (giây). Gói và lượt (chụp lại lúc tạo) cùng mang các cột này.</summary>
public interface ICarWashMachineTimes
{
    /// <summary>false = cách cũ: một tổng thời gian, khách dùng máy nào bao lâu cũng được. true = mỗi máy có phần thời gian riêng.</summary>
    bool TheoTungMay { get; }
    int? GiayXitNuoc { get; }
    int? GiayBotTuyet { get; }
    int? GiayHutBui { get; }
}

/// <summary>
/// Hai cách tính giờ gói rửa: (1) tổng thời gian chung; (2) thời gian riêng từng máy — máy nào hết phần của mình thì tắt,
/// tổng lượt = tổng các máy + thời gian di chuyển giữa các máy (<see cref="ThoiGianChuyenMayGiay"/>), hết tổng cũng tắt hết.
/// </summary>
public static class CarWashTimeRules
{
    /// <summary>Thời gian dự phòng để khách cầm vòi / đổi máy khi gói có từ 2 máy (giây).</summary>
    public const int ThoiGianChuyenMayGiay = 180;

    public const int GiayToiThieu = 10;
    public const int GiayToiDa = 3600;

    /// <summary>Chương trình ESP32 tối thiểu hiểu thời gian riêng từng máy.</summary>
    public static readonly Version FirmwareTheoTungMay = new(1, 4, 0);

    public static int? Of(ICarWashMachineTimes t, CarWashMachines m) => m switch
    {
        CarWashMachines.MayRua => t.GiayXitNuoc,
        CarWashMachines.BotTuyet => t.GiayBotTuyet,
        CarWashMachines.HutBui => t.GiayHutBui,
        _ => null,
    };

    /// <summary>Thời gian riêng của các máy trong <paramref name="mask"/> (chỉ khi gói tính theo từng máy). Rỗng = cách cũ.</summary>
    public static IReadOnlyDictionary<CarWashMachines, int> Limits(ICarWashMachineTimes t, CarWashMachines mask)
    {
        var d = new Dictionary<CarWashMachines, int>();
        if (!t.TheoTungMay) return d;
        foreach (var m in CarWashMachineRules.Split(mask & CarWashMachineRules.KhachChon))
            if (Of(t, m) is int s and > 0) d[m] = s;
        return d;
    }

    /// <summary>Tổng thời lượng lượt khi tính theo từng máy: tổng các máy (+ thời gian chuyển máy nếu từ 2 máy).</summary>
    public static int Tong(ICarWashMachineTimes t, CarWashMachines mask)
    {
        var l = Limits(t, mask);
        return l.Values.Sum() + (l.Count > 1 ? ThoiGianChuyenMayGiay : 0);
    }

    /// <summary>Lỗi cấu hình gói (null = hợp lệ): mỗi máy đã chọn phải có thời gian trong khoảng cho phép.</summary>
    public static string? Validate(ICarWashMachineTimes t, CarWashMachines mask)
    {
        if (!t.TheoTungMay) return null;
        foreach (var m in CarWashMachineRules.Split(mask & CarWashMachineRules.KhachChon))
        {
            if (Of(t, m) is not int s || s < GiayToiThieu || s > GiayToiDa)
                return $"Nhập thời gian cho {CarWashMachineRules.Label(m).ToLowerInvariant()} (từ 1 đến 60 phút).";
        }
        return Tong(t, mask) > GiayToiDa ? "Tổng thời gian cả lượt (kể cả thời gian đổi máy) tối đa 60 phút." : null;
    }

    /// <summary>Gói có giới hạn riêng từ 2 máy trở lên thì ESP32 phải tự đếm giờ từng máy (bản ≥ 1.4.0).</summary>
    public static bool CanFirmwareMoi(ICarWashMachineTimes t, CarWashMachines mask) => Limits(t, mask).Count > 1;

    /// <summary>Mô tả ngắn cho khách / quản trị, VD "Bọt tuyết 2 phút · Xịt nước 15 phút".</summary>
    public static string Describe(ICarWashMachineTimes t, CarWashMachines mask, int tongGiay)
    {
        var l = Limits(t, mask);
        if (l.Count == 0) return $"{Phut(tongGiay)} · {CarWashMachineRules.Labels(mask & CarWashMachineRules.KhachChon)}";
        return string.Join(" · ", l.Select(kv => $"{CarWashMachineRules.Label(kv.Key)} {Phut(kv.Value)}"));
    }

    public static string Phut(int giay) =>
        giay % 60 == 0 ? $"{giay / 60} phút" : giay < 60 ? $"{giay} giây" : $"{giay / 60} phút {giay % 60} giây";
}

/// <summary>Phần thời gian của một máy trong lượt: giới hạn và số giây còn lại (theo số ESP32 báo).</summary>
public sealed record CarWashMachineTime(CarWashMachines May, string Ten, int GioiHanGiay, int ConLaiGiay);

public static class CarWashUsageRules
{
    /// <summary>Đọc header <c>X-Wash-Used</c> của ESP32: "xịt nước,bọt tuyết,hút bụi" (giây). Sai định dạng thì null.</summary>
    public static int[]? Parse(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return null;
        var parts = header.Split(',');
        if (parts.Length != 3) return null;
        var r = new int[3];
        for (var i = 0; i < 3; i++)
        {
            if (!int.TryParse(parts[i].Trim(), out var v) || v < 0 || v > CarWashTimeRules.GiayToiDa * 2) return null;
            r[i] = v;
        }
        return r;
    }

    /// <summary>Ghi số giây đã dùng vào lượt; chỉ tăng (gói tin đến trễ không làm số lùi lại).</summary>
    public static void Apply(CarWashSession s, int[] used)
    {
        s.DaDungXitNuoc = Math.Max(s.DaDungXitNuoc, used[0]);
        s.DaDungBotTuyet = Math.Max(s.DaDungBotTuyet, used[1]);
        s.DaDungHutBui = Math.Max(s.DaDungHutBui, used[2]);
    }

    public static int Used(CarWashSession s, CarWashMachines m) => m switch
    {
        CarWashMachines.MayRua => s.DaDungXitNuoc,
        CarWashMachines.BotTuyet => s.DaDungBotTuyet,
        CarWashMachines.HutBui => s.DaDungHutBui,
        _ => 0,
    };

    /// <summary>Thời gian còn lại từng máy (rỗng khi gói tính một tổng thời gian). Không vượt tổng thời gian còn lại của lượt.</summary>
    public static IReadOnlyList<CarWashMachineTime> Remaining(CarWashSession s, int conLaiLuotGiay) =>
        CarWashTimeRules.Limits(s, s.ThietBi)
            .Select(kv => new CarWashMachineTime(kv.Key, CarWashMachineRules.Label(kv.Key), kv.Value,
                Math.Clamp(Math.Min(kv.Value - Used(s, kv.Key), conLaiLuotGiay), 0, kv.Value)))
            .ToList();
}
