using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Discovery;

namespace TramHub.Core.Shared;

/// <summary>Chủ đầu tư (khách thuê nền tảng) — sở hữu một chuỗi trạm dịch vụ.</summary>
public class Tenant
{
    public int Id { get; set; }
    public string Ten { get; set; } = string.Empty;
    /// <summary>Đường dẫn ngắn dùng cho Menu Zalo OA (/s/{slug}), duy nhất toàn nền tảng.</summary>
    public string? Slug { get; set; }
    /// <summary>Link Zalo OA công khai của chủ đầu tư (VD https://zalo.me/...), dùng để tạo QR và cho khách tương tác.</summary>
    public string? ZaloOaUrl { get; set; }
    /// <summary>Màu thương hiệu "#rrggbb" trên trang khách của chủ đầu tư (/s/{slug}, /goi-mon); null = màu nền tảng. Chuẩn hóa CHỈ qua BrandColor.Readable.</summary>
    public string? MauThuongHieu { get; set; }
    public string? NguoiLienHe { get; set; }
    public string? SoDienThoai { get; set; }
    public string? Email { get; set; }
    public string? DiaChi { get; set; }
    public bool DangHoatDong { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    // Module theo gói cước — kiểm qua TenantModules, không đọc trực tiếp ở nơi khác.
    /// <summary>Tích điểm sạc + đổi quà (module lõi).</summary>
    public bool EnableLoyalty { get; set; } = true;
    /// <summary>Bán hàng café / đồ ăn nhanh.</summary>
    public bool EnablePos { get; set; }
    /// <summary>Điều khiển rửa xe tự động (ESP32).</summary>
    public bool EnableCarWashIoT { get; set; }

    // ---- Gói dịch vụ & hạn dùng (trạng thái tính qua SubscriptionRules, đổi CHỈ qua BillingService) ----
    public int? PlanId { get; set; }
    /// <summary>Ngày CUỐI CÙNG còn dùng được (trọn ngày). Null = không giới hạn thời gian.</summary>
    public DateTime? HetHan { get; set; }
    public bool LaDungThu { get; set; }
    /// <summary>Mở tạm đến hết ngày này (đã gửi ảnh chuyển khoản khớp hóa đơn, chờ đối soát). Không đổi HetHan.</summary>
    public DateTime? TamKichHoatDen { get; set; }
    /// <summary>Đã dùng quyền gia hạn dùng thử (tối đa 1 lần).</summary>
    public bool DaGiaHanDungThu { get; set; }
    /// <summary>Số trạm đã trả phí ở kỳ gần nhất.</summary>
    public int SoTramDangKy { get; set; }

    // Thông tin xuất hóa đơn
    public string? HoaDonTenDonVi { get; set; }
    public string? HoaDonMaSoThue { get; set; }
    public string? HoaDonDiaChi { get; set; }
    public string? HoaDonEmail { get; set; }

    // Tự đăng ký & giới thiệu (mã giới thiệu = Slug của chủ đầu tư giới thiệu)
    public bool TuDangKy { get; set; }
    public int? GioiThieuBoiId { get; set; }
    /// <summary>Đã thưởng ngày cho cả hai bên khi chủ đầu tư này trả phí lần đầu.</summary>
    public bool DaThuongGioiThieu { get; set; }

    /// <summary>Điểm hết hạn sau bao nhiêu tháng kể từ lúc cộng (null = không hết hạn). Chủ đầu tư tự bật.</summary>
    public int? HanDiemThang { get; set; }

    /// <summary>Khách giới thiệu khách: số điểm thưởng CHO MỖI BÊN khi bạn được giới thiệu sạc lần đầu ở chủ đầu tư này (null/0 = tắt).</summary>
    public int? ThuongGioiThieuDiem { get; set; }

    /// <summary>Thưởng chào mừng khi khách mới đặt mật khẩu ví (null/0 = tắt). Xem <see cref="WelcomeBonusRules"/>.</summary>
    public int? ThuongKichHoatDiem { get; set; }

    /// <summary>Thưởng chào mừng khi khách mới liên kết Zalo OA với ví (null/0 = tắt).</summary>
    public int? ThuongLienKetZaloDiem { get; set; }

    /// <summary>Bảng xếp hạng khách sạc nhiều theo tháng (mặc định tắt).</summary>
    public LeaderboardMode BangXepHang { get; set; }
    /// <summary>Giải thưởng chủ trạm tự ghi cho khách xem; hệ thống không tự trao.</summary>
    public string? GiaiThuongXepHang { get; set; }

    /// <summary>Nhận tiền khách nạp trước vào ví (mặc định tắt). Kiểm CHỈ qua <see cref="Wallet.MoneyWalletRules.ChoNap"/>.</summary>
    public bool ChoNapTien { get; set; }

    /// <summary>Đại lý mang chủ đầu tư về (hưởng hoa hồng theo <see cref="Billing.Agent.SoThangHuong"/> tính từ <see cref="DaiLyGanLuc"/>).</summary>
    public int? DaiLyId { get; set; }
    public DateTime? DaiLyGanLuc { get; set; }

    public Plan? Plan { get; set; }
    public List<Station> Stations { get; set; } = new();
}

/// <summary>
/// Trạm (điểm dịch vụ vật lý): sạc xe, café, rửa xe dùng chung một trạm.
/// MaTram là mã trạm VinFast (VD C.LDO12762) — duy nhất toàn nền tảng.
/// </summary>
public class Station : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string MaTram { get; set; } = string.Empty;
    public string TenTram { get; set; } = string.Empty;
    public string? DiaChi { get; set; }

    /// <summary>Các chuỗi nhận diện trạm trên ảnh chụp (mỗi dòng một chuỗi).</summary>
    public string? TenNhanDien { get; set; }

    /// <summary>Đơn giá điện (đ/kWh) để kiểm tra chéo số tiền trên ảnh.</summary>
    public decimal? DonGiaKwh { get; set; }

    public bool DangHoatDong { get; set; } = true;
    public DateTime NgayTao { get; set; } = DateTime.Now;

    // ---- Thông tin công khai trên tramhub.vn (trang công khai đọc qua IStationDirectory) ----
    /// <summary>Hiện trạm trên trang tìm trạm tramhub.vn (còn cần trạm + chủ đầu tư đang hoạt động).</summary>
    public bool HienThiCongKhai { get; set; } = true;
    /// <summary>Tên chuẩn trong <see cref="Provinces.All"/>.</summary>
    public string? TinhThanh { get; set; }
    /// <summary>Vĩ độ WGS84 (Google Maps).</summary>
    public double? ViDo { get; set; }
    /// <summary>Kinh độ WGS84 (Google Maps).</summary>
    public double? KinhDo { get; set; }
    public string? GioMoCua { get; set; }
    /// <summary>Số điện thoại trạm hiện công khai (khác SĐT chủ đầu tư).</summary>
    public string? SoDienThoai { get; set; }
    /// <summary>Link Zalo OA riêng của trạm (để trống sẽ tự dùng Zalo OA của chủ đầu tư).</summary>
    public string? ZaloOaUrl { get; set; }
    public string? MoTa { get; set; }
    public int? SoCongSac { get; set; }
    public int? CongSuatToiDaKw { get; set; }
    /// <summary>Tổng công suất mọi cổng (kW, VD 4×120 + 1×20 = 500) — mẫu số của "lấp đầy theo điện". Trống = ước tính số cổng × công suất tối đa.</summary>
    public int? TongCongSuatKw { get; set; }
    public StationAmenity TienIch { get; set; }

    /// <summary>Wi-Fi cho khách (in trên bảng để bàn, KHÔNG hiện trang công khai) — quy tắc ở <see cref="StationWifi"/>.</summary>
    public string? TenWifi { get; set; }
    public string? MatKhauWifi { get; set; }

    public GeoPoint? ViTri => GeoPoint.From(ViDo, KinhDo);

    public Tenant? Tenant { get; set; }
    public List<StationPhoto> Anh { get; set; } = new();
}

/// <summary>Nhân viên được gán trạm nào.</summary>
public class StaffStation : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int StationId { get; set; }

    public Station? Station { get; set; }
}
