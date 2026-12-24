namespace TramHub.Core.Shared.Wallet;

/// <summary>
/// Hết hạn điểm theo nguyên tắc "vào trước ra trước": điểm cộng trước mốc hạn mà khách chưa tiêu hết thì hết hạn.
/// Điểm đã trừ (đổi quà, hết hạn lần trước…) coi như tiêu từ điểm cũ nhất trước.
/// </summary>
public static class PointExpiryRules
{
    public const int SoNgayBaoTruoc = 30;

    /// <param name="entries">Mọi bút toán của ví (thời gian, số điểm có dấu).</param>
    /// <param name="cutoff">Điểm cộng TRƯỚC thời điểm này đã quá hạn.</param>
    /// <returns>Số điểm phải trừ hết hạn bây giờ (≥ 0, không vượt số dư).</returns>
    public static int Expired(IEnumerable<(DateTime ThoiGian, int SoDiem)> entries, DateTime cutoff)
    {
        var list = entries.ToList();
        var congCu = list.Where(e => e.SoDiem > 0 && e.ThoiGian < cutoff).Sum(e => e.SoDiem);
        var daTru = -list.Where(e => e.SoDiem < 0).Sum(e => e.SoDiem);
        var soDu = list.Sum(e => e.SoDiem);
        return Math.Max(0, Math.Min(congCu - daTru, soDu));
    }

    /// <summary>Điểm sẽ hết hạn trong <paramref name="soNgay"/> ngày tới (chưa tính phần đã hết hạn hôm nay).</summary>
    public static int ExpiringSoon(IEnumerable<(DateTime ThoiGian, int SoDiem)> entries, DateTime now, int hanThang, int soNgay = SoNgayBaoTruoc)
    {
        var list = entries.ToList();
        var cutoff = now.AddMonths(-hanThang);
        return Math.Max(0, Expired(list, cutoff.AddDays(soNgay)) - Expired(list, cutoff));
    }

    public static string Reference(int customerId, DateTime ngay) => $"HH-{customerId}-{ngay:yyyyMMdd}";
}

public enum MemberTier
{
    Dong = 0,
    Bac = 1,
    Vang = 2,
    KimCuong = 3,
}

/// <summary>Hạng thành viên theo điểm TÍCH ĐƯỢC trong 12 tháng gần nhất (không trừ điểm đã đổi) tại một chủ đầu tư.</summary>
public static class MemberTiers
{
    public static readonly IReadOnlyList<(MemberTier Hang, int TuDiem)> Muc =
    [
        (MemberTier.Dong, 0),
        (MemberTier.Bac, 100),
        (MemberTier.Vang, 500),
        (MemberTier.KimCuong, 1500),
    ];

    public static MemberTier Of(int diem12Thang) => Muc.Last(m => diem12Thang >= m.TuDiem).Hang;

    /// <summary>Hạng kế tiếp và số điểm còn thiếu (null khi đã cao nhất).</summary>
    public static (MemberTier Hang, int ConThieu)? Next(int diem12Thang)
    {
        var next = Muc.FirstOrDefault(m => m.TuDiem > diem12Thang);
        return next.TuDiem > diem12Thang ? (next.Hang, next.TuDiem - diem12Thang) : null;
    }

    public static string Label(MemberTier h) => h switch
    {
        MemberTier.Dong => "Đồng",
        MemberTier.Bac => "Bạc",
        MemberTier.Vang => "Vàng",
        MemberTier.KimCuong => "Kim cương",
        _ => h.ToString(),
    };

    public static string Badge(MemberTier h) => h switch
    {
        MemberTier.KimCuong => "text-bg-info",
        MemberTier.Vang => "text-bg-warning",
        MemberTier.Bac => "text-bg-secondary",
        _ => "text-bg-light border",
    };
}
