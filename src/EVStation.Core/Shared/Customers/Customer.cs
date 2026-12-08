namespace EVStation.Core.Shared;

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
