namespace TramHub.Core.CarWash;

/// <summary>Các máy trong khoang rửa tự phục vụ. Giá trị bit gửi thẳng xuống ESP32 (trường <c>outputs</c>) — KHÔNG đổi số.</summary>
[Flags]
public enum CarWashMachines
{
    None = 0,
    MayRua = 1,
    BotTuyet = 2,
    HutBui = 4,
    /// <summary>Đèn khoang: khoang có đèn thì tự sáng suốt lượt, không phải máy khách chọn.</summary>
    DenKhoang = 8,
}

/// <summary>Quy tắc chọn máy: khoang có máy gì, gói được dùng máy gì, khách bấm nút chọn khi nào.</summary>
public static class CarWashMachineRules
{
    /// <summary>Các máy khách dùng được (không gồm đèn).</summary>
    public const CarWashMachines KhachChon = CarWashMachines.MayRua | CarWashMachines.BotTuyet | CarWashMachines.HutBui;

    public static readonly CarWashMachines[] All =
        [CarWashMachines.MayRua, CarWashMachines.BotTuyet, CarWashMachines.HutBui, CarWashMachines.DenKhoang];

    /// <summary>Chương trình ESP32 tối thiểu hiểu lệnh nhiều máy.</summary>
    private static readonly Version FirmwareNhieuMay = new(1, 2, 0);

    /// <summary>Chương trình ESP32 tối thiểu nhận lệnh chọn máy từ điện thoại.</summary>
    private static readonly Version FirmwareDienThoai = new(1, 3, 0);

    /// <summary>Lệnh chọn máy quá hạn này thì bỏ: mạng chậm không được làm máy tự bật khi khách đã thôi chờ.</summary>
    public static readonly TimeSpan HanLenhChonMay = TimeSpan.FromSeconds(8);

    public static string Label(CarWashMachines m) => m switch
    {
        CarWashMachines.MayRua => "Xịt nước",
        CarWashMachines.BotTuyet => "Bọt tuyết",
        CarWashMachines.HutBui => "Hút bụi",
        CarWashMachines.DenKhoang => "Đèn khoang",
        _ => m.ToString(),
    };

    public static IEnumerable<CarWashMachines> Split(CarWashMachines mask) => All.Where(m => (mask & m) != 0);

    public static string Labels(CarWashMachines mask) => string.Join(" · ", Split(mask).Select(Label));

    /// <summary>Gom các ô đánh dấu trên biểu mẫu; bỏ giá trị lạ.</summary>
    public static CarWashMachines Combine(IEnumerable<CarWashMachines>? picked, CarWashMachines allowed) =>
        (picked ?? []).Aggregate(CarWashMachines.None, (a, b) => a | b) & allowed;

    /// <summary>Khoang từ 2 máy trở lên: khách bấm nút tại khoang để chọn. Chỉ 1 máy: tự chạy ngay khi bắt đầu lượt.</summary>
    public static bool CanBamNut(CarWashMachines khoang) => Split(khoang & KhachChon).Count() > 1;

    /// <summary>Khoang có đủ mọi máy gói cần.</summary>
    public static bool DapUng(CarWashMachines khoang, CarWashMachines goi) => (goi & KhachChon & ~khoang) == 0;

    /// <summary>Máy được phép chạy trong lượt = máy của gói + đèn (nếu khoang có).</summary>
    public static CarWashMachines ChoLuot(CarWashMachines khoang, CarWashMachines goi) =>
        (goi & khoang & KhachChon) | (khoang & CarWashMachines.DenKhoang);

    /// <summary>Lý do không chạy được lượt với các máy này (null = chạy được). Chặn TRƯỚC khi thu tiền / trừ điểm.</summary>
    public static string? KiemTra(CarWashBay bay, CarWashMachines goi, ICarWashMachineTimes? gio = null)
    {
        var thieu = goi & KhachChon & ~bay.ThietBi;
        if (thieu != 0)
            return $"Khoang này không có {Labels(thieu).ToLowerInvariant()}. Vui lòng chọn gói hoặc khoang khác.";
        if (bay.ThietBi != CarWashMachines.MayRua && !HieuNhieuMay(bay.FirmwareVersion))
            return "Bộ điều khiển của khoang chưa được cập nhật để chạy nhiều máy. Vui lòng báo nhân viên trạm.";
        if (gio != null && CarWashTimeRules.CanFirmwareMoi(gio, goi) && !TuBan(bay.FirmwareVersion, CarWashTimeRules.FirmwareTheoTungMay))
            return "Bộ điều khiển của khoang chưa được cập nhật để chia giờ từng máy. Vui lòng báo nhân viên trạm.";
        return null;
    }

    public static bool HieuNhieuMay(string? firmware) => TuBan(firmware, FirmwareNhieuMay);

    /// <summary>Khoang cho khách chọn máy trên điện thoại (dự phòng cho nút tại khoang).</summary>
    public static bool ChonTrenDienThoai(CarWashBay bay) =>
        CanBamNut(bay.ThietBi) && TuBan(bay.FirmwareVersion, FirmwareDienThoai);

    /// <summary>Chỉ nhận tạm dừng, hoặc đúng MỘT máy nằm trong gói.</summary>
    public static bool ChonHopLe(CarWashMachines choPhep, CarWashMachines may) =>
        may == CarWashMachines.None || (All.Contains(may) && (may & choPhep & KhachChon) != 0);

    private static bool TuBan(string? firmware, Version min) =>
        Version.TryParse(firmware?.Trim(), out var v) && v >= min;
}
