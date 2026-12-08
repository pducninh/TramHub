namespace EVStation.Core.Entities;

/// <summary>
/// Zalo OA đã kết nối. TenantId = null là OA chung của nền tảng (gói Demo / chủ đầu tư chưa có OA riêng).
/// KHÔNG implement ITenantOwned (có bản ghi chung) — trang chủ đầu tư phải tự lọc theo TenantId.
/// </summary>
public class ZaloOa
{
    public int Id { get; set; }
    public int? TenantId { get; set; }
    public string Ten { get; set; } = string.Empty;

    /// <summary>OA ID (recipient.id trong webhook).</summary>
    public string OaId { get; set; } = string.Empty;

    /// <summary>App ID của ứng dụng Zalo nối với OA (app_id trong webhook).</summary>
    public string AppId { get; set; } = string.Empty;

    /// <summary>Khóa bí mật của ứng dụng — dùng làm mới access token.</summary>
    public string? AppSecretMaHoa { get; set; }

    /// <summary>OA Secret Key (mục Webhook) — xác thực chữ ký X-ZEvent-Signature.</summary>
    public string? OaSecretMaHoa { get; set; }

    public string? AccessTokenMaHoa { get; set; }
    public string? RefreshTokenMaHoa { get; set; }
    public DateTime? TokenHetHan { get; set; }

    public bool DangBat { get; set; } = true;

    /// <summary>Báo cáo cuối ngày (21h) cho chủ đầu tư.</summary>
    public bool BaoCaoCuoiNgay { get; set; } = true;

    /// <summary>Nhắc nhập Excel lúc 8h khi chưa có dữ liệu ngày hôm qua.</summary>
    public bool NhacNhapExcel { get; set; } = true;

    public DateTime? LanNhanCuoi { get; set; }
    public DateTime? LanGuiCuoi { get; set; }
    public string? LoiCuoi { get; set; }
    public DateTime? LanLoiCuoi { get; set; }
    public DateTime NgayTao { get; set; } = DateTime.Now;

    public Tenant? Tenant { get; set; }
}

/// <summary>
/// Người dùng Zalo đã nhắn / quan tâm một OA, kèm liên kết (đã xác minh) tới khách hàng hoặc tài khoản quản trị
/// và trạng thái hội thoại đang dở (chờ SĐT, chờ xác nhận...).
/// </summary>
public class ZaloFollower
{
    public long Id { get; set; }
    public int ZaloOaId { get; set; }
    public string ZaloUserId { get; set; } = string.Empty;
    public string? TenHienThi { get; set; }

    /// <summary>Khách hàng đã xác minh (Zalo chia sẻ SĐT hoặc nhắn mã liên kết từ trang web).</summary>
    public int? CustomerId { get; set; }

    /// <summary>Tài khoản quản trị (chủ đầu tư / nhân viên) đã liên kết bằng mã.</summary>
    public string? UserId { get; set; }

    public DateTime? LienKetLuc { get; set; }

    /// <summary>Lần cuối người dùng nhắn / tương tác — tin tư vấn miễn phí chỉ gửi được trong thời hạn sau mốc này.</summary>
    public DateTime? TuongTacCuoi { get; set; }

    public bool DangQuanTam { get; set; } = true;

    /// <summary>Hội thoại đang dở: xem <see cref="ZaloStates"/>.</summary>
    public string? TrangThai { get; set; }

    /// <summary>Dữ liệu kèm trạng thái (JSON, VD bản nháp phiếu đang chờ SĐT).</summary>
    public string? DuLieuTam { get; set; }

    public DateTime? TrangThaiHetHan { get; set; }

    /// <summary>SĐT khách tự nhắn (chưa xác minh) — chỉ dùng để gửi phiếu, KHÔNG cho xem điểm / lấy OTP.</summary>
    public string? SoDienThoaiTam { get; set; }

    public DateTime NgayTao { get; set; } = DateTime.Now;

    public ZaloOa? ZaloOa { get; set; }
    public Customer? Customer { get; set; }
}

public static class ZaloStates
{
    public const string ChoSoDienThoai = "cho-sdt";
    public const string ChoXacNhanPhieu = "cho-xac-nhan";
    /// <summary>Đã gửi danh sách quà đánh số, chờ khách nhắn số món quà.</summary>
    public const string ChonQua = "chon-qua";
    /// <summary>Đã chọn quà, chờ khách nhắn 1 để đổi.</summary>
    public const string XacNhanDoiQua = "xac-nhan-qua";

    /// <summary>Trạng thái gửi phiếu (DuLieuTam là bản nháp phiếu có ảnh tạm).</summary>
    public static bool IsClaim(string? state) => state is ChoSoDienThoai or ChoXacNhanPhieu;

    public static bool IsReward(string? state) => state is ChonQua or XacNhanDoiQua;
}

/// <summary>Sự kiện webhook nhận từ Zalo — vừa là hàng đợi xử lý vừa là nhật ký tin đến.</summary>
public class ZaloInbound
{
    public long Id { get; set; }
    public int ZaloOaId { get; set; }
    public string SuKien { get; set; } = string.Empty;
    public string? ZaloUserId { get; set; }

    /// <summary>msg_id của Zalo — chống xử lý trùng khi Zalo gửi lại.</summary>
    public string? MsgId { get; set; }

    public string NoiDungJson { get; set; } = string.Empty;
    public DateTime NhanLuc { get; set; } = DateTime.Now;
    public DateTime? XuLyLuc { get; set; }
    public int SoLanThu { get; set; }
    public string? Loi { get; set; }
}

public enum ZaloOutboundStatus
{
    ChoGui = 0,
    DaGui = 1,
    Loi = 2,
    BoQua = 3,
}

public enum ZaloRecipientKind
{
    /// <summary>Khách hàng (gửi qua OA hiệu lực của chủ đầu tư).</summary>
    Khach = 0,

    /// <summary>Chủ đầu tư của TenantId (mọi tài khoản chủ đầu tư đã liên kết Zalo).</summary>
    ChuDauTu = 1,

    /// <summary>Gửi thẳng tới một người dùng Zalo (trả lời tin nhắn).</summary>
    TrucTiep = 2,
}

/// <summary>
/// Tin gửi đi: trả lời ngay (ghi lại để tra soát) hoặc thông báo xếp hàng — tác vụ nền gom
/// các thông báo đang chờ của cùng một người thành MỘT tin.
/// </summary>
public class ZaloOutbound
{
    public long Id { get; set; }
    public ZaloRecipientKind DoiTuong { get; set; }
    public int? TenantId { get; set; }
    public int? CustomerId { get; set; }

    /// <summary>OA đã gửi (điền khi gửi).</summary>
    public int? ZaloOaId { get; set; }

    public string? ZaloUserId { get; set; }

    /// <summary>tra-loi, otp, cong-diem, tu-choi, khong-tim-thay, phieu-xem-lai, ma-het-han, nhac-excel, bao-cao...</summary>
    public string Loai { get; set; } = string.Empty;

    public string NoiDung { get; set; } = string.Empty;
    public ZaloOutboundStatus TrangThai { get; set; }
    public string? Loi { get; set; }
    public int SoLanThu { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public DateTime? GuiLuc { get; set; }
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

/// <summary>Mã liên kết Zalo (khách đã đăng nhập web hoặc tài khoản quản trị tạo, nhắn "LK mã" tới OA).</summary>
public class ZaloLinkCode
{
    public long Id { get; set; }
    public string Ma { get; set; } = string.Empty;
    public int? CustomerId { get; set; }
    public string? UserId { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public DateTime HetHan { get; set; }
    public DateTime? DungLuc { get; set; }
}

/// <summary>Đánh dấu tác vụ định kỳ đã chạy (mỗi khóa một lần / ngày) — khởi động lại máy chủ không gửi lặp.</summary>
public class ScheduledJobRun
{
    public long Id { get; set; }
    public string Khoa { get; set; } = string.Empty;
    public DateTime Ngay { get; set; }
    public DateTime ChayLuc { get; set; } = DateTime.Now;
    public string? KetQua { get; set; }
}
