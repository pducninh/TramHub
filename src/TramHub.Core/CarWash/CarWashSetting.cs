using TramHub.Core.Shared;

namespace TramHub.Core.CarWash;

/// <summary>Cấu hình thanh toán & VietQR cho module Rửa xe tự động của từng chủ đầu tư (1 bản ghi / chủ đầu tư).</summary>
public class CarWashSetting : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>Mã BIN ngân hàng theo chuẩn VietQR / NAPAS (6 chữ số, VD: 970436 = Vietcombank).</summary>
    public string? BankBin { get; set; }

    /// <summary>Tên ngắn ngân hàng để hiển thị cho khách (VD: Vietcombank, MB Bank).</summary>
    public string? BankName { get; set; }

    /// <summary>Số tài khoản nhận tiền chuyển khoản.</summary>
    public string? BankAccountNo { get; set; }

    /// <summary>Tên chủ tài khoản ngân hàng (hiển thị cho khách đối chiếu).</summary>
    public string? BankAccountName { get; set; }

    /// <summary>Cho phép khách thanh toán hỗn hợp (trừ hết hoặc một phần điểm + trả thêm tiền phần thiếu).</summary>
    public bool ChoPhepThanhToanHonHop { get; set; } = true;

    /// <summary>Giá trị quy đổi 1 điểm = bao nhiêu VNĐ khi tính thanh toán hỗn hợp (VD: 500 hoặc 1.000 đ/điểm).</summary>
    public int GiaTriMotDiemVnd { get; set; } = 1000;

    /// <summary>Đơn giá điện (đ/kWh) để tính chi phí điện và lợi nhuận gộp ước tính cho từng lượt rửa.</summary>
    public decimal DonGiaDienVnd { get; set; } = 3858m;

    /// <summary>Băm SHA-256 khóa SePay gửi kèm khi báo tiền về (null = chưa kết nối).</summary>
    public string? SePayKhoaHash { get; set; }
    public DateTime? SePayKhoaLuc { get; set; }

    /// <summary>Lần cuối SePay báo tin đúng khóa — có tin rồi mới nói với khách là máy tự chạy.</summary>
    public DateTime? SePayTinCuoiLuc { get; set; }

    public DateTime CapNhatLuc { get; set; } = DateTime.Now;

    public bool TuNhanTien => CoVietQr && SePayKhoaHash != null && SePayTinCuoiLuc != null;

    public bool CoVietQr => !string.IsNullOrWhiteSpace(BankBin) && !string.IsNullOrWhiteSpace(BankAccountNo);
}
