namespace TramHub.Core.Loyalty;

/// <summary>
/// Lượt sạc đã xác minh của một khách: phiếu tích điểm ĐÃ KHỚP phiên Excel (nguồn sự thật).
/// Ngày = ngày ghi nhận của phiên (<see cref="SessionDay"/>), tiền = tiền khách trả (gồm phí quá giờ).
/// </summary>
public sealed record LoyaltyClaimRow(
    long ClaimId,
    int CustomerId,
    string SoDienThoai,
    string? HoTen,
    string? BienSo,
    int StationId,
    long SessionId,
    DateTime Ngay,
    decimal Kwh,
    decimal TongTien,
    DateTime BatDau,
    DateTime? Dung,
    DateTime? KetThuc,
    int DiemCong)
{
    /// <summary>Phút xe cắm sạc (đến lúc dừng sạc); không rõ → null.</summary>
    public double? PhutSac
    {
        get
        {
            var stop = Dung ?? KetThuc;
            if (stop == null || stop <= BatDau) return null;
            var m = (stop.Value - BatDau).TotalMinutes;
            return m is > 0 and <= 24 * 60 ? m : null;
        }
    }
}

/// <summary>Tổng hợp toàn thời gian của một khách (phiếu đã xác minh) — để biết khách mới / khách lâu không quay lại.</summary>
public sealed record CustomerHistory(int CustomerId, DateTime LanDau, DateTime LanCuoi, int SoPhien, decimal Kwh);

/// <summary>Dòng tiền điểm của chủ đầu tư.</summary>
public sealed record PointFlow(int DiemPhatTrongKy, int DiemDoiTrongKy, int DiemHoanTrongKy, int DiemTon, int SoViCoDiem);

/// <summary>Một lượt đổi quà (mã khuyến mãi).</summary>
public sealed record RedemptionStatRow(
    long Id,
    int CustomerId,
    RewardCategory Loai,
    string TenQua,
    int SoDiem,
    DateTime NgayDoi,
    RedemptionStatus TrangThai,
    DateTime? DungLuc);

/// <summary>Một lượt dùng dịch vụ kèm theo trả tiền (rửa xe, sau này POS) — module ghép ở tầng Web chuyển về dạng chung này.</summary>
public sealed record ExtraServiceRow(int? CustomerId, DateTime ThoiGian, string Nguon, decimal DoanhThu);
