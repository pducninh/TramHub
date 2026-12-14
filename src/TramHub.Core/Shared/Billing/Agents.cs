namespace TramHub.Core.Shared.Billing;

/// <summary>Đại lý / cộng tác viên giới thiệu chủ đầu tư (cấp nền tảng — chỉ Super Admin quản lý).</summary>
public class Agent
{
    public int Id { get; set; }

    /// <summary>Mã đại lý (chữ in hoa + số, 4–20 ký tự) — chủ trạm nhập ở ô "Mã giới thiệu" khi đăng ký, hoặc link /dang-ky?gt=MÃ.</summary>
    public string Ma { get; set; } = string.Empty;

    public string Ten { get; set; } = string.Empty;
    public string? SoDienThoai { get; set; }
    public string? Email { get; set; }

    /// <summary>Tài khoản nhận hoa hồng (ghi tự do: ngân hàng, số TK, tên).</summary>
    public string? TaiKhoanNhan { get; set; }

    /// <summary>% hoa hồng trên tiền gói (chưa VAT) chủ đầu tư trả.</summary>
    public decimal TyLeHoaHong { get; set; } = AgentRules.TyLeMacDinh;

    /// <summary>Số tháng hưởng hoa hồng kể từ khi chủ đầu tư được gán cho đại lý.</summary>
    public int SoThangHuong { get; set; } = AgentRules.ThangMacDinh;

    public bool DangHoatDong { get; set; } = true;
    public string? GhiChu { get; set; }
    public DateTime NgayTao { get; set; } = DateTime.Now;
}

public enum CommissionStatus
{
    ChuaTra = 0,
    DaTra = 1,
    Huy = 2,
}

/// <summary>Hoa hồng phát sinh khi một hóa đơn của chủ đầu tư do đại lý mang về được trả đủ (mỗi hóa đơn tối đa một dòng).</summary>
public class AgentCommission
{
    public long Id { get; set; }
    public int AgentId { get; set; }
    public int TenantId { get; set; }
    public long InvoiceId { get; set; }

    /// <summary>Tiền gói tính hoa hồng (tổng hóa đơn trừ VAT).</summary>
    public decimal TienTinh { get; set; }
    public decimal TyLe { get; set; }
    public decimal SoTien { get; set; }

    public CommissionStatus TrangThai { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public DateTime? TraLuc { get; set; }
    public string? NguoiTra { get; set; }
    public string? GhiChu { get; set; }

    public Agent? Agent { get; set; }
}

public static class AgentRules
{
    public const decimal TyLeMacDinh = 20m;
    public const int ThangMacDinh = 12;

    public static string? NormalizeCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = new string(raw.Trim().ToUpperInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());
        return s.Length is >= 4 and <= 20 ? s : null;
    }

    /// <summary>Hóa đơn trả đủ trong thời hạn hưởng thì tính hoa hồng = (tổng − VAT) × tỷ lệ, làm tròn đồng.</summary>
    public static decimal? Commission(decimal tongTien, decimal tienThue, decimal tyLe, DateTime ganLuc, int soThang, DateTime ngayTra)
    {
        if (tyLe <= 0 || ngayTra >= ganLuc.AddMonths(soThang)) return null;
        var coSo = Math.Max(0, tongTien - tienThue);
        var tien = Math.Round(coSo * tyLe / 100m, 0, MidpointRounding.AwayFromZero);
        return tien > 0 ? tien : null;
    }

    public static string Label(CommissionStatus s) => s switch
    {
        CommissionStatus.ChuaTra => "Chưa trả",
        CommissionStatus.DaTra => "Đã trả",
        CommissionStatus.Huy => "Hủy",
        _ => s.ToString(),
    };
}
