using TramHub.Core.Shared;

namespace TramHub.Core.Loyalty;

/// <summary>Chế độ tính thu nhập &amp; lợi nhuận sạc điện.</summary>
public enum ChargingProfitMode
{
    /// <summary>
    /// Nhượng quyền VinFast / V-Green: hãng trả chia sẻ theo kWh &amp; công suất trụ (VD ≥120kW: 850đ, ≤60kW: 750đ),
    /// điện lưới EVN hãng hoàn theo hóa đơn; riêng điện mặt trời tự phát bán cho hãng trong ngày được tính theo khung giờ EVN.
    /// </summary>
    NhuongQuyenVin = 1,

    /// <summary>Trạm tự doanh: lấy Tiền bán điện trên Excel (× % chia sẻ) trừ trực tiếp giá điện EVN 3 khung giờ.</summary>
    GiaBanTruDienEvn = 2,
}

/// <summary>Khung giá điện EVN 3 giá (và tách phần điện mặt trời theo khung giờ bán).</summary>
public enum EvnTariffTier
{
    ThapDiem = 1,
    BinhThuong = 2,
    CaoDiem = 3,
    DienMatTroiCaoDiem = 4,
    DienMatTroiBinhThuong = 5,
}

/// <summary>
/// Cấu hình tính doanh thu chia sẻ &amp; lợi nhuận sạc của từng chủ đầu tư theo mốc ngày hiệu lực.
/// Mỗi khi Vin đổi mức chia sẻ hoặc EVN đổi giá điện, chủ trạm thêm 1 mốc mới (ApDungTuNgay)
/// để dữ liệu các tháng cũ giữ nguyên đúng mức đã quyết toán, còn phiên từ ngày mới tự áp giá mới.
/// </summary>
public class ChargingProfitSetting : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>Ngày bắt đầu có hiệu lực (chỉ lấy phần ngày, VD 2026-01-01). Duy nhất theo (TenantId, ApDungTuNgay).</summary>
    public DateTime ApDungTuNgay { get; set; } = new(2020, 1, 1);

    /// <summary>Ghi chú ngắn cho mốc chính sách (VD "Hợp đồng Vin 2026", "EVN điều chỉnh giá 05/2027").</summary>
    public string? GhiChu { get; set; }

    public ChargingProfitMode CheDoTinh { get; set; } = ChargingProfitMode.NhuongQuyenVin;

    // ---- Mô hình Nhượng quyền Vin (mặc định) ----
    /// <summary>Ngưỡng công suất phân loại trụ lớn (kW, mặc định 120 kW).</summary>
    public decimal NguongCongSuatTruLonKw { get; set; } = 120m;

    /// <summary>Mức Vin trả cho trụ công suất lớn (≥ ngưỡng, mặc định 850 đ/kWh).</summary>
    public decimal TienChiaSeTruLon { get; set; } = 850m;

    /// <summary>Mức Vin trả cho trụ công suất nhỏ/vừa (&lt; ngưỡng, VD ≤60 kW, mặc định 750 đ/kWh).</summary>
    public decimal TienChiaSeTruNho { get; set; } = 750m;

    // ---- Mô hình Trạm tự doanh (tùy chọn) ----
    /// <summary>Đơn giá bán mặc định (đ/kWh) khi dòng Excel thiếu cột Tổng tiền và trạm chưa nhập đơn giá.</summary>
    public decimal DonGiaBanMacDinh { get; set; } = 3858m;

    /// <summary>Tỷ lệ doanh thu chủ trạm thực nhận (%, mặc định 100%). Dùng cho chế độ Tự doanh.</summary>
    public decimal TyLeChiaSeDoanhThu { get; set; } = 100m;

    /// <summary>Trường dự phòng tương thích ngược (đồng bộ với TienChiaSeTruNho).</summary>
    public decimal TienChiaSeMoiKwh { get; set; } = 750m;

    // ---- Biểu giá điện EVN 3 khung giờ (đ/kWh) ----
    // Trong chế độ Nhượng quyền Vin: dùng để tính giá bán điện mặt trời theo khung giờ (Cao điểm 09h30–11h30 T2–T7 / Bình thường).
    // Trong chế độ Tự doanh: dùng để tính chi phí điện lưới mua EVN.
    /// <summary>Giờ thấp điểm EVN: 22:00 – 04:00 tất cả các ngày trong tuần.</summary>
    public decimal GiaDienThapDiem { get; set; } = 1622m;

    /// <summary>Giờ bình thường EVN: 04:00–09:30, 11:30–17:00, 20:00–22:00 (T2–T7) và 04:00–22:00 (Chủ nhật).</summary>
    public decimal GiaDienBinhThuong { get; set; } = 2666m;

    /// <summary>Giờ cao điểm EVN: 09:30–11:30 và 17:00–20:00 (Thứ 2 – Thứ 7; Chủ nhật không có giờ cao điểm).</summary>
    public decimal GiaDienCaoDiem { get; set; } = 4587m;

    // ---- Điện mặt trời mái nhà bán trong ngày ----
    public bool CoDienMatTroi { get; set; } = true;
    public TimeSpan MatTroiTuGio { get; set; } = new(8, 30, 0);
    public TimeSpan MatTroiDenGio { get; set; } = new(16, 0, 0);

    /// <summary>Tỷ lệ sản lượng sạc trong khung giờ nắng được cấp từ điện mặt trời (%, VD 70% hoặc 100%).</summary>
    public decimal TyLeDienMatTroiPhanTram { get; set; } = 70m;

    /// <summary>Giá vốn / khấu hao điện mặt trời ước tính (đ/kWh, mặc định 0 đ/kWh).</summary>
    public decimal GiaDienMatTroi { get; set; } = 0m;

    // ---- Chi phí vận hành bổ sung ----
    /// <summary>Chi phí biến đổi khác phân bổ theo kWh (bảo trì, vệ sinh..., đ/kWh).</summary>
    public decimal ChiPhiKhacMoiKwh { get; set; } = 0m;

    /// <summary>Chi phí cố định hàng tháng (thuê mặt bằng, nhân sự, internet..., VNĐ/tháng), quy đổi theo số ngày kỳ lọc.</summary>
    public decimal ChiPhiCoDinhThang { get; set; } = 0m;

    public DateTime CapNhatLuc { get; set; } = DateTime.Now;

    /// <summary>Tạo cấu hình mặc định (Nhượng quyền Vin: 850đ trụ ≥120kW, 750đ trụ ≤60kW + điện mặt trời theo giờ EVN).</summary>
    public static ChargingProfitSetting Default(int tenantId = 0) => new() { TenantId = tenantId };

    /// <summary>
    /// Chọn mốc cấu hình có hiệu lực tại một ngày cụ thể (lấy mốc có ApDungTuNgay lớn nhất ≤ ngày đó).
    /// Nếu ngày cần tra sớm hơn mốc đầu tiên đã khai báo thì dùng mốc đầu tiên; chưa có mốc nào thì dùng mặc định.
    /// </summary>
    public static ChargingProfitSetting ResolveForDate(IReadOnlyList<ChargingProfitSetting>? orderedAsc, DateTime date)
    {
        if (orderedAsc == null || orderedAsc.Count == 0)
            return Default();

        var d = date.Date;
        ChargingProfitSetting? matched = null;
        for (var i = 0; i < orderedAsc.Count; i++)
        {
            if (orderedAsc[i].ApDungTuNgay.Date <= d)
                matched = orderedAsc[i];
            else
                break;
        }
        return matched ?? orderedAsc[0];
    }

    /// <summary>Tính tổng chi phí cố định phân bổ cho khoảng [from, to] theo từng ngày có hiệu lực.</summary>
    public static decimal ResolveFixedCostForRange(IReadOnlyList<ChargingProfitSetting>? orderedAsc, DateTime from, DateTime to)
    {
        var start = from.Date;
        var end = to.Date < start ? start : to.Date;
        var totalDays = (int)(end - start).TotalDays + 1;
        if (orderedAsc == null || orderedAsc.Count == 0)
            return 0m;
        if (orderedAsc.Count == 1)
            return Math.Round(orderedAsc[0].ChiPhiCoDinhThang * totalDays / 30m, 0);

        decimal sum = 0m;
        for (var i = 0; i < totalDays; i++)
            sum += ResolveForDate(orderedAsc, start.AddDays(i)).ChiPhiCoDinhThang / 30m;
        return Math.Round(sum, 0);
    }

    /// <summary>Đơn giá chia sẻ từ Vin (đ/kWh) dựa trên công suất danh định của trụ.</summary>
    public decimal FranchiseRateForPower(decimal? ratedPowerKw) =>
        ratedPowerKw is not null && ratedPowerKw.Value >= NguongCongSuatTruLonKw
            ? TienChiaSeTruLon
            : TienChiaSeTruNho;

    /// <summary>Xác định khung giá EVN tại một thời điểm (Thứ 2 – Thứ 7 có giờ cao điểm; Chủ nhật chỉ bình thường &amp; thấp điểm).</summary>
    public static EvnTariffTier ClassifyEvnTier(DateTime localTime)
    {
        var minutes = localTime.Hour * 60 + localTime.Minute;

        // 22:00 – 04:00 (mọi ngày trong tuần): Giờ thấp điểm
        if (minutes >= 22 * 60 || minutes < 4 * 60)
            return EvnTariffTier.ThapDiem;

        // Thứ 2 – Thứ 7: Cao điểm 09:30–11:30 và 17:00–20:00
        if (localTime.DayOfWeek != DayOfWeek.Sunday)
        {
            if ((minutes >= 9 * 60 + 30 && minutes < 11 * 60 + 30) ||
                (minutes >= 17 * 60 && minutes < 20 * 60))
            {
                return EvnTariffTier.CaoDiem;
            }
        }

        return EvnTariffTier.BinhThuong;
    }

    public decimal PriceForEvnTier(EvnTariffTier tier) => tier switch
    {
        EvnTariffTier.ThapDiem => GiaDienThapDiem,
        EvnTariffTier.BinhThuong or EvnTariffTier.DienMatTroiBinhThuong => GiaDienBinhThuong,
        EvnTariffTier.CaoDiem or EvnTariffTier.DienMatTroiCaoDiem => GiaDienCaoDiem,
        _ => GiaDienBinhThuong,
    };

    public bool IsInSolarWindow(TimeSpan timeOfDay)
    {
        if (!CoDienMatTroi || TyLeDienMatTroiPhanTram <= 0 || MatTroiTuGio == MatTroiDenGio)
            return false;
        if (MatTroiTuGio < MatTroiDenGio)
            return timeOfDay >= MatTroiTuGio && timeOfDay < MatTroiDenGio;
        return timeOfDay >= MatTroiTuGio || timeOfDay < MatTroiDenGio;
    }

    public static string TierLabel(EvnTariffTier tier, ChargingProfitMode mode) => (tier, mode) switch
    {
        (EvnTariffTier.DienMatTroiCaoDiem, ChargingProfitMode.NhuongQuyenVin) => "Điện mặt trời – Giờ cao điểm (09h30–11h30 T2–T7)",
        (EvnTariffTier.DienMatTroiBinhThuong, ChargingProfitMode.NhuongQuyenVin) => "Điện mặt trời – Giờ bình thường (giờ nắng khác & CN)",
        (EvnTariffTier.DienMatTroiCaoDiem, _) => "Điện mặt trời (thay thế giờ cao điểm)",
        (EvnTariffTier.DienMatTroiBinhThuong, _) => "Điện mặt trời (thay thế giờ bình thường)",
        (EvnTariffTier.ThapDiem, ChargingProfitMode.NhuongQuyenVin) => "Điện lưới – Giờ thấp điểm (22h–04h, Vin hoàn điện)",
        (EvnTariffTier.BinhThuong, ChargingProfitMode.NhuongQuyenVin) => "Điện lưới – Giờ bình thường (Vin hoàn điện)",
        (EvnTariffTier.CaoDiem, ChargingProfitMode.NhuongQuyenVin) => "Điện lưới – Giờ cao điểm (Vin hoàn điện)",
        (EvnTariffTier.ThapDiem, _) => "Giờ thấp điểm EVN (22h–04h)",
        (EvnTariffTier.BinhThuong, _) => "Giờ bình thường EVN",
        (EvnTariffTier.CaoDiem, _) => "Giờ cao điểm EVN (09h30–11h30, 17h–20h T2–T7)",
        _ => tier.ToString(),
    };

    public static string TierShortLabel(EvnTariffTier tier) => tier switch
    {
        EvnTariffTier.DienMatTroiCaoDiem => "ĐMT · Cao điểm",
        EvnTariffTier.DienMatTroiBinhThuong => "ĐMT · Bình thường",
        EvnTariffTier.ThapDiem => "Thấp điểm EVN",
        EvnTariffTier.BinhThuong => "Bình thường EVN",
        EvnTariffTier.CaoDiem => "Cao điểm EVN",
        _ => tier.ToString(),
    };
}
