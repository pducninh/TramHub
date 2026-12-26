using System.ComponentModel.DataAnnotations;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;

namespace TramHub.Web.Models;

public sealed class ChargingStatsViewModel
{
    public string Preset { get; set; } = "30d";
    public DateTime TuNgay { get; set; }
    public DateTime DenNgay { get; set; }
    public int? StationId { get; set; }
    public List<Station> Stations { get; set; } = new();
    public ChargingStatsReport Report { get; set; } = null!;
    /// <summary>Bảng "Chi tiết từng ngày" (tab Tổng quan) — cùng bảng với trang "Xu hướng ngày" của tệp Excel.</summary>
    public ChargingDailyTable? ChiTietNgay { get; set; }
    public ChargingProfitSettingFormViewModel CauHinhForm { get; set; } = new();
    public List<ChargingProfitSetting> LichSuCauHinh { get; set; } = new();
    public int SoKhungGioDiemDangBat { get; set; }
    public List<ChargingSolarComparisonRow> SoSanhDienMatTroi { get; set; } = new();
    public decimal TongKwhDienMatTroiDaNhap { get; set; }
    public decimal KwhSacUocTinhCacNgayDaNhapPv { get; set; }
    public double? TyLeNhuCauSacTrenSanLuongPv { get; set; }
    public int? TramNhapSanLuongId { get; set; }
    public DateTime NgayNhapSanLuong { get; set; }
    public decimal? KwhDienMatTroiNhap { get; set; }

    /// <summary>Tab đang xem (<see cref="StatsTabs"/>) — mỗi tab chỉ tải số liệu của tab đó.</summary>
    public string Tab { get; set; } = StatsTabs.TongQuan;
    /// <summary>Tab đang xem thuộc gói cao hơn (tên tính năng) — hiện lời mời nâng gói.</summary>
    public string? TabCanNangGoi { get; set; }
    public bool CoRuaXe { get; set; }

    // Tổng quan: chỉ số nhanh về khách (nhẹ, luôn tính ở tab Tổng quan).
    public int TongQuanPhienTichDiem { get; set; }
    public int TongQuanSoKhach { get; set; }
    public int TongQuanLuotDoiQua { get; set; }
    /// <summary>Độ đông theo giờ trong kỳ (tab Tổng quan), null = không có phiên.</summary>
    public TramHub.Core.Loyalty.StationBusyResult? DoDong { get; set; }
    public double TongQuanTyLeTichDiem => Report.TongPhien == 0 ? 0 : Math.Round(100d * TongQuanPhienTichDiem / Report.TongPhien, 1);

    public CustomerStatsReport? KhachHang { get; set; }
    public ServiceStatsReport? DichVu { get; set; }
    public FleetStatsReport? DoanhNghiep { get; set; }
}

/// <summary>Các tab của trang Thống kê sạc (tham số <c>tab</c> trên URL).</summary>
public static class StatsTabs
{
    public const string TongQuan = "tong-quan";
    public const string SacDien = "sac-dien";
    public const string LoiNhuan = "loi-nhuan";
    public const string KhachHang = "khach-hang";
    public const string DichVu = "dich-vu";
    public const string DoanhNghiep = "doanh-nghiep";

    public static readonly (string Key, string Nhan, string Icon)[] All =
    [
        (TongQuan, "Tổng quan", "bi-speedometer2"),
        (SacDien, "Giờ & trụ sạc", "bi-lightning-charge"),
        (LoiNhuan, "Lợi nhuận", "bi-cash-coin"),
        (KhachHang, "Khách hàng", "bi-people"),
        (DichVu, "Dịch vụ & quà", "bi-cup-hot"),
        (DoanhNghiep, "Doanh nghiệp", "bi-buildings"),
    ];

    public static string Normalize(string? tab) =>
        All.Any(t => t.Key == tab) ? tab! : TongQuan;
}

public sealed record ChargingSolarComparisonRow(
    DateTime Ngay,
    int StationId,
    string TenTram,
    TimeSpan TuGio,
    TimeSpan DenGio,
    int SoPhien,
    decimal KwhSacUocTinh,
    int SoPhienThieuThoiLuong,
    decimal? KwhDienMatTroi);

public sealed class ChargingProfitSettingFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn ngày áp dụng.")]
    [Display(Name = "Áp dụng từ ngày")]
    public DateTime ApDungTuNgay { get; set; } = new(DateTime.Today.Year, 1, 1);

    [StringLength(200)]
    [Display(Name = "Ghi chú mốc chính sách")]
    public string? GhiChu { get; set; }

    [Display(Name = "Chế độ tính thu nhập & lợi nhuận")]
    public ChargingProfitMode CheDoTinh { get; set; } = ChargingProfitMode.NhuongQuyenVin;

    [Range(1, 1000, ErrorMessage = "Ngưỡng công suất trụ lớn từ 1 đến 1.000 kW.")]
    [Display(Name = "Ngưỡng công suất trụ lớn (kW)")]
    public decimal NguongCongSuatTruLonKw { get; set; } = 120m;

    [Range(0, 100000, ErrorMessage = "Mức chia sẻ trụ lớn từ 0 đến 100.000 đ/kWh.")]
    [Display(Name = "Chia sẻ trụ ≥ 120 kW (đ/kWh)")]
    public decimal TienChiaSeTruLon { get; set; } = 850m;

    [Range(0, 100000, ErrorMessage = "Mức chia sẻ trụ nhỏ từ 0 đến 100.000 đ/kWh.")]
    [Display(Name = "Chia sẻ trụ ≤ 60 kW (đ/kWh)")]
    public decimal TienChiaSeTruNho { get; set; } = 750m;

    [Range(0, 100000, ErrorMessage = "Đơn giá bán mặc định từ 0 đến 100.000 đ/kWh.")]
    [Display(Name = "Đơn giá bán mặc định (đ/kWh)")]
    public decimal DonGiaBanMacDinh { get; set; } = 3858m;

    [Range(0, 100, ErrorMessage = "Tỷ lệ chia sẻ từ 0% đến 100%.")]
    [Display(Name = "Tỷ lệ doanh thu chủ trạm hưởng (%)")]
    public decimal TyLeChiaSeDoanhThu { get; set; } = 100m;

    [Range(0, 100000, ErrorMessage = "Giá điện thấp điểm từ 0 đến 100.000 đ/kWh.")]
    [Display(Name = "Giá điện thấp điểm EVN (22h–04h, đ/kWh)")]
    public decimal GiaDienThapDiem { get; set; } = 1622m;

    [Range(0, 100000, ErrorMessage = "Giá điện bình thường từ 0 đến 100.000 đ/kWh.")]
    [Display(Name = "Giá điện bình thường EVN (đ/kWh)")]
    public decimal GiaDienBinhThuong { get; set; } = 2666m;

    [Range(0, 100000, ErrorMessage = "Giá điện cao điểm từ 0 đến 100.000 đ/kWh.")]
    [Display(Name = "Giá điện cao điểm EVN (09h30–11h30, 17h–20h T2–T7, đ/kWh)")]
    public decimal GiaDienCaoDiem { get; set; } = 4587m;

    [Display(Name = "Trạm có điện mặt trời mái nhà bán trong ngày")]
    public bool CoDienMatTroi { get; set; } = true;

    [Display(Name = "Điện mặt trời từ giờ")]
    public TimeSpan MatTroiTuGio { get; set; } = new(8, 30, 0);

    [Display(Name = "Đến giờ")]
    public TimeSpan MatTroiDenGio { get; set; } = new(16, 0, 0);

    [Range(0, 100, ErrorMessage = "Tỷ lệ đáp ứng từ 0% đến 100%.")]
    [Display(Name = "Tỷ lệ sản lượng khung nắng dùng ĐMT (%)")]
    public decimal TyLeDienMatTroiPhanTram { get; set; } = 70m;

    [Range(0, 100000, ErrorMessage = "Giá vốn điện mặt trời từ 0 đến 100.000 đ/kWh.")]
    [Display(Name = "Giá vốn / khấu hao điện mặt trời (đ/kWh)")]
    public decimal GiaDienMatTroi { get; set; } = 0m;

    [Range(0, 100000, ErrorMessage = "Chi phí biến đổi khác từ 0 đến 100.000 đ/kWh.")]
    [Display(Name = "Chi phí biến đổi khác (bảo trì, vệ sinh..., đ/kWh)")]
    public decimal ChiPhiKhacMoiKwh { get; set; } = 0m;

    [Range(0, 10_000_000_000, ErrorMessage = "Chi phí cố định không hợp lệ.")]
    [Display(Name = "Chi phí cố định / tháng (mặt bằng, nhân sự..., VNĐ)")]
    public decimal ChiPhiCoDinhThang { get; set; } = 0m;

    public string? Preset { get; set; }
    public DateTime? TuNgay { get; set; }
    public DateTime? DenNgay { get; set; }
    public int? StationId { get; set; }

    public static ChargingProfitSettingFormViewModel FromEntity(
        ChargingProfitSetting s, string preset, DateTime tuNgay, DateTime denNgay, int? stationId) => new()
    {
        Id = s.Id > 0 ? s.Id : null,
        ApDungTuNgay = s.Id > 0 ? s.ApDungTuNgay.Date : new DateTime(DateTime.Today.Year, 1, 1),
        GhiChu = s.GhiChu,
        CheDoTinh = s.CheDoTinh,
        NguongCongSuatTruLonKw = s.NguongCongSuatTruLonKw,
        TienChiaSeTruLon = s.TienChiaSeTruLon,
        TienChiaSeTruNho = s.TienChiaSeTruNho,
        DonGiaBanMacDinh = s.DonGiaBanMacDinh,
        TyLeChiaSeDoanhThu = s.TyLeChiaSeDoanhThu,
        GiaDienThapDiem = s.GiaDienThapDiem,
        GiaDienBinhThuong = s.GiaDienBinhThuong,
        GiaDienCaoDiem = s.GiaDienCaoDiem,
        CoDienMatTroi = s.CoDienMatTroi,
        MatTroiTuGio = s.MatTroiTuGio,
        MatTroiDenGio = s.MatTroiDenGio,
        TyLeDienMatTroiPhanTram = s.TyLeDienMatTroiPhanTram,
        GiaDienMatTroi = s.GiaDienMatTroi,
        ChiPhiKhacMoiKwh = s.ChiPhiKhacMoiKwh,
        ChiPhiCoDinhThang = s.ChiPhiCoDinhThang,
        Preset = preset,
        TuNgay = tuNgay,
        DenNgay = denNgay,
        StationId = stationId,
    };
}
