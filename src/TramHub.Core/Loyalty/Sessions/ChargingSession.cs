using TramHub.Core.Shared;

namespace TramHub.Core.Loyalty;

/// <summary>Loại trụ sạc tại trạm (theo cột "Model Trụ" trong Excel), tự thêm khi nhập file.</summary>
public class Charger : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public string Model { get; set; } = string.Empty;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public Station? Station { get; set; }
}

/// <summary>Phiên sạc chính thức lấy từ file Excel chủ trạm — nguồn sự thật để đối soát.</summary>
public class ChargingSession : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public string MaPhien { get; set; } = string.Empty;
    public string? Loai { get; set; }
    public string? Model { get; set; }
    public DateTime BatDau { get; set; }
    public DateTime? Dung { get; set; }
    public DateTime? KetThuc { get; set; }
    public decimal Kwh { get; set; }
    public bool ThieuKwh { get; set; }
    public decimal? TongTien { get; set; }
    public decimal TienPhatQuaGio { get; set; }

    /// <summary>Giờ trong mã phiên khớp giờ bắt đầu (lệch ≤ 2 phút).</summary>
    public bool MaPhienKhopGio { get; set; }

    public int ImportBatchId { get; set; }
    public DateTime NgayNhap { get; set; } = DateTime.Now;

    public Station? Station { get; set; }
    public ImportBatch? ImportBatch { get; set; }
}

/// <summary>
/// Ngày ghi nhận (đối soát) của phiên sạc — giống V-Green: tính theo lúc KẾT THÚC phiên
/// (Kết thúc → Dừng sạc → Bắt đầu). Phiên bắt đầu 23:40 ngày 11 và kết thúc 00:30 ngày 12
/// thuộc ngày 12. Truy vấn EF viết cùng thứ tự: <c>(s.KetThuc ?? s.Dung ?? s.BatDau)</c>.
/// Phân tích giờ trong ngày (giờ cao điểm, bản đồ nhiệt) vẫn dùng giờ bắt đầu.
/// </summary>
public static class SessionDay
{
    public static DateTime MocGhiNhan(DateTime batDau, DateTime? dung, DateTime? ketThuc) =>
        ketThuc ?? dung ?? batDau;

    public static DateTime Of(DateTime batDau, DateTime? dung, DateTime? ketThuc) =>
        MocGhiNhan(batDau, dung, ketThuc).Date;

    /// <summary>Lùi mốc lọc theo giờ bắt đầu để không sót phiên kéo dài qua đêm (dùng được chỉ mục BatDau).</summary>
    public static readonly TimeSpan LuiLocBatDau = TimeSpan.FromDays(2);
}

/// <summary>Một lần nhập file Excel.</summary>
public class ImportBatch : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string TenFile { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public int SoDong { get; set; }
    public int SoMoi { get; set; }
    public int SoTrung { get; set; }
    public int SoLoi { get; set; }
    public decimal TongKwhMoi { get; set; }
    public DateTime? TuNgay { get; set; }
    public DateTime? DenNgay { get; set; }

    /// <summary>Danh sách lỗi/cảnh báo (mỗi dòng một mục), giữ để tra soát.</summary>
    public string? ChiTiet { get; set; }

    public string? NguoiNhapId { get; set; }
    public string? NguoiNhapTen { get; set; }
    public DateTime ThoiGian { get; set; } = DateTime.Now;
}
