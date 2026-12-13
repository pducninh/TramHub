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
