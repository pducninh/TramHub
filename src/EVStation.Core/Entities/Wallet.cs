using EVStation.Core.Wallet;

namespace EVStation.Core.Entities;

/// <summary>
/// Điểm tạm giữ (Hold → Commit / Release): dùng cho rửa xe IoT — giữ điểm, gửi lệnh bật máy, chờ ACK rồi mới trừ.
/// Tạm giữ KHÔNG ghi sổ cái; chỉ khi chốt mới có bút toán trừ (<see cref="LedgerId"/>).
/// </summary>
public class PointHold : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int CustomerId { get; set; }

    /// <summary>Số điểm giữ (dương).</summary>
    public int SoDiem { get; set; }

    public SourceModule SourceModule { get; set; }

    /// <summary>Mã nghiệp vụ (VD mã lượt rửa) — duy nhất theo module: gọi Hold lại cùng mã không giữ thêm.</summary>
    public string ReferenceId { get; set; } = string.Empty;

    public HoldStatus TrangThai { get; set; }
    public DateTime TaoLuc { get; set; }
    public DateTime HetHanLuc { get; set; }
    public DateTime? XuLyLuc { get; set; }

    /// <summary>Bút toán trừ điểm khi chốt.</summary>
    public long? LedgerId { get; set; }

    public string? GhiChu { get; set; }

    public Customer? Customer { get; set; }
}
