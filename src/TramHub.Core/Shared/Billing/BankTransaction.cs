namespace TramHub.Core.Shared.Billing;

public enum BankTxResult
{
    DaGhiNhan = 1,
    KhongThayMa = 2,
    KhongThayHoaDon = 3,
    HoaDonKhongCho = 4,
    Trung = 5,
    BoQua = 6,
    Loi = 7,
}

/// <summary>
/// Giao dịch ngân hàng nhận qua webhook (SePay…). Cấp nền tảng (không thuộc chủ đầu tư) — lưu mọi giao dịch tiền vào,
/// kể cả không khớp hóa đơn, để Super Admin xử lý tay.
/// </summary>
public class BankTransaction
{
    public long Id { get; set; }
    public string Nguon { get; set; } = string.Empty;

    /// <summary>"{Nguon}-{mã giao dịch của nguồn}" — duy nhất, chặn nhận lặp khi nguồn gửi lại webhook.</summary>
    public string MaGiaoDich { get; set; } = string.Empty;
    public decimal SoTien { get; set; }
    public string? NoiDung { get; set; }
    public string? SoTaiKhoan { get; set; }
    public string? MaThamChieu { get; set; }
    public DateTime ThoiGianGiaoDich { get; set; }
    public DateTime NhanLuc { get; set; } = DateTime.Now;

    public string? MaHoaDon { get; set; }
    public long? InvoiceId { get; set; }
    public int? TenantId { get; set; }
    public BankTxResult KetQua { get; set; }
    public string? GhiChu { get; set; }
}

public static class BankTxResults
{
    public static string Label(BankTxResult r) => r switch
    {
        BankTxResult.DaGhiNhan => "Đã ghi nhận",
        BankTxResult.KhongThayMa => "Không có mã hóa đơn",
        BankTxResult.KhongThayHoaDon => "Mã hóa đơn không tồn tại",
        BankTxResult.HoaDonKhongCho => "Hóa đơn không còn chờ",
        BankTxResult.Trung => "Trùng giao dịch",
        BankTxResult.BoQua => "Bỏ qua (tiền ra / khác tài khoản)",
        BankTxResult.Loi => "Lỗi xử lý",
        _ => r.ToString(),
    };

    public static string Badge(BankTxResult r) => r switch
    {
        BankTxResult.DaGhiNhan => "text-bg-success",
        BankTxResult.BoQua or BankTxResult.Trung => "text-bg-secondary",
        _ => "text-bg-warning",
    };

    /// <summary>Giao dịch cần Super Admin xem (tiền vào nhưng chưa khớp được hóa đơn).</summary>
    public static bool CanXuLy(BankTxResult r) =>
        r is BankTxResult.KhongThayMa or BankTxResult.KhongThayHoaDon or BankTxResult.HoaDonKhongCho or BankTxResult.Loi;
}
