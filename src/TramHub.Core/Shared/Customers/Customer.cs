namespace TramHub.Core.Shared;

/// <summary>Khách hàng (tài xế) — MỘT tài khoản toàn nền tảng theo số điện thoại; ví điểm tách theo từng chủ đầu tư.</summary>
public class Customer
{
    public int Id { get; set; }
    public string SoDienThoai { get; set; } = string.Empty;
    public string? HoTen { get; set; }
    public string? BienSo { get; set; }

    /// <summary>Có mật khẩu sau khi kích hoạt; chưa kích hoạt thì chỉ được nhận điểm.</summary>
    public string? MatKhauHash { get; set; }
    public DateTime? KichHoatLuc { get; set; }

    /// <summary>SHA-256 của mã kích hoạt một lần (link/QR nhân viên cấp tại quầy), hạn 10 phút.</summary>
    public string? KichHoatTokenHash { get; set; }
    public DateTime? KichHoatHetHan { get; set; }

    public int SoLanSaiMatKhau { get; set; }
    public DateTime? KhoaDen { get; set; }

    /// <summary>Đổi khi đổi mật khẩu / khóa — phiên đăng nhập cũ hết hiệu lực.</summary>
    public string BaoMatStamp { get; set; } = Guid.NewGuid().ToString("N");

    public bool DangHoatDong { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    /// <summary>
    /// Chủ đầu tư nơi mở tài khoản không qua phiếu sạc (nhân viên tạo tại quầy, Zalo OA riêng) — để chủ trạm thấy khách khi khách chưa dùng gì.
    /// null = tài khoản sinh từ phiếu / hóa đơn hoặc OA chung. Chỉ số nguyên, không khóa ngoại.
    /// </summary>
    public int? TaoTaiTenantId { get; set; }

    /// <summary>Mã giới thiệu bạn bè của khách (tạo khi khách mở ví lần đầu).</summary>
    public string? MaGioiThieu { get; set; }

    /// <summary>Khách được ai giới thiệu (chỉ gán khi tạo tài khoản mới).</summary>
    public int? GioiThieuBoiId { get; set; }

    /// <summary>Đã xét thưởng giới thiệu (có hoặc không thưởng) — không xét lại.</summary>
    public DateTime? ThuongGioiThieuLuc { get; set; }

    /// <summary>Khách không muốn có tên trong bảng xếp hạng của bất kỳ trạm nào.</summary>
    public bool AnXepHang { get; set; }

    public bool DaKichHoat => KichHoatLuc != null && MatKhauHash != null;
}

/// <summary>Mã OTP đăng nhập / kích hoạt gửi qua Zalo (lưu băm SHA-256).</summary>
public class CustomerOtp
{
    public long Id { get; set; }
    public int CustomerId { get; set; }
    public string MaHash { get; set; } = string.Empty;
    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public DateTime HetHan { get; set; }
    public int SoLanSai { get; set; }
    public DateTime? DungLuc { get; set; }
}
