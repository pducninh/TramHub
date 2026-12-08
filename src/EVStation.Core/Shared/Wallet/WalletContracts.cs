namespace EVStation.Core.Shared.Wallet;

/// <summary>Module phát sinh bút toán điểm — truy vết dòng điểm xuyên suốt nền tảng.</summary>
public enum SourceModule
{
    /// <summary>Tích điểm sạc (phiếu ảnh + đối soát Excel), điều chỉnh tay.</summary>
    Loyalty = 1,
    /// <summary>Bán hàng café / đồ ăn (cộng khi mua, trừ khi thanh toán bằng điểm).</summary>
    Pos = 2,
    /// <summary>Rửa xe tự động (ESP32) — trừ điểm qua tạm giữ → xác nhận.</summary>
    CarWash = 3,
    /// <summary>Đổi quà / mã khuyến mãi đối tác.</summary>
    PartnerRedeem = 4,
}

public enum HoldStatus
{
    DangGiu = 0,
    DaChot = 1,
    DaTra = 2,
    HetHan = 3,
}

public static class SourceModules
{
    public static string Label(SourceModule m) => m switch
    {
        SourceModule.Loyalty => "Tích điểm sạc",
        SourceModule.Pos => "Bán hàng",
        SourceModule.CarWash => "Rửa xe",
        SourceModule.PartnerRedeem => "Đổi quà",
        _ => m.ToString(),
    };

    /// <summary>Độ dài tối đa của ReferenceId (mã nghiệp vụ của module: mã phiên sạc, số hóa đơn, mã lượt rửa…).</summary>
    public const int ReferenceMaxLength = 64;
}

/// <summary>Kết quả thao tác ví. <see cref="Id"/> = mã bút toán (Earn/Deduct/Commit) hoặc mã tạm giữ (Hold).</summary>
public sealed record WalletResult(bool Ok, string? Error = null, long? Id = null, bool Duplicate = false)
{
    public static WalletResult Success(long id, bool duplicate = false) => new(true, null, id, duplicate);
    public static WalletResult Fail(string error) => new(false, error);
}

/// <summary>
/// Ví điểm dùng chung cho mọi module (Loyalty, POS, CarWash, đổi quà). Ví = khách × chủ đầu tư;
/// số dư = tổng sổ cái <c>PointLedgers</c>; điểm khả dụng = số dư − điểm đang tạm giữ còn hạn.
/// Mọi thao tác chạy trong giao dịch Serializable và LŨY ĐẲNG theo (module, referenceId): gọi lại cùng mã không trừ/cộng hai lần.
/// </summary>
public interface IWalletService
{
    Task<int> GetAvailableAsync(int customerId, int tenantId, CancellationToken ct = default);

    /// <summary>Cộng điểm (sạc xe, mua hàng POS…).</summary>
    Task<WalletResult> EarnAsync(int customerId, int tenantId, int points, SourceModule module, string referenceId,
        string? ghiChu = null, string? nguoiTaoTen = null, CancellationToken ct = default);

    /// <summary>Trừ điểm ngay (thanh toán hóa đơn POS bằng điểm).</summary>
    Task<WalletResult> DeductAsync(int customerId, int tenantId, int points, SourceModule module, string referenceId,
        string? ghiChu = null, string? nguoiTaoTen = null, CancellationToken ct = default);

    /// <summary>Tạm giữ điểm trong <paramref name="timeout"/>; quá hạn chưa Commit thì tự trả lại (không cần gọi Release).</summary>
    Task<WalletResult> HoldAsync(int customerId, int tenantId, int points, SourceModule module, string referenceId,
        TimeSpan timeout, string? ghiChu = null, CancellationToken ct = default);

    /// <summary>Chốt tạm giữ → ghi bút toán trừ điểm chính thức. Tạm giữ đã quá hạn thì KHÔNG chốt được.</summary>
    Task<WalletResult> CommitAsync(long holdId, CancellationToken ct = default);

    /// <summary>Trả lại điểm đang tạm giữ (máy không bật, khách hủy…).</summary>
    Task<WalletResult> ReleaseAsync(long holdId, string lyDo, CancellationToken ct = default);

    /// <summary>Đánh dấu "hết hạn" các tạm giữ quá hạn (dọn dữ liệu — điểm khả dụng đã tự bỏ qua tạm giữ quá hạn).</summary>
    Task<int> ReleaseExpiredAsync(CancellationToken ct = default);
}
