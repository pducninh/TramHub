using TramHub.Core.Shared;

namespace TramHub.Core.CarWash;

/// <summary>Vòng đời một lượt rửa xe tự động.</summary>
public enum CarWashSessionStatus
{
    /// <summary>Đã tạm giữ điểm (nếu có), đang chờ ESP32 lấy lệnh và phản hồi ACK.</summary>
    ChoThietBi = 0,
    /// <summary>ESP32 đã xác nhận đóng điện và điểm (nếu có) đã trừ chính thức.</summary>
    DangRua = 1,
    /// <summary>Máy đã chạy xong lượt rửa.</summary>
    HoanThanh = 2,
    /// <summary>Thiết bị báo lỗi khi kích hoạt; điểm tạm giữ đã trả lại.</summary>
    ThatBai = 3,
    /// <summary>Quá thời gian chờ ACK; điểm tạm giữ tự hoàn trả.</summary>
    QuaHan = 4,
    /// <summary>Quản trị dừng khẩn cấp hoặc hủy lượt.</summary>
    DaHuy = 5,
    /// <summary>Khách đã tạo yêu cầu rửa bằng Tiền / VietQR / Hỗn hợp, đang chờ nhân viên xác nhận đã nhận tiền để bật máy.</summary>
    ChoThanhToan = 6,
}

/// <summary>Hình thức thanh toán của một lượt rửa xe.</summary>
public enum CarWashPaymentMethod
{
    /// <summary>100% bằng điểm tích lũy (tự động bật máy ngay).</summary>
    Diem = 0,
    /// <summary>100% tiền mặt tại quầy.</summary>
    TienMat = 1,
    /// <summary>100% chuyển khoản VietQR.</summary>
    ChuyenKhoanQr = 2,
    /// <summary>Hỗn hợp: trừ điểm + thu thêm tiền mặt.</summary>
    HonHopTienMat = 3,
    /// <summary>Hỗn hợp: trừ điểm + chuyển khoản VietQR phần còn thiếu.</summary>
    HonHopQr = 4,
    /// <summary>Nhân viên / chủ trạm bật thử không thu phí.</summary>
    BatThu = 5,
    /// <summary>Lượt rửa miễn phí 100% từ chương trình khuyến mãi (VD: rửa 5 lần tặng 1 lần).</summary>
    KhuyenMaiMienPhi = 6,
    /// <summary>Trừ tiền khách đã nạp trước vào ví; SoTien tính doanh thu khi lượt chạy.</summary>
    ViTien = 7,
}

/// <summary>Lượt kích hoạt rửa xe tự động (gắn 1-1 với lệnh IoT, điểm tạm giữ và/hoặc số tiền thu).</summary>
public class CarWashSession : ITenantOwned, ICarWashMachineTimes
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public int BayId { get; set; }
    public int? PackageId { get; set; }

    /// <summary>Null khi bật thử hoặc khách vãng lai trả 100% tiền mặt / VietQR không đăng nhập.</summary>
    public int? CustomerId { get; set; }

    /// <summary>Mã lượt duy nhất (dùng làm ReferenceId cho PointHold / PointLedger và nội dung chuyển khoản VietQR).</summary>
    public string MaLuot { get; set; } = string.Empty;

    /// <summary>Tên gói chụp lại tại thời điểm kích hoạt (để đổi gói sau này không làm sai lịch sử).</summary>
    public string TenGoi { get; set; } = string.Empty;

    public CarWashPaymentMethod HinhThucThanhToan { get; set; } = CarWashPaymentMethod.Diem;

    /// <summary>Số điểm sử dụng cho lượt rửa này (0 nếu trả 100% tiền hoặc bật thử).</summary>
    public int SoDiem { get; set; }

    /// <summary>Số tiền cần thu / đã thu (VNĐ, 0 nếu trả 100% điểm hoặc bật thử).</summary>
    public decimal SoTien { get; set; }

    /// <summary>Tỷ lệ quy đổi đ/điểm áp dụng tại thời điểm tạo lượt hỗn hợp (0 nếu không phải hỗn hợp).</summary>
    public int GiaTriMotDiemVnd { get; set; }

    /// <summary>Chụp nhanh chi phí dự kiến tại thời điểm rửa để đổi đơn giá sau này không làm lệch lợi nhuận lịch sử.</summary>
    public decimal DienDuKienKwh { get; set; }
    public decimal DonGiaDienVnd { get; set; }
    public decimal ChiPhiDienVnd { get; set; }
    public decimal ChiPhiVatTuVnd { get; set; }

    public decimal TongChiPhiVnd => ChiPhiDienVnd + ChiPhiVatTuVnd;

    public int ThoiLuongGiay { get; set; }

    /// <summary>Các máy được phép chạy, chụp lại lúc tạo lượt (đổi gói / khoang sau đó không ảnh hưởng).</summary>
    public CarWashMachines ThietBi { get; set; } = CarWashMachines.MayRua;

    /// <summary>Thời gian riêng từng máy, chụp từ gói lúc tạo lượt (xem <see cref="CarWashTimeRules"/>).</summary>
    public bool TheoTungMay { get; set; }
    public int? GiayXitNuoc { get; set; }
    public int? GiayBotTuyet { get; set; }
    public int? GiayHutBui { get; set; }

    /// <summary>Số giây từng máy đã thật sự chạy, ESP32 (≥ 1.4.0) báo khi hỏi lệnh — để điện thoại hiện phút còn lại.</summary>
    public int DaDungXitNuoc { get; set; }
    public int DaDungBotTuyet { get; set; }
    public int DaDungHutBui { get; set; }

    /// <summary>Máy khách chọn gần nhất trên điện thoại (None = tạm dừng). Nút tại khoang không đi qua đây.</summary>
    public CarWashMachines MayYeuCau { get; set; }

    /// <summary>Số thứ tự lần chọn trên điện thoại (0 = chưa chọn) để ESP32 không làm lại lệnh đã nhận.</summary>
    public int LenhChonMay { get; set; }

    public DateTime? ChonMayLuc { get; set; }

    /// <summary>Máy ESP32 báo đang chạy thật (gồm cả khi khách bấm nút tại khoang).</summary>
    public CarWashMachines MayDangChay { get; set; }

    /// <summary>Mã bản ghi tạm giữ điểm trong ví (null nếu không dùng điểm).</summary>
    public long? PointHoldId { get; set; }

    /// <summary>Khoản tiền ví tạm giữ cho lượt này (null nếu không trả bằng ví tiền).</summary>
    public long? MoneyHoldId { get; set; }

    /// <summary>Mã bút toán trừ điểm chính thức sau khi CommitAsync thành công.</summary>
    public long? LedgerId { get; set; }

    public CarWashSessionStatus TrangThai { get; set; } = CarWashSessionStatus.ChoThietBi;

    /// <summary>Cờ dừng khẩn cấp: lần poll tiếp theo ESP32 nhận lệnh STOP.</summary>
    public bool YeuCauDung { get; set; }

    public DateTime TaoLuc { get; set; } = DateTime.Now;

    /// <summary>Hạn lệnh START gửi tới ESP32 (ngắn hơn hạn giữ điểm để ESP32 không chạy lệnh cũ nhận muộn).</summary>
    public DateTime HetHanLenhLuc { get; set; }

    /// <summary>Hạn chờ phản hồi ACK (khớp hạn tạm giữ điểm; quá mốc này phiên tự chuyển Quá hạn).</summary>
    public DateTime HetHanGiuDiemLuc { get; set; }

    public DateTime? BatDauLuc { get; set; }
    public DateTime? KetThucLuc { get; set; }

    public string? LyDoLoi { get; set; }

    /// <summary>Ai tạo lượt: "Khách hàng" hoặc tên tài khoản nhân viên/chủ trạm.</summary>
    public string? NguoiKichHoat { get; set; }

    /// <summary>Nhân viên / chủ trạm xác nhận đã thu tiền (tiền mặt hoặc VietQR).</summary>
    public string? NguoiXacNhanThanhToan { get; set; }

    public DateTime? XacNhanThanhToanLuc { get; set; }

    /// <summary>Tài khoản đã thu tiền — để tính tiền mặt mỗi nhân viên đang giữ (chốt ca).</summary>
    public string? NguoiThuId { get; set; }

    /// <summary>Lần chốt ca đã nộp khoản tiền mặt này (<c>CashHandover.Id</c>, không khóa ngoại); null = nhân viên còn giữ.</summary>
    public long? ChotCaId { get; set; }

    /// <summary>Nhân viên ghi khi thu tiền tại quầy cho khách vãng lai (biển số, lý do…).</summary>
    public string? GhiChu { get; set; }

    /// <summary>Lúc tiền chuyển khoản tự khớp qua SePay (null = chưa có, hoặc nhân viên xác nhận tay).</summary>
    public DateTime? NhanTienLuc { get; set; }

    /// <summary>Thông tin khuyến mãi đã áp dụng cho lượt rửa (nếu có).</summary>
    public int? PromotionId { get; set; }
    public string? TenKhuyenMai { get; set; }
    public decimal SoTienGiam { get; set; }
    public int SoDiemGiam { get; set; }

    public Station? Station { get; set; }
    public CarWashBay? Bay { get; set; }
    public CarWashPackage? Package { get; set; }
    public Customer? Customer { get; set; }
    public CarWashPromotion? Promotion { get; set; }
}
