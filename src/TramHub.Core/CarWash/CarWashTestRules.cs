namespace TramHub.Core.CarWash;

/// <summary>
/// "Bật thử" chạy máy KHÔNG thu tiền → giữ ngắn và có hạn mức để không thành cách rửa xe thu tiền ngoài sổ.
/// Chủ trạm không bị giới hạn số lần (lắp đặt, sửa máy cần thử nhiều), nhưng vẫn bị giới hạn thời gian mỗi lần.
/// </summary>
public static class CarWashTestRules
{
    public const int GiayToiThieu = 5;
    public const int GiayToiDa = 30;

    /// <summary>Số lần bật thử mỗi khoang mỗi ngày trước khi nhân viên bị chặn.</summary>
    public const int SoLanMoiNgay = 5;
}
