using TramHub.Core.Shared;

namespace TramHub.Core.CarWash;

/// <summary>Trạng thái báo về gần nhất của bộ điều khiển rửa xe tại khoang.</summary>
public enum CarWashDeviceState
{
    SanSang = 0,
    DangRua = 1,
    Loi = 2,
}

/// <summary>
/// Khoang / thiết bị rửa xe tự động (mỗi khoang gắn một bộ điều khiển ESP32).
/// Mã thiết bị (<see cref="MaThietBi"/>) duy nhất toàn nền tảng để API IoT định danh không cần biết chủ đầu tư trước.
/// </summary>
public class CarWashBay : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }

    /// <summary>Mã thiết bị ESP32 gửi trong header X-Device-Id (VD: CW-LDO-01), duy nhất toàn nền tảng.</summary>
    public string MaThietBi { get; set; } = string.Empty;

    /// <summary>Tên hiển thị cho khách (VD: Khoang rửa số 1).</summary>
    public string TenKhoang { get; set; } = string.Empty;

    /// <summary>Mô tả ngắn (VD: Rửa áp lực cao + bọt tuyết).</summary>
    public string? MoTa { get; set; }

    /// <summary>Băm SHA-256 của khóa bí mật thiết bị (không bao giờ lưu khóa gốc).</summary>
    public string DeviceSecretHash { get; set; } = string.Empty;

    /// <summary>Các máy đang lắp trong khoang (xem <see cref="CarWashMachineRules"/>).</summary>
    public CarWashMachines ThietBi { get; set; } = CarWashMachines.MayRua;

    public bool DangHoatDong { get; set; } = true;

    /// <summary>Thời điểm nhận heartbeat (poll) gần nhất từ ESP32.</summary>
    public DateTime? LanCuoiOnline { get; set; }

    public CarWashDeviceState TrangThaiThietBi { get; set; } = CarWashDeviceState.SanSang;

    public string? IpGanNhat { get; set; }
    public string? FirmwareVersion { get; set; }
    /// <summary>Lỗi cập nhật chương trình từ xa ESP32 báo gần nhất (VD "1.5.1: sai chữ ký"); đổi phiên bản thì xóa.</summary>
    public string? LoiCapNhat { get; set; }
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public Station? Station { get; set; }
}
