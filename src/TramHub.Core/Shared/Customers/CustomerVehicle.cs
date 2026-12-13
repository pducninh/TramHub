namespace TramHub.Core.Shared;

/// <summary>
/// Xe khách (tài xế) đã dùng khi gửi phiếu — toàn nền tảng như <see cref="Customer"/>.
/// Xe "đang dùng" = xe có <see cref="LanDungCuoi"/> mới nhất: phiếu không ghi biển số sẽ tự gắn xe này
/// (tài xế taxi đổi xe theo ca chỉ cần nhắn Zalo "xe 51K12345" một lần).
/// </summary>
public class CustomerVehicle
{
    public const int ToiDaMoiKhach = 5;

    public int Id { get; set; }
    public int CustomerId { get; set; }

    /// <summary>Biển số chuẩn hóa (Fleet.VehiclePlate.Normalize).</summary>
    public string BienSo { get; set; } = string.Empty;
    public DateTime NgayThem { get; set; } = DateTime.Now;
    public DateTime LanDungCuoi { get; set; } = DateTime.Now;

    public Customer? Customer { get; set; }
}
