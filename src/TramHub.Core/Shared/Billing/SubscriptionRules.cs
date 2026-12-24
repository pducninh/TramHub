namespace TramHub.Core.Shared.Billing;

/// <summary>Vòng đời gói của chủ đầu tư (tính thuần từ ngày hết hạn).</summary>
public enum TenantLifecycle
{
    /// <summary>Không đặt hạn (nội bộ / thử nghiệm).</summary>
    KhongGioiHan = 0,
    DungThu = 1,
    HoatDong = 2,
    /// <summary>Quá hạn ≤ 7 ngày: vẫn đủ chức năng, nhắc mỗi ngày.</summary>
    AnHan = 3,
    /// <summary>Quá hạn 8–97 ngày: chỉ xem; khách vẫn gửi phiếu, tạm dừng đổi quà mới.</summary>
    ChiXem = 4,
    /// <summary>Quá hạn &gt; 97 ngày: ẩn trạm, dừng nhận phiếu, chỉ đăng nhập để thanh toán.</summary>
    TamNgung = 5,
}

/// <summary>Quyền của chủ đầu tư theo vòng đời gói.</summary>
public sealed record TenantAccess(TenantLifecycle TrangThai, DateTime? HetHan, int? SoNgayConLai, int? SoNgayQuaHan)
{
    /// <summary>Đang mở tạm nhờ ảnh chuyển khoản (đến hết ngày này) — gói thật vẫn quá hạn.</summary>
    public DateTime? TamKichHoatDen { get; init; }
    public bool LaTamKichHoat => TamKichHoatDen != null;

    /// <summary>Chủ đầu tư / nhân viên được thêm, sửa, nhập dữ liệu.</summary>
    public bool ChoGhi => TrangThai is TenantLifecycle.KhongGioiHan or TenantLifecycle.DungThu or TenantLifecycle.HoatDong or TenantLifecycle.AnHan;

    /// <summary>Khách được đổi quà mới / dùng dịch vụ trả bằng điểm (mã đã cấp vẫn xác nhận được ở mọi trạng thái trừ tạm ngưng).</summary>
    public bool ChoDichVu => ChoGhi;

    /// <summary>Khách vẫn gửi phiếu tích điểm (điểm ghi nhận, chờ đối soát).</summary>
    public bool ChoNhanPhieu => TrangThai != TenantLifecycle.TamNgung;

    public bool HienCongKhai => TrangThai != TenantLifecycle.TamNgung;

    /// <summary>Số ngày ân hạn còn lại (chỉ có nghĩa khi <see cref="TenantLifecycle.AnHan"/>).</summary>
    public int SoNgayAnHanConLai => Math.Max(0, SubscriptionRules.SoNgayAnHan - (SoNgayQuaHan ?? 0));

    /// <summary>Ngày cuối cùng được xem dữ liệu trước khi tạm ngưng.</summary>
    public DateTime? ChiXemDen => HetHan?.AddDays(SubscriptionRules.SoNgayAnHan + SubscriptionRules.SoNgayChiXem);

    /// <summary>Hiện banner nhắc trong trang quản lý.</summary>
    public bool CanNhac => TrangThai switch
    {
        TenantLifecycle.DungThu or TenantLifecycle.HoatDong => SoNgayConLai <= SubscriptionRules.SoNgayNhacTruoc,
        TenantLifecycle.KhongGioiHan => false,
        _ => true,
    };
}

public static class SubscriptionRules
{
    public const int SoNgayAnHan = 7;
    public const int SoNgayChiXem = 90;
    public const int SoNgayNhacTruoc = 15;
    public const int SoNgayGiaHanDungThu = 15;

    /// <summary><paramref name="hetHan"/> là NGÀY CUỐI còn dùng được (tính trọn ngày).</summary>
    public static TenantAccess Evaluate(DateTime? hetHan, bool laDungThu, DateTime today)
    {
        if (hetHan is not DateTime h) return new(TenantLifecycle.KhongGioiHan, null, null, null);
        h = h.Date;
        today = today.Date;
        var d = (h - today).Days;
        if (d >= 0) return new(laDungThu ? TenantLifecycle.DungThu : TenantLifecycle.HoatDong, h, d, null);
        var qua = -d;
        var state = qua <= SoNgayAnHan ? TenantLifecycle.AnHan
            : qua <= SoNgayAnHan + SoNgayChiXem ? TenantLifecycle.ChiXem
            : TenantLifecycle.TamNgung;
        return new(state, h, null, qua);
    }

    public static TenantAccess Evaluate(Tenant t, DateTime now) => Evaluate(t.HetHan, t.LaDungThu, now, t.TamKichHoatDen);

    /// <summary>Gói quá hạn nhưng đang mở tạm (ảnh chuyển khoản khớp, chờ đối soát) → dùng đủ như đang hoạt động đến hết <paramref name="tamKichHoatDen"/>.</summary>
    public static TenantAccess Evaluate(DateTime? hetHan, bool laDungThu, DateTime today, DateTime? tamKichHoatDen)
    {
        var a = Evaluate(hetHan, laDungThu, today);
        if (a.ChoGhi || tamKichHoatDen is not DateTime tam || tam.Date < today.Date) return a;
        return a with { TrangThai = TenantLifecycle.HoatDong, SoNgayConLai = (tam.Date - today.Date).Days, TamKichHoatDen = tam.Date };
    }

    /// <summary>Chủ đầu tư có ngày hết hạn TRƯỚC ngày này là đang tạm ngưng (dùng trong truy vấn SQL).</summary>
    public static DateTime TamNgungNeuHetHanTruoc(DateTime today) => today.Date.AddDays(-(SoNgayAnHan + SoNgayChiXem));

    /// <summary>Ngày bắt đầu kỳ mới: nối tiếp ngày hết hạn nếu còn hạn, ngược lại từ hôm nay.</summary>
    public static DateTime NgayBatDauKyMoi(DateTime? hetHan, DateTime today) =>
        hetHan is DateTime h && h.Date >= today.Date ? h.Date.AddDays(1) : today.Date;

    /// <summary>Ngày hết hạn mới sau khi trả <paramref name="soThang"/> tháng (cùng gói / từ dùng thử: giữ ngày còn lại).</summary>
    public static DateTime HetHanSauGiaHan(DateTime? hetHan, int soThang, DateTime today) =>
        NgayBatDauKyMoi(hetHan, today).AddMonths(soThang).AddDays(-1);

    /// <summary>
    /// Đổi sang gói giá khác khi còn ngày đã trả: quy đổi số ngày còn lại theo tỷ lệ giá (làm tròn xuống),
    /// kỳ mới tính từ hôm nay. VD còn 30 ngày gói 199k → sang gói 399k được 14 ngày.
    /// </summary>
    public static int QuyDoiNgayConLai(int soNgayConLai, decimal giaCu, decimal giaMoi)
    {
        if (soNgayConLai <= 0 || giaCu <= 0) return 0;
        if (giaMoi <= 0) return soNgayConLai;
        return (int)Math.Floor(soNgayConLai * giaCu / giaMoi);
    }

    public static DateTime HetHanDungThu(DateTime today, int soNgay) => today.Date.AddDays(Math.Max(1, soNgay) - 1);

    /// <summary>Gia hạn thêm N ngày: nối tiếp hạn cũ, hoặc tính từ hôm nay nếu đã quá hạn.</summary>
    public static DateTime CongNgay(DateTime? hetHan, int soNgay, DateTime today)
    {
        var goc = hetHan is DateTime h && h.Date >= today.Date.AddDays(-1) ? h.Date : today.Date.AddDays(-1);
        return goc.AddDays(soNgay);
    }

    /// <summary>Hôm nay có cần nhắc chủ đầu tư qua Zalo không.</summary>
    public static bool NenNhac(TenantAccess a)
    {
        if (a.LaTamKichHoat) return false; // đang chờ đối soát hóa đơn đã chuyển — không nhắc gia hạn
        switch (a.TrangThai)
        {
            case TenantLifecycle.DungThu:
                return a.SoNgayConLai is 7 or 3 or 1 or 0;
            case TenantLifecycle.HoatDong:
                return a.SoNgayConLai is 15 or 7 or 3 or 1 or 0;
            case TenantLifecycle.AnHan:
                return true;
            case TenantLifecycle.ChiXem:
                var sau = a.SoNgayQuaHan!.Value - SoNgayAnHan - 1; // 0 = ngày đầu chỉ xem
                return sau % 30 == 0;
            case TenantLifecycle.TamNgung:
                return a.SoNgayQuaHan == SoNgayAnHan + SoNgayChiXem + 1;
            default:
                return false;
        }
    }

    public static string Label(TenantLifecycle s) => s switch
    {
        TenantLifecycle.KhongGioiHan => "Không giới hạn",
        TenantLifecycle.DungThu => "Dùng thử",
        TenantLifecycle.HoatDong => "Đang hoạt động",
        TenantLifecycle.AnHan => "Ân hạn",
        TenantLifecycle.ChiXem => "Chỉ xem",
        TenantLifecycle.TamNgung => "Tạm ngưng",
        _ => s.ToString(),
    };

    public static string Badge(TenantLifecycle s) => s switch
    {
        TenantLifecycle.DungThu => "text-bg-info",
        TenantLifecycle.HoatDong => "text-bg-success",
        TenantLifecycle.AnHan => "text-bg-warning",
        TenantLifecycle.ChiXem => "text-bg-danger",
        TenantLifecycle.TamNgung => "text-bg-dark",
        _ => "text-bg-secondary",
    };

    /// <summary>Câu mô tả ngắn cho banner / thẻ gói.</summary>
    public static string Describe(TenantAccess a) => a.LaTamKichHoat
        ? $"Gói đang MỞ TẠM đến hết {a.TamKichHoatDen:dd/MM/yyyy} theo ảnh chuyển khoản, chờ nền tảng đối soát tiền về."
        : a.TrangThai switch
    {
        TenantLifecycle.KhongGioiHan => "Gói không giới hạn thời gian.",
        TenantLifecycle.DungThu or TenantLifecycle.HoatDong when a.SoNgayConLai == 0 =>
            $"{(a.TrangThai == TenantLifecycle.DungThu ? "Dùng thử" : "Gói")} hết hạn cuối ngày hôm nay ({a.HetHan:dd/MM/yyyy}).",
        TenantLifecycle.DungThu => $"Dùng thử còn {a.SoNgayConLai} ngày (đến hết {a.HetHan:dd/MM/yyyy}).",
        TenantLifecycle.HoatDong => $"Gói còn {a.SoNgayConLai} ngày (đến hết {a.HetHan:dd/MM/yyyy}).",
        TenantLifecycle.AnHan => $"Gói đã hết hạn ngày {a.HetHan:dd/MM/yyyy}. Còn {a.SoNgayAnHanConLai} ngày ân hạn trước khi chuyển sang chế độ chỉ xem.",
        TenantLifecycle.ChiXem => $"Gói đã hết hạn ngày {a.HetHan:dd/MM/yyyy}: đang ở chế độ CHỈ XEM (khách vẫn gửi phiếu, tạm dừng đổi quà mới). Tạm ngưng sau {a.ChiXemDen:dd/MM/yyyy}.",
        TenantLifecycle.TamNgung => "Gói đã tạm ngưng: trạm ẩn khỏi trang tìm trạm, khách không gửi phiếu được. Dữ liệu vẫn được giữ.",
        _ => "",
    };
}
