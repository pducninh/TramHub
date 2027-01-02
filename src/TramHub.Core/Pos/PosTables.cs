using System.Security.Cryptography;
using TramHub.Core.Shared;

namespace TramHub.Core.Pos;

/// <summary>
/// Bàn của một người bán (quầy chủ trạm hoặc quán). Mỗi bàn có mã QR riêng (<see cref="Ma"/>): khách ngồi tại bàn quét,
/// nhập tên, chọn món → màn hình "Đơn theo bàn" của quán hiện ai gọi món gì.
/// </summary>
public class PosTable : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }

    /// <summary>Quán có bàn này; null = quầy của chủ trạm.</summary>
    public int? ShopId { get; set; }

    /// <summary>Tên bàn hiện cho khách và nhân viên (VD "Bàn 5").</summary>
    public string Ten { get; set; } = string.Empty;

    /// <summary>Khu vực (VD "Trong nhà", "Sân vườn"); null = không chia khu.</summary>
    public string? KhuVuc { get; set; }

    public int ThuTu { get; set; }

    /// <summary>Mã ngẫu nhiên trong QR (/goi-mon/ban/{Ma}), duy nhất toàn nền tảng. Đổi mã = QR cũ hết dùng được.</summary>
    public string Ma { get; set; } = string.Empty;

    /// <summary>false = đã xóa (giữ dòng vì hóa đơn cũ còn tham chiếu).</summary>
    public bool DangDung { get; set; } = true;

    /// <summary>Khách bấm "Gọi nhân viên" / "Tính tiền" lúc nào; null = không gọi (nhân viên đã tới).</summary>
    public DateTime? GoiLuc { get; set; }
    public PosTableCall GoiViec { get; set; }

    /// <summary>Khách bắt đầu ngồi: đơn đầu tiên của bàn hoặc nhân viên bấm "Khách vào bàn". null = trống (đã dọn).
    /// Đọc CHỈ qua <see cref="PosTableRules.CoKhachTu"/>.</summary>
    public DateTime? CoKhachTu { get; set; }

    public DateTime NgayTao { get; set; } = DateTime.Now;

    public Station? Station { get; set; }
    public PosShop? Shop { get; set; }
}

public enum PosTableCall
{
    NhanVien = 0,
    TinhTien = 1,
}

/// <summary>Trạng thái làm món của đơn (tách khỏi trạng thái thu tiền).</summary>
public enum PosServeState
{
    MoiGoi = 0,
    DangLam = 1,
    DaMangRa = 2,
}

public enum PosTableState
{
    Trong = 0,
    CoDonMoi = 1,
    DangLam = 2,
    DaMangRa = 3,
    /// <summary>Khách đã ngồi, chưa gọi món.</summary>
    ChoGoiMon = 4,
    /// <summary>Đã trả tiền và ra đủ món, bàn chưa dọn.</summary>
    ChoDon = 5,
}

/// <summary>Quy tắc thuần của gọi món tại bàn (có test).</summary>
public static class PosTableRules
{
    public const int MaxTen = 30;
    public const int MaxKhuVuc = 40;
    public const int MaxTenKhach = 40;
    /// <summary>Số bàn tối đa của một quầy / quán.</summary>
    public const int MaxBan = 200;
    /// <summary>Đơn chưa thu tối đa ở một bàn — chặn người lạ có ảnh QR gửi đơn hàng loạt.</summary>
    public const int MaxDonMo = 30;

    /// <summary>Quên bấm "Dọn bàn" thì sau chừng này giờ bàn không còn đơn tự coi là trống.</summary>
    public const int GioTuTrong = 6;

    private const string Alphabet = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>Mã QR của bàn: 10 ký tự ngẫu nhiên mật mã, không đoán được bàn khác từ một mã.</summary>
    public static string NewCode() => RandomNumberGenerator.GetString(Alphabet, 10);

    public static string? Clean(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return t.Length > max ? t[..max].TrimEnd() : t;
    }

    /// <summary>Tên các bàn tạo hàng loạt: "Bàn 1" … "Bàn 20". Rỗng nếu khoảng số sai hoặc quá <see cref="MaxBan"/>.</summary>
    public static List<string> Names(string? tienTo, int tu, int den)
    {
        if (tu < 1 || den < tu || den > 9999 || den - tu + 1 > MaxBan) return [];
        var p = Clean(tienTo, MaxTen - 5) ?? "Bàn";
        return Enumerable.Range(tu, den - tu + 1).Select(i => $"{p} {i}").ToList();
    }

    public static PosServeState ServeState(PosOrder o) =>
        o.PhucVuXongLuc != null ? PosServeState.DaMangRa : o.NhanDonLuc != null ? PosServeState.DangLam : PosServeState.MoiGoi;

    public static string ServeLabel(PosServeState s) => s switch
    {
        PosServeState.MoiGoi => "Chờ quán nhận",
        PosServeState.DangLam => "Đang làm",
        _ => "Đã mang ra",
    };

    /// <summary>Trạng thái bàn theo các đơn còn mở: việc gấp nhất quyết định (đơn mới → đang làm → đã mang ra).</summary>
    public static PosTableState StateOf(IReadOnlyCollection<PosOrder> orders) =>
        orders.Count == 0 ? PosTableState.Trong
        : orders.Any(o => ServeState(o) == PosServeState.MoiGoi) ? PosTableState.CoDonMoi
        : orders.Any(o => ServeState(o) == PosServeState.DangLam) ? PosTableState.DangLam
        : PosTableState.DaMangRa;

    /// <summary>Trạng thái bàn kể cả khi hết đơn mở: khách còn ngồi thì chưa trống. <paramref name="daTra"/> = đã có đơn thu tiền từ lúc khách ngồi.</summary>
    public static PosTableState StateOf(PosTable ban, IReadOnlyCollection<PosOrder> orders, bool daTra, DateTime now) =>
        orders.Count > 0 ? StateOf(orders) : CoKhachTu(ban, orders, now) == null ? PosTableState.Trong : daTra ? PosTableState.ChoDon : PosTableState.ChoGoiMon;

    /// <summary>Khách ngồi từ lúc nào; null = bàn trống.</summary>
    public static DateTime? CoKhachTu(PosTable ban, IReadOnlyCollection<PosOrder> orders, DateTime now)
    {
        var ngoi = ban.CoKhachTu > now.AddHours(-GioTuTrong) ? ban.CoKhachTu : null;
        if (orders.Count == 0) return ngoi;
        var don = orders.Min(o => o.TaoLuc);
        return ngoi < don ? ngoi : don;
    }

    public static string StateLabel(PosTableState s) => s switch
    {
        PosTableState.Trong => "Trống",
        PosTableState.CoDonMoi => "Có đơn mới",
        PosTableState.DangLam => "Đang làm món",
        PosTableState.ChoGoiMon => "Chưa gọi món",
        PosTableState.ChoDon => "Đã trả tiền, chờ dọn",
        _ => "Đã mang ra",
    };

    public static string CallLabel(PosTableCall c) => c == PosTableCall.TinhTien ? "Xin tính tiền" : "Gọi nhân viên";

    /// <summary>Tên người gọi hiện ở quán: tên khách nhập, đơn nhân viên ghi hộ thì "Nhân viên ghi".</summary>
    public static string NguoiGoi(PosOrder o) =>
        !string.IsNullOrWhiteSpace(o.TenKhach) ? o.TenKhach : o.Nguon == PosOrderSource.TaiQuay ? "Nhân viên ghi" : "Khách";

    public static string WaitLabel(DateTime tu, DateTime now)
    {
        var m = (int)Math.Max(0, (now - tu).TotalMinutes);
        return m < 1 ? "vừa xong" : m < 60 ? $"{m} phút" : $"{m / 60} giờ {m % 60} phút";
    }

    /// <summary>
    /// Gộp các đơn CHƯA THU của một bàn vào đơn cũ nhất để thu một lần. Mỗi dòng món giữ tên người gọi, ghi chú ghép kèm tên.
    /// Đơn bị gộp chuyển <see cref="PosOrderStatus.DaHuy"/> + <see cref="PosOrder.GopVaoId"/> (không tính là đơn hủy). Trả đơn đích.
    /// </summary>
    public static PosOrder Merge(IEnumerable<PosOrder> orders)
    {
        var list = orders.OrderBy(o => o.Id).ToList();
        var dich = list[0];
        if (list.Count == 1) return dich;
        decimal tong = list.Sum(o => o.TongTien), giam = list.Sum(o => o.GiamGia), phu = list.Sum(o => o.PhuThu);
        var lyDoGiam = string.Join(", ", list.Where(o => o.GiamGia > 0).Select(o => o.LyDoGiam).Where(t => t != null).Distinct());
        dich.KhuyenMaiId = list.Select(o => o.KhuyenMaiId).FirstOrDefault(x => x != null);
        dich.TenPhuThu = list.Select(o => o.TenPhuThu).FirstOrDefault(x => x != null);
        var ghiChu = string.Join(" · ", list.Where(o => !string.IsNullOrWhiteSpace(o.GhiChu)).Select(o => o.TenKhach == null ? o.GhiChu : $"{o.TenKhach}: {o.GhiChu}"));
        var ten = string.Join(", ", list.Select(o => o.TenKhach).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.CurrentCultureIgnoreCase));
        var chuaInBep = list.Any(o => o.DaInBepLuc == null);
        var chuaMangRa = list.Any(o => o.PhucVuXongLuc == null);

        dich.NhanDonLuc = list.Select(o => o.NhanDonLuc).Where(t => t != null).Min();
        dich.PhucVuXongLuc = chuaMangRa ? null : list.Max(o => o.PhucVuXongLuc);
        if (chuaInBep) dich.DaInBepLuc = null;     // thà in lại phiếu bếp còn hơn sót món
        dich.InTamTinhLuc = list.Select(o => o.InTamTinhLuc).Where(t => t != null).Min();
        dich.SoDienThoai ??= list.Select(o => o.SoDienThoai).FirstOrDefault(p => p != null);

        foreach (var o in list.Skip(1))
        {
            foreach (var l in o.Lines.ToList())
            {
                o.Lines.Remove(l);
                l.OrderId = dich.Id;
                dich.Lines.Add(l);
            }
            PosPriceRules.Freeze(o, 0, null);
            o.PhuThu = 0;
            o.TenPhuThu = null;
            o.KhuyenMaiId = null;
            o.TongTien = 0;
            o.TrangThai = PosOrderStatus.DaHuy;
            o.GopVaoId = dich.Id;
            o.LyDoHuy = $"Gộp vào hóa đơn {dich.SoHoaDon}";
            o.SoDienThoai = null;
            o.TenKhach = null;
            o.GhiChu = null;
        }
        PosPriceRules.Freeze(dich, giam, Clean(lyDoGiam, PosPriceRules.MaxTen));
        dich.PhuThu = phu;
        dich.TongTien = tong;
        dich.TenKhach = Clean(ten, PosOrder.MaxTenKhachGop);
        dich.GhiChu = Clean(ghiChu, 300);
        return dich;
    }
}
