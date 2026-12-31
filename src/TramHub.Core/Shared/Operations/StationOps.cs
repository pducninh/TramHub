namespace TramHub.Core.Shared;

// ======================================================================= Sổ thu – chi

public enum CashKind
{
    Thu = 1,
    Chi = 2,
}

public enum CashCategory
{
    // Chi
    TienDien = 1,
    MatBang = 2,
    NhanCong = 3,
    BaoTri = 4,
    InternetPhanMem = 5,
    KhuyenMaiQua = 6,
    /// <summary>Nhập hàng bán (tự ghi từ phiếu nhập kho hoặc ghi tay).</summary>
    NhapHang = 7,
    ChiKhac = 9,
    // Thu (ngoài doanh thu sạc đã có từ Excel)
    ThuDichVu = 11,
    ThuKhac = 19,
}

/// <summary>Một khoản thu / chi tay của chủ đầu tư (doanh thu sạc lấy từ Excel, không nhập ở đây).</summary>
public class CashEntry : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>null = chi phí chung (chia đều cho các trạm khi xem theo trạm).</summary>
    public int? StationId { get; set; }
    public DateTime Ngay { get; set; }
    public CashKind Loai { get; set; }
    public CashCategory DanhMuc { get; set; }
    public decimal SoTien { get; set; }
    public string? GhiChu { get; set; }

    /// <summary>Phiếu sự cố sinh ra khoản chi này (chi phí sửa chữa).</summary>
    public long? IncidentId { get; set; }
    public string? NguoiTao { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.Now;

    public Station? Station { get; set; }
}

public static class CashCategories
{
    public static readonly IReadOnlyList<CashCategory> Chi =
        [CashCategory.TienDien, CashCategory.MatBang, CashCategory.NhanCong, CashCategory.BaoTri, CashCategory.InternetPhanMem, CashCategory.KhuyenMaiQua, CashCategory.NhapHang, CashCategory.ChiKhac];

    public static readonly IReadOnlyList<CashCategory> Thu = [CashCategory.ThuDichVu, CashCategory.ThuKhac];

    public static CashKind KindOf(CashCategory c) => (int)c >= 10 ? CashKind.Thu : CashKind.Chi;

    public static string Label(CashCategory c) => c switch
    {
        CashCategory.TienDien => "Tiền điện",
        CashCategory.MatBang => "Mặt bằng",
        CashCategory.NhanCong => "Nhân công",
        CashCategory.BaoTri => "Bảo trì, sửa chữa",
        CashCategory.InternetPhanMem => "Internet, phần mềm",
        CashCategory.KhuyenMaiQua => "Quà tặng, khuyến mãi",
        CashCategory.NhapHang => "Nhập hàng bán",
        CashCategory.ChiKhac => "Chi khác",
        CashCategory.ThuDichVu => "Thu dịch vụ (café, rửa xe…)",
        CashCategory.ThuKhac => "Thu khác",
        _ => c.ToString(),
    };

    public static string Icon(CashCategory c) => c switch
    {
        CashCategory.TienDien => "bi-lightning-charge",
        CashCategory.MatBang => "bi-house",
        CashCategory.NhanCong => "bi-people",
        CashCategory.BaoTri => "bi-tools",
        CashCategory.InternetPhanMem => "bi-wifi",
        CashCategory.KhuyenMaiQua => "bi-gift",
        CashCategory.NhapHang => "bi-box-seam",
        CashCategory.ThuDichVu => "bi-cup-hot",
        _ => "bi-three-dots",
    };
}

/// <summary>Lãi lỗ một kỳ: doanh thu sạc (Excel) + thu khác − chi.</summary>
public sealed record ProfitLine(string Ten, decimal DoanhThuSac, decimal ThuKhac, decimal Chi, decimal DoanhThuDichVu = 0, int? StationId = null)
{
    public decimal TongThu => DoanhThuSac + DoanhThuDichVu + ThuKhac;
    public decimal LaiLo => TongThu - Chi;
}

public static class ProfitRules
{
    /// <summary>
    /// Lãi lỗ theo trạm: khoản gắn trạm tính cho trạm đó, khoản chung (StationId null) chia đều cho các trạm.
    /// Dòng cuối là tổng (khớp tổng thu/chi thật, phần lẻ do chia đều dồn vào dòng tổng).
    /// </summary>
    public static List<ProfitLine> ByStation(
        IReadOnlyDictionary<int, string> stations,
        IReadOnlyDictionary<int, decimal> doanhThuSac,
        IEnumerable<CashEntry> entries,
        IReadOnlyDictionary<int, decimal>? doanhThuDichVu = null)
    {
        var list = entries.ToList();
        var n = Math.Max(1, stations.Count);
        decimal Shared(CashKind k) => list.Where(e => e.StationId == null && e.Loai == k).Sum(e => e.SoTien);
        var chiChung = Shared(CashKind.Chi);
        var thuChung = Shared(CashKind.Thu);

        var rows = stations.Select(s => new ProfitLine(
            s.Value,
            doanhThuSac.GetValueOrDefault(s.Key),
            list.Where(e => e.StationId == s.Key && e.Loai == CashKind.Thu).Sum(e => e.SoTien) + Math.Round(thuChung / n, 0),
            list.Where(e => e.StationId == s.Key && e.Loai == CashKind.Chi).Sum(e => e.SoTien) + Math.Round(chiChung / n, 0),
            doanhThuDichVu?.GetValueOrDefault(s.Key) ?? 0, s.Key))
            .OrderByDescending(r => r.LaiLo)
            .ToList();

        rows.Add(new ProfitLine("Tổng",
            doanhThuSac.Values.Sum(),
            list.Where(e => e.Loai == CashKind.Thu).Sum(e => e.SoTien),
            list.Where(e => e.Loai == CashKind.Chi).Sum(e => e.SoTien),
            doanhThuDichVu?.Values.Sum() ?? 0));
        return rows;
    }
}

// ======================================================================= Sự cố & bảo trì

public enum IncidentSeverity
{
    Thap = 1,
    TrungBinh = 2,
    /// <summary>Trụ không sạc được — báo chủ đầu tư ngay qua Zalo.</summary>
    Cao = 3,
}

public enum IncidentStatus
{
    Moi = 1,
    DangXuLy = 2,
    DaXong = 3,
}

public enum IncidentKind
{
    SuCo = 1,
    BaoTriDinhKy = 2,
}

/// <summary>Phiếu sự cố / bảo trì trụ sạc tại trạm.</summary>
public class Incident : ITenantOwned
{
    public long Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public IncidentKind Loai { get; set; } = IncidentKind.SuCo;

    /// <summary>Trụ / cổng bị lỗi (chữ tự do, VD "Trụ 2 – cổng CCS").</summary>
    public string? Tru { get; set; }
    public string TieuDe { get; set; } = string.Empty;
    public string? MoTa { get; set; }
    public IncidentSeverity MucDo { get; set; } = IncidentSeverity.TrungBinh;
    public IncidentStatus TrangThai { get; set; } = IncidentStatus.Moi;

    public DateTime BaoLuc { get; set; } = DateTime.Now;
    public string? NguoiBao { get; set; }
    public DateTime? XuLyLuc { get; set; }
    public DateTime? XongLuc { get; set; }
    public string? NguoiXuLy { get; set; }
    public string? KetQua { get; set; }
    public decimal? ChiPhi { get; set; }

    /// <summary>Bảo trì định kỳ: ngày hẹn làm.</summary>
    public DateTime? HenNgay { get; set; }

    public Station? Station { get; set; }
}

public static class Incidents
{
    public static string Label(IncidentSeverity m) => m switch
    {
        IncidentSeverity.Thap => "Nhẹ",
        IncidentSeverity.TrungBinh => "Vừa",
        IncidentSeverity.Cao => "Nặng – trụ không sạc được",
        _ => m.ToString(),
    };

    public static string Badge(IncidentSeverity m) => m switch
    {
        IncidentSeverity.Cao => "text-bg-danger",
        IncidentSeverity.TrungBinh => "text-bg-warning",
        _ => "text-bg-secondary",
    };

    public static string Label(IncidentStatus s) => s switch
    {
        IncidentStatus.Moi => "Mới báo",
        IncidentStatus.DangXuLy => "Đang xử lý",
        IncidentStatus.DaXong => "Đã xong",
        _ => s.ToString(),
    };

    public static string Badge(IncidentStatus s) => s switch
    {
        IncidentStatus.Moi => "text-bg-danger",
        IncidentStatus.DangXuLy => "text-bg-warning",
        _ => "text-bg-success",
    };

    /// <summary>Thời gian từ lúc báo đến lúc xong (giờ), dùng tính thời gian khắc phục trung bình.</summary>
    public static double? HoursToFix(Incident i) => i.XongLuc is DateTime x ? Math.Round((x - i.BaoLuc).TotalHours, 1) : null;
}
