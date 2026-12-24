using System.ComponentModel.DataAnnotations;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Core.Loyalty;

namespace TramHub.Web.Models;

public class ClaimFilter
{
    public ClaimStatus? TrangThai { get; set; }
    public int? TramId { get; set; }
    public string? Tim { get; set; }
    public int Trang { get; set; } = 1;
}

public class ClaimListViewModel
{
    public const int PageSize = 30;
    public ClaimFilter Loc { get; set; } = new();
    public List<Station> Trams { get; set; } = new();
    public List<PointClaim> Items { get; set; } = new();
    public Dictionary<ClaimStatus, int> DemTheoTrangThai { get; set; } = new();
    public int TongSo { get; set; }
    public int SoTrang { get; set; }
}

public class ClaimDetailViewModel
{
    public PointClaim Claim { get; set; } = null!;
    public ChargingSession? Session { get; set; }
    public ImportBatch? ImportBatch { get; set; }

    /// <summary>Phiên trong Excel cùng mã nhưng chưa gắn (phiếu nhập trước file).</summary>
    public bool CoTheDuyet { get; set; }
    public int? DiemNeuDuyet { get; set; }
    public int SoPhieuTruoc { get; set; }
    public int SoPhienDaTichDiemTruoc { get; set; }
    public int DiemDaCongTruoc { get; set; }
    public int DiemKhaDung { get; set; }
    public List<string> KetQuaDoiSoatExcel { get; set; } = new();
    public bool ExcelCanXemLai { get; set; }
    public bool KhachMoi => SoPhieuTruoc == 0;
    public List<string> GhiChuDong => Claim.GhiChu?
        .Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Distinct(StringComparer.Ordinal)
        .ToList() ?? new();
}

public class CustomerListItem
{
    public Customer Customer { get; set; } = null!;
    public int SoDu { get; set; }
    public int SoPhieu { get; set; }
    public int SoLuotRua { get; set; }
    public DateTime? PhieuCuoi { get; set; }
}

public sealed record TopStationCustomerItem(
    int CustomerId,
    string SoDienThoai,
    string? HoTen,
    string? BienSo,
    int LuotSac30Ngay,
    decimal Kwh30Ngay,
    int LuotRua30Ngay,
    decimal TienRua30Ngay,
    int TongLuotDichVu,
    int SoDu);

public class CustomerListViewModel
{
    public const int PageSize = 30;
    public string? Tim { get; set; }
    public int Trang { get; set; } = 1;
    public int SoTrang { get; set; }
    public int TongSo { get; set; }
    public List<CustomerListItem> Items { get; set; } = new();
    public List<TopStationCustomerItem> Top10Thang { get; set; } = new();
}

public class CustomerDetailViewModel
{
    public bool DaLienKetZalo { get; set; }
    /// <summary>Mã LK vừa cấp (chỉ hiện một lần).</summary>
    public string? MaLienKetZalo { get; set; }
    /// <summary>Điểm tích 12 tháng gần nhất (xếp hạng thành viên).</summary>
    public int Diem12Thang { get; set; }
    public Customer Customer { get; set; } = null!;
    public int SoDu { get; set; }
    public int DiemCho { get; set; }
    public List<PointLedger> SoCai { get; set; } = new();
    public List<PointClaim> Phieu { get; set; } = new();
    public List<Redemption> Ma { get; set; } = new();

    /// <summary>Có sau khi nhân viên bấm "Kích hoạt" — hiện QR cho khách quét (10 phút).</summary>
    public string? LinkKichHoat { get; set; }
    public string? QrKichHoat { get; set; }
    public DateTime? HetHanKichHoat { get; set; }

    /// <summary>Khách còn dùng dịch vụ ở chủ đầu tư khác → nhân viên không cấp mật khẩu tại quầy (khách tự đặt qua OTP Zalo).</summary>
    public bool ChanCapMatKhau { get; set; }
}

/// <summary>Tờ hướng dẫn khách mở ví điểm, in dán tại trạm (/Manage/KhachHang/HuongDan).</summary>
public sealed class ActivationGuideViewModel
{
    public string TenNoiDan { get; init; } = string.Empty;
    public string? DiaChi { get; init; }
    public string? SoDienThoai { get; init; }
    public string? MauThuongHieu { get; init; }
    public IReadOnlyList<Station> Trams { get; init; } = [];
    public int? TramId { get; init; }

    /// <summary>null = Zalo OA chưa kết nối → tờ in chỉ có cách làm tại quầy.</summary>
    public string? TenOa { get; init; }
    public string? QrZalo { get; init; }
    public string QrDangNhap { get; init; } = string.Empty;
    public string LinkDangNhap { get; init; } = string.Empty;
    /// <summary>Bản hướng dẫn đầy đủ 2 trang (công khai).</summary>
    public string LinkDayDu { get; init; } = "/huong-dan/in";
}

/// <summary>Bảng để bàn cho khách (Wi-Fi + hướng dẫn tích điểm + Zalo OA). Ô nào null thì không in.</summary>
public sealed class TableCardViewModel
{
    public string TenNoiDan { get; init; } = string.Empty;
    public string? SoDienThoai { get; init; }
    public string? MauThuongHieu { get; init; }
    public IReadOnlyList<Station> Trams { get; init; } = [];
    public int? TramId { get; init; }
    /// <summary>true = gấp đôi dựng trên bàn (nửa trên in ngược); false = 2 tấm A5 cắt rời.</summary>
    public bool GapDoi { get; init; } = true;

    public string? TenWifi { get; init; }
    public string? MatKhauWifi { get; init; }
    public string? QrWifi { get; init; }
    public string QrHuongDan { get; init; } = string.Empty;
    public string LinkHuongDan { get; init; } = string.Empty;
    public string? TenOa { get; init; }
    /// <summary>OA đã kết nối: gửi ảnh phiếu vào Zalo là tích được điểm.</summary>
    public bool OaNhanPhieu { get; init; }
    public string? QrZalo { get; init; }
}

public class RewardFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên quà."), StringLength(150), Display(Name = "Tên quà / khuyến mãi")]
    public string Ten { get; set; } = string.Empty;

    [StringLength(500), Display(Name = "Mô tả (điều kiện sử dụng)")]
    public string? MoTa { get; set; }

    [Range(1, 1_000_000, ErrorMessage = "Số điểm từ 1 trở lên."), Display(Name = "Số điểm cần đổi")]
    public int SoDiem { get; set; } = 50;

    [Range(0, 1_000_000, ErrorMessage = "Số lượng không hợp lệ."), Display(Name = "Số lượng còn (để trống = không giới hạn)")]
    public int? SoLuongCon { get; set; }

    [Range(1, 365, ErrorMessage = "Từ 1 đến 365 ngày."), Display(Name = "Mã dùng được trong (ngày)")]
    public int SoNgayHieuLuc { get; set; } = 30;

    [Display(Name = "Thứ tự hiển thị")]
    public int ThuTu { get; set; }

    [Display(Name = "Đang mở đổi")]
    public bool DangMo { get; set; } = true;

    /// <summary>Loại quà — để thống kê khách đổi điểm sang rửa xe / cà phê / nước uống… Trống = tự nhận theo tên quà.</summary>
    [Display(Name = "Loại quà")]
    public RewardCategory? LoaiQua { get; set; }

    /// <summary>Quà nhận tại quán nào ở trạm (null = tại quầy / trạm).</summary>
    public int? QuanId { get; set; }

    [Range(0, 10_000_000, ErrorMessage = "Số tiền không hợp lệ."), Display(Name = "Chủ trạm trả quán mỗi lượt (đ)")]
    public decimal? TraQuanVnd { get; set; }

    /// <summary>Quán đang hoạt động để chọn (chỉ khi bật Bán hàng và đã khai báo quán).</summary>
    public List<TramHub.Core.Pos.PosShop> Shops { get; set; } = new();
    public int GiaTriMotDiemVnd { get; set; }
}

public class RewardListItem
{
    public Reward Reward { get; set; } = null!;
    public int DaDoi { get; set; }
    public int DaDung { get; set; }
}

public class CodeCheckViewModel
{
    public string? Ma { get; set; }
    public string? Loi { get; set; }
    public Redemption? Redemption { get; set; }
    public Customer? Customer { get; set; }
    public List<Station> Trams { get; set; } = new();
    public string? TenTramDung { get; set; }
    public List<Redemption> DungHomNay { get; set; } = new();
    /// <summary>Quà nhận tại quán của chủ khác: chỉ nhân viên quán xác nhận (để đối soát đúng quán đã giao).</summary>
    public string? QuanChuKhac { get; set; }
}
