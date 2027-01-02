using System.ComponentModel.DataAnnotations;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared.Fleet;

namespace TramHub.Web.Models;

/// <summary>Trang "Khách doanh nghiệp": danh sách doanh nghiệp + số liệu tháng + gợi ý xe dịch vụ.</summary>
public class FleetIndexViewModel
{
    public DateTime Thang { get; set; }
    public FleetStatsReport Report { get; set; } = null!;
    public List<FleetCompany> DoanhNghiep { get; set; } = new();
}

public class FleetFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên doanh nghiệp."), StringLength(200), Display(Name = "Tên doanh nghiệp")]
    public string Ten { get; set; } = string.Empty;

    [StringLength(20), Display(Name = "Mã số thuế")]
    public string? MaSoThue { get; set; }

    [StringLength(150), Display(Name = "Người liên hệ")]
    public string? NguoiLienHe { get; set; }

    [StringLength(20), Display(Name = "SĐT liên hệ")]
    public string? SoDienThoai { get; set; }

    [StringLength(150), EmailAddress(ErrorMessage = "Email chưa đúng."), Display(Name = "Email nhận báo cáo")]
    public string? Email { get; set; }

    [DataType(DataType.Date), Display(Name = "Ngày ký thỏa thuận")]
    public DateTime? NgayKy { get; set; }

    [Range(1, 3, ErrorMessage = "Hệ số từ 1 đến 3."), Display(Name = "Điểm thưởng cho tài xế")]
    public decimal HeSoDiem { get; set; } = 1m;

    [StringLength(1000), Display(Name = "Ghi chú (ưu đãi đã thỏa thuận…)")]
    public string? GhiChu { get; set; }

    [Display(Name = "Tài xế xe dịch vụ gửi ảnh sạc (VD Xanh SM)")]
    public bool ChoGuiAnhTru { get; set; }

    [Display(Name = "Đang hợp tác")]
    public bool DangHoatDong { get; set; } = true;

    /// <summary>Danh sách dán lúc tạo mới (biển số / SĐT tài xế).</summary>
    public string? DanhSach { get; set; }
}

/// <summary>Một xe của doanh nghiệp trong tháng.</summary>
public sealed record FleetVehicleMonthRow(int? VehicleId, string? BienSo, int Phien, decimal Kwh, decimal TongTien, DateTime? LanCuoi, int? SoNgayVang);

public class FleetDetailViewModel
{
    public FleetCompany Company { get; set; } = null!;
    public DateTime Thang { get; set; }
    public int Phien { get; set; }
    public decimal Kwh { get; set; }
    public decimal TongTien { get; set; }
    public int XeHoatDong { get; set; }
    public string? GioHaySac { get; set; }
    public List<FleetVehicleMonthRow> TheoXe { get; set; } = new();
    /// <summary>Lần sạc cuối (mọi thời gian) theo SĐT tài xế.</summary>
    public Dictionary<string, DateTime> LanCuoiTaiXe { get; set; } = new();
    /// <summary>Kết quả lần dán danh sách gần nhất (qua TempData).</summary>
    public List<string> KetQuaDan { get; set; } = new();
}

/// <summary>Tài xế xe dịch vụ gửi ảnh lịch sử sạc hoặc màn hình trụ.</summary>
public class TaiXeViewModel
{
    public string? MaTram { get; set; }
    public string? TenTram { get; set; }
    public string? SoDienThoai { get; set; }
    public string? Loi { get; set; }
}

/// <param name="CoMa">Ảnh có mã dịch vụ: cộng điểm ngay khi có dữ liệu Excel, không chờ 7 ngày.</param>
public sealed record TaiXeKetQua(string TenTram, decimal Kwh, bool CanKiemTra, DateTime? CamSac, bool CoMa)
{
    public const string Khoa = "KetQuaTaiXe";
    public static TaiXeKetQua Tu(TramHub.Infrastructure.Loyalty.DriverChargeResult r) =>
        new(r.TenTram!, r.Phieu!.Kwh, r.Phieu.CanKiemTra, r.Phieu.AnhBatDau, r.Phieu.AnhMaPhien != null);
}

public class PhieuTaiXeViewModel
{
    /// <summary>Trạm người xem được in hướng dẫn tài xế; rỗng khi chưa doanh nghiệp nào bật cách này.</summary>
    public List<TramHub.Core.Shared.Station> TramIn { get; set; } = new();
    public DriverChargeStatus? TrangThai { get; set; }
    public Dictionary<DriverChargeStatus, int> Dem { get; set; } = new();
    public List<DriverCharge> Items { get; set; } = new();
    /// <summary>Phiên gợi ý theo Id phiếu (chỉ phiếu cần chọn).</summary>
    public Dictionary<long, List<DriverSession>> GoiY { get; set; } = new();
    public int Trang { get; set; } = 1;
    public int SoTrang { get; set; } = 1;
}
