namespace EVStation.Core.Shared;

/// <summary>
/// Ảnh giới thiệu trạm (hiện công khai trên trang trạm tramhub.vn). Tệp đã xử lý lưu ngoài wwwroot:
/// App_Data/station-photos/{StationId}/{TenTep}.jpg (+ "_t" bản thu nhỏ). Ghi/xóa CHỈ qua StationPhotoService.
/// </summary>
public class StationPhoto : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }

    /// <summary>32 ký tự hex ngẫu nhiên (không đoán được) — tên tệp và một phần đường dẫn ảnh.</summary>
    public string TenTep { get; set; } = string.Empty;

    public string? ChuThich { get; set; }
    public int ThuTu { get; set; }
    public bool LaAnhBia { get; set; }
    public int Rong { get; set; }
    public int Cao { get; set; }
    public long KichThuoc { get; set; }
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public Station? Station { get; set; }
}
