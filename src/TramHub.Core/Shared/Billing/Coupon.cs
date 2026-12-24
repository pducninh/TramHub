using System.Text.RegularExpressions;

namespace TramHub.Core.Shared.Billing;

/// <summary>Mã giảm giá phí dịch vụ (cấp nền tảng, Super Admin tạo). Giảm theo % HOẶC số tiền cố định.</summary>
public class Coupon
{
    public int Id { get; set; }

    /// <summary>Mã chữ hoa không dấu, VD "KHAITRUONG".</summary>
    public string Ma { get; set; } = string.Empty;
    public string? MoTa { get; set; }

    public decimal PhanTramGiam { get; set; }
    public decimal SoTienGiam { get; set; }

    /// <summary>Ngày cuối còn dùng được (null = không hạn).</summary>
    public DateTime? HetHan { get; set; }

    /// <summary>Tổng số hóa đơn được áp (null = không giới hạn). Chỉ tính hóa đơn đã thanh toán đủ.</summary>
    public int? SoLanToiDa { get; set; }
    public int DaDung { get; set; }

    /// <summary>Chỉ cho chủ đầu tư chưa trả phí lần nào.</summary>
    public bool ChiLanDau { get; set; }

    public bool DangBat { get; set; } = true;
    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public string? NguoiTao { get; set; }
}

public static partial class CouponRules
{
    public const int MaxLength = 30;

    /// <summary>Chuẩn hóa mã khách gõ: bỏ khoảng trắng, chữ hoa. Sai định dạng → null.</summary>
    public static string? Normalize(string? ma)
    {
        if (string.IsNullOrWhiteSpace(ma)) return null;
        var s = Regex.Replace(ma.Trim().ToUpperInvariant(), @"\s+", "");
        return CodeRegex().IsMatch(s) ? s : null;
    }

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9\-_]{2,29}$")]
    private static partial Regex CodeRegex();

    /// <summary>Lý do mã không dùng được (null = dùng được).</summary>
    public static string? Problem(Coupon? c, DateTime today, bool daTungTraPhi)
    {
        if (c == null || !c.DangBat) return "Mã giảm giá không đúng hoặc đã ngừng áp dụng.";
        if (c.HetHan is DateTime h && h.Date < today.Date) return "Mã giảm giá đã hết hạn.";
        if (c.SoLanToiDa is int max && c.DaDung >= max) return "Mã giảm giá đã hết lượt sử dụng.";
        if (c.ChiLanDau && daTungTraPhi) return "Mã giảm giá chỉ dành cho lần thanh toán đầu tiên.";
        return null;
    }

    /// <summary>Số tiền giảm trên số tiền sau giảm theo kỳ (làm tròn nghìn, không vượt quá số tiền).</summary>
    public static decimal Discount(Coupon c, decimal soTien)
    {
        if (soTien <= 0) return 0;
        var giam = c.PhanTramGiam > 0
            ? BillingRules.RoundThousand(soTien * Math.Min(100, c.PhanTramGiam) / 100m)
            : Math.Max(0, c.SoTienGiam);
        return Math.Min(giam, soTien);
    }

    public static string Describe(Coupon c) =>
        c.PhanTramGiam > 0 ? $"giảm {c.PhanTramGiam:0.#}%" : $"giảm {BillingRules.Money(c.SoTienGiam)}";
}
