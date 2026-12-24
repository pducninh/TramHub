using TramHub.Core.Shared;

namespace TramHub.Core.Loyalty;

/// <summary>Quà / khuyến mãi đổi bằng điểm, do chủ đầu tư đặt.</summary>
public class Reward : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string Ten { get; set; } = string.Empty;
    public string? MoTa { get; set; }
    public int SoDiem { get; set; }

    /// <summary>null = không giới hạn số lượng.</summary>
    public int? SoLuongCon { get; set; }

    /// <summary>Số ngày mã khuyến mãi còn hiệu lực sau khi đổi.</summary>
    public int SoNgayHieuLuc { get; set; } = 30;

    public bool DangMo { get; set; } = true;
    public int ThuTu { get; set; }
    public DateTime NgayTao { get; set; } = DateTime.Now;

    /// <summary>Loại quà — để thống kê khách đổi điểm sang dịch vụ nào (rửa xe, cà phê, nước uống...).</summary>
    public RewardCategory LoaiQua { get; set; } = RewardCategory.Khac;

    /// <summary>
    /// Quà nhận tại một quán ở trạm (Id quán của module Bán hàng — chỉ lưu số, KHÔNG tham chiếu module khác).
    /// null = nhận tại quầy / trạm như cũ. Quà của quán chủ khác: nhân viên quán xác nhận mã, chủ trạm trả quán khi đối soát.
    /// </summary>
    public int? QuanId { get; set; }

    /// <summary>Số tiền chủ trạm trả quán cho mỗi lượt khách nhận quà. null = số điểm × giá trị 1 điểm.</summary>
    public decimal? TraQuanVnd { get; set; }
}

/// <summary>Loại quà đổi điểm (giá trị lưu CSDL — chỉ thêm mới, không đổi số).</summary>
public enum RewardCategory
{
    Khac = 0,
    RuaXe = 1,
    CaPhe = 2,
    NuocUong = 3,
    DoAn = 4,
    QuaTang = 5,
}

public static class RewardCategories
{
    public static readonly RewardCategory[] All =
        [RewardCategory.RuaXe, RewardCategory.CaPhe, RewardCategory.NuocUong, RewardCategory.DoAn, RewardCategory.QuaTang, RewardCategory.Khac];

    public static string Label(RewardCategory c) => c switch
    {
        RewardCategory.RuaXe => "Rửa xe",
        RewardCategory.CaPhe => "Cà phê",
        RewardCategory.NuocUong => "Nước uống",
        RewardCategory.DoAn => "Đồ ăn",
        RewardCategory.QuaTang => "Quà tặng",
        _ => "Khác",
    };

    public static string Icon(RewardCategory c) => c switch
    {
        RewardCategory.RuaXe => "bi-droplet-half",
        RewardCategory.CaPhe => "bi-cup-hot",
        RewardCategory.NuocUong => "bi-cup-straw",
        RewardCategory.DoAn => "bi-egg-fried",
        RewardCategory.QuaTang => "bi-gift",
        _ => "bi-tag",
    };

    /// <summary>Màu dùng cho biểu đồ / huy hiệu (đủ tương phản trên nền trắng).</summary>
    public static string Color(RewardCategory c) => c switch
    {
        RewardCategory.RuaXe => "#0d6efd",
        RewardCategory.CaPhe => "#8b5a2b",
        RewardCategory.NuocUong => "#0aa2c0",
        RewardCategory.DoAn => "#fd7e14",
        RewardCategory.QuaTang => "#d63384",
        _ => "#6c757d",
    };

    /// <summary>Đoán loại từ tên quà (dùng gợi ý sẵn khi tạo quà / gán cho quà cũ chưa phân loại).</summary>
    public static RewardCategory Guess(string? ten)
    {
        if (string.IsNullOrWhiteSpace(ten)) return RewardCategory.Khac;
        var words = ten.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => Shared.Text.TextNormalizer.Key(w)).Where(w => w.Length > 0).ToArray();
        var joined = string.Concat(words);
        bool Has(params string[] keys) => keys.Any(k => words.Contains(k));
        bool HasJoined(params string[] keys) => keys.Any(joined.Contains);

        if (HasJoined("ruaxe") || Has("rua", "wash")) return RewardCategory.RuaXe;
        if (HasJoined("caphe", "cafe", "coffee", "capuchino", "cappuccino", "latte")) return RewardCategory.CaPhe;
        if (HasJoined("nuocuong", "nuocngot", "nuocsuoi", "trasua", "sinhto", "nuocep") || Has("nuoc", "tra", "pepsi", "coca", "sting", "redbull")) return RewardCategory.NuocUong;
        if (HasJoined("banhmi", "doan", "monan") || Has("banh", "com", "pho", "mi", "chao", "xoi", "snack")) return RewardCategory.DoAn;
        if (HasJoined("quatang", "phukien", "voucher", "mockhoa") || Has("qua", "non", "ao")) return RewardCategory.QuaTang;
        return RewardCategory.Khac;
    }
}

public enum RedemptionStatus
{
    ChuaDung = 0,
    DaDung = 1,
    HetHan = 2,
    Huy = 3,
}

/// <summary>Mã khuyến mãi khách nhận khi đổi điểm. Bút toán trừ/hoàn: (PartnerRedeem, Id).</summary>
public class Redemption : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int CustomerId { get; set; }
    public int RewardId { get; set; }
    public string TenQua { get; set; } = string.Empty;
    public int SoDiem { get; set; }

    /// <summary>8 ký tự, duy nhất toàn nền tảng; hiển thị dạng EV-XXXX-XXXX.</summary>
    public string MaKhuyenMai { get; set; } = string.Empty;

    public DateTime NgayDoi { get; set; } = DateTime.Now;
    public DateTime HetHan { get; set; }
    public RedemptionStatus TrangThai { get; set; }
    public DateTime? DungLuc { get; set; }
    public int? StationIdDung { get; set; }
    public string? NhanVienXacNhanId { get; set; }
    public string? NhanVienXacNhanTen { get; set; }

    /// <summary>Đã nhắc khách qua Zalo trước khi mã hết hạn.</summary>
    public bool DaNhacHetHan { get; set; }

    /// <summary>Đổi mỗi lần cập nhật — chặn hai nhân viên cùng xác nhận một mã.</summary>
    public Guid PhienBan { get; set; } = Guid.NewGuid();

    public Customer? Customer { get; set; }
    public Reward? Reward { get; set; }
}
