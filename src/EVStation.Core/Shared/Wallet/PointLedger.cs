namespace EVStation.Core.Shared.Wallet;

public enum LedgerType
{
    Cong = 1,
    Tru = 2,
    Hoan = 3,
    HetHan = 4,
    DieuChinh = 5,
}

public static class WalletRules
{
    /// <summary>Điểm cộng có hạn dùng 12 tháng.</summary>
    public const int HanDiemThang = 12;
}

/// <summary>
/// Sổ cái điểm theo ví (khách × chủ đầu tư). Số dư = tổng SoDiem; KHÔNG sửa/xóa bút toán.
/// Mỗi bút toán truy vết được nghiệp vụ gốc qua (SourceModule, ReferenceId) — KHÔNG có khóa ngoại sang bảng của module.
/// Chỉ <c>WalletLedger</c> (Infrastructure/Shared/Wallet) được thêm bút toán.
/// </summary>
public class PointLedger : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int CustomerId { get; set; }
    public LedgerType Loai { get; set; }

    /// <summary>Có dấu: cộng dương, trừ âm.</summary>
    public int SoDiem { get; set; }

    /// <summary>Module phát sinh bút toán.</summary>
    public SourceModule SourceModule { get; set; }

    /// <summary>
    /// Mã nghiệp vụ của module: mã phiên sạc (Loyalty), Id mã khuyến mãi (PartnerRedeem), số hóa đơn (Pos), mã lượt rửa (CarWash).
    /// Duy nhất theo (SourceModule, ReferenceId, Loai) — CSDL chặn cộng/trừ hai lần cho cùng một nghiệp vụ.
    /// </summary>
    public string ReferenceId { get; set; } = string.Empty;

    public DateTime? HetHanLuc { get; set; }
    public string? GhiChu { get; set; }
    public string? NguoiTaoId { get; set; }
    public string? NguoiTaoTen { get; set; }
    public DateTime ThoiGian { get; set; } = DateTime.Now;

    public Customer? Customer { get; set; }
}
