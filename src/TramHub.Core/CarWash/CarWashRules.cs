using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TramHub.Core.CarWash;

/// <summary>Kết quả tách thanh toán hỗn hợp (số điểm dùng, tiền giảm trừ và số tiền còn phải trả).</summary>
public sealed record MixedPaymentBreakdown(int SoDiemDung, decimal TienGiamVnd, decimal SoTienCanTra);

/// <summary>Quy tắc thuần cho module Rửa xe IoT: chuẩn hóa mã thiết bị, sinh/kiểm khóa, tính hạn lệnh và trạng thái.</summary>
public static class CarWashRules
{
    private static readonly Regex DeviceCodeRegex = new(@"^[A-Z0-9][A-Z0-9_-]{2,31}$", RegexOptions.Compiled);

    /// <summary>Chuẩn hóa mã thiết bị (chữ hoa, 3–32 ký tự gồm chữ, số, '-' hoặc '_'). Không hợp lệ trả null.</summary>
    public static string? NormalizeDeviceCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim().ToUpperInvariant();
        return DeviceCodeRegex.IsMatch(s) ? s : null;
    }

    /// <summary>Sinh mã lượt rửa duy nhất (VD: CW-261210-A3F9C21B), dài 18 ký tự.</summary>
    public static string NewSessionCode(DateTime now)
    {
        var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
        return $"CW-{now:yyMMdd}-{suffix}";
    }

    /// <summary>Sinh khóa bí mật ngẫu nhiên cho ESP32 (48 ký tự hex = 192 bit).</summary>
    public static string GenerateDeviceSecret() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    /// <summary>Băm SHA-256 khóa thiết bị để lưu CSDL.</summary>
    public static string HashDeviceSecret(string secret)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(secret.Trim()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>So sánh khóa thiết bị theo thời gian hằng số, tránh rò rỉ thời gian.</summary>
    public static bool VerifyDeviceSecret(string? providedSecret, string? storedHash)
    {
        if (string.IsNullOrWhiteSpace(providedSecret) || string.IsNullOrWhiteSpace(storedHash)) return false;
        var computed = HashDeviceSecret(providedSecret);
        var a = Encoding.ASCII.GetBytes(computed);
        var b = Encoding.ASCII.GetBytes(storedHash.Trim().ToLowerInvariant());
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    /// <summary>Thiết bị được coi là trực tuyến khi có poll trong khoảng ngưỡng cho phép.</summary>
    public static bool IsOnline(DateTime? lanCuoiOnline, DateTime now, TimeSpan threshold) =>
        lanCuoiOnline.HasValue && (now - lanCuoiOnline.Value) <= threshold;

    /// <summary>Số giây còn lại của lệnh START (làm tròn xuống để thiết bị không chạy lệnh quá sát hạn).</summary>
    public static int RemainingCommandSeconds(DateTime hetHanLenhLuc, DateTime now)
    {
        var secs = (int)Math.Floor((hetHanLenhLuc - now).TotalSeconds);
        return secs > 0 ? secs : 0;
    }

    /// <summary>Số giây rửa xe còn lại ước tính cho màn hình đếm ngược của khách.</summary>
    public static int RemainingWashSeconds(CarWashSession session, DateTime now)
    {
        if (session.TrangThai != CarWashSessionStatus.DangRua || !session.BatDauLuc.HasValue) return 0;
        var elapsed = (int)Math.Floor((now - session.BatDauLuc.Value).TotalSeconds);
        return Math.Max(0, session.ThoiLuongGiay - Math.Max(0, elapsed));
    }

    public static string StatusLabel(CarWashSessionStatus status) => status switch
    {
        CarWashSessionStatus.ChoThanhToan => "Chờ thanh toán",
        CarWashSessionStatus.ChoThietBi => "Đang gửi lệnh",
        CarWashSessionStatus.DangRua => "Đang rửa",
        CarWashSessionStatus.HoanThanh => "Hoàn thành",
        CarWashSessionStatus.ThatBai => "Thiết bị lỗi",
        CarWashSessionStatus.QuaHan => "Quá hạn phản hồi",
        CarWashSessionStatus.DaHuy => "Đã dừng / Hủy",
        _ => status.ToString(),
    };

    public static string PaymentMethodLabel(CarWashPaymentMethod method) => method switch
    {
        CarWashPaymentMethod.Diem => "Điểm tích lũy",
        CarWashPaymentMethod.TienMat => "Tiền mặt",
        CarWashPaymentMethod.ChuyenKhoanQr => "Chuyển khoản VietQR",
        CarWashPaymentMethod.HonHopTienMat => "Điểm + Tiền mặt",
        CarWashPaymentMethod.HonHopQr => "Điểm + VietQR",
        CarWashPaymentMethod.BatThu => "Bật thử",
        CarWashPaymentMethod.KhuyenMaiMienPhi => "Khuyến mãi miễn phí",
        CarWashPaymentMethod.ViTien => "Ví tiền nạp trước",
        _ => method.ToString(),
    };

    public static string FormatMoney(decimal amount) => $"{amount:N0} đ";

    /// <summary>Tính tiền điện ước tính cho 1 lượt rửa (làm tròn về đồng).</summary>
    public static decimal CalculateElectricityCost(decimal kwh, decimal donGiaDienVnd)
    {
        if (kwh <= 0 || donGiaDienVnd <= 0) return 0m;
        return Math.Round(kwh * donGiaDienVnd, 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>Tổng giá vốn ước tính 1 lượt rửa = tiền điện + nước/hóa chất.</summary>
    public static decimal CalculatePackageUnitCost(decimal kwh, decimal donGiaDienVnd, decimal chiPhiVatTuVnd) =>
        CalculateElectricityCost(kwh, donGiaDienVnd) + Math.Max(0m, Math.Round(chiPhiVatTuVnd, 0, MidpointRounding.AwayFromZero));

    /// <summary>
    /// Tính toán thanh toán hỗn hợp (Điểm + Tiền): trừ điểm tối đa theo khả năng khách (hoặc theo số điểm khách chọn),
    /// phần còn thiếu thu bằng tiền. Không bao giờ ra số tiền âm.
    /// </summary>
    public static MixedPaymentBreakdown CalculateMixedPayment(
        decimal giaTien,
        int giaTriMotDiemVnd,
        int availablePoints,
        int? requestedPoints = null)
    {
        if (giaTien <= 0 || giaTriMotDiemVnd <= 0 || availablePoints <= 0)
            return new MixedPaymentBreakdown(0, 0, Math.Max(0, giaTien));

        var maxByPrice = (int)Math.Floor(giaTien / giaTriMotDiemVnd);
        var maxUsable = Math.Min(availablePoints, maxByPrice);
        var want = requestedPoints ?? maxUsable;
        var pointsUsed = Math.Clamp(want, 0, maxUsable);
        var discount = pointsUsed * (decimal)giaTriMotDiemVnd;
        var cashNeeded = Math.Max(0m, giaTien - discount);
        return new MixedPaymentBreakdown(pointsUsed, discount, cashNeeded);
    }

    public static string FormatDuration(int seconds)
    {
        if (seconds <= 0) return "0 giây";
        var mins = seconds / 60;
        var rem = seconds % 60;
        if (mins == 0) return $"{rem} giây";
        return rem == 0 ? $"{mins} phút" : $"{mins} phút {rem} giây";
    }
}
