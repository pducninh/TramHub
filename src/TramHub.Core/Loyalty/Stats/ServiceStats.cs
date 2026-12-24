namespace TramHub.Core.Loyalty;

public sealed record RewardCategoryStat(RewardCategory Loai, int LuotDoi, int Diem, int DaDung, int ConHan)
{
    public string Nhan => RewardCategories.Label(Loai);
    public string Icon => RewardCategories.Icon(Loai);
    public string Mau => RewardCategories.Color(Loai);

    /// <summary>Mã đã dùng / mã đã hết vòng đời (đã dùng + hết hạn) — mã còn hạn chưa tính.</summary>
    public double TyLeDungPhanTram => DaDung + HetHan == 0 ? 0 : Math.Round(100d * DaDung / (DaDung + HetHan), 1);
    public int HetHan => Math.Max(0, LuotDoi - DaDung - ConHan);
}

public sealed record TopRewardStat(string TenQua, RewardCategory Loai, int LuotDoi, int DaDung);

public sealed record WaitBucketStat(string Nhan, int NgayKhach, int NgayKhachDungThem)
{
    public double TyLePhanTram => NgayKhach == 0 ? 0 : Math.Round(100d * NgayKhachDungThem / NgayKhach, 1);
}

public sealed class ServiceStatsReport
{
    public int TongPhien { get; init; }
    public List<RewardCategoryStat> TheoLoai { get; init; } = new();
    public List<TopRewardStat> TopQua { get; init; } = new();
    public int TongLuotDoi => TheoLoai.Sum(x => x.LuotDoi);
    public int TongDiemDoi => TheoLoai.Sum(x => x.Diem);
    public int TongDaDung => TheoLoai.Sum(x => x.DaDung);
    public int TongConHan => TheoLoai.Sum(x => x.ConHan);
    public double TyLeDungMaPhanTram
    {
        get
        {
            var done = TheoLoai.Sum(x => x.DaDung + x.HetHan);
            return done == 0 ? 0 : Math.Round(100d * TongDaDung / done, 1);
        }
    }

    /// <summary>Chủ đầu tư có bật module rửa xe (có số liệu doanh thu thật).</summary>
    public bool CoRuaXe { get; init; }
    public int LuotRuaXe { get; init; }
    public decimal DoanhThuRuaXe { get; init; }
    public decimal DoanhThuThemMoiPhien => TongPhien == 0 ? 0 : Math.Round(DoanhThuRuaXe / TongPhien, 0);

    /// <summary>Lượt "khách × ngày" có sạc (phiếu đã xác minh) và trong số đó có dùng thêm dịch vụ cùng ngày.</summary>
    public int NgayKhachSac { get; init; }
    public int NgayKhachDungThem { get; init; }
    public double TyLeDungThemPhanTram => NgayKhachSac == 0 ? 0 : Math.Round(100d * NgayKhachDungThem / NgayKhachSac, 1);
    public List<WaitBucketStat> TheoThoiGianCho { get; init; } = new();
    public List<InsightNote> GoiY { get; init; } = new();
}

/// <summary>
/// Dịch vụ kèm theo trạm dừng nghỉ: khách đổi điểm sang loại quà nào, tỷ lệ dùng mã, rửa xe,
/// và tỷ lệ khách vừa sạc vừa dùng thêm dịch vụ trong cùng ngày (chỉ đo được với khách có tích điểm).
/// </summary>
public static class ServiceStats
{
    public static readonly (string Nhan, double Tu, double Den)[] KhungCho =
    [
        ("Dưới 20 phút", 0, 20),
        ("20–40 phút", 20, 40),
        ("40–60 phút", 40, 60),
        ("Trên 60 phút", 60, double.MaxValue),
    ];

    public static ServiceStatsReport Build(
        DateTime tuNgay,
        DateTime denNgay,
        int tongPhien,
        IReadOnlyList<RedemptionStatRow> doiQua,
        IReadOnlyList<ExtraServiceRow> dichVuTraTien,
        bool coRuaXe,
        IReadOnlyList<LoyaltyClaimRow> claimsTrongKy)
    {
        var from = tuNgay.Date;
        var to = denNgay.Date < from ? from : denNgay.Date;
        bool InRange(DateTime d) => d.Date >= from && d.Date <= to;

        var redemptions = doiQua.Where(r => r.TrangThai != RedemptionStatus.Huy && InRange(r.NgayDoi)).ToList();
        var theoLoai = redemptions
            .GroupBy(r => r.Loai)
            .Select(g => new RewardCategoryStat(g.Key, g.Count(), g.Sum(x => x.SoDiem),
                g.Count(x => x.TrangThai == RedemptionStatus.DaDung),
                g.Count(x => x.TrangThai == RedemptionStatus.ChuaDung)))
            .OrderByDescending(x => x.LuotDoi)
            .ToList();
        var topQua = redemptions
            .GroupBy(r => (r.TenQua, r.Loai))
            .Select(g => new TopRewardStat(g.Key.TenQua, g.Key.Loai, g.Count(), g.Count(x => x.TrangThai == RedemptionStatus.DaDung)))
            .OrderByDescending(x => x.LuotDoi)
            .Take(8)
            .ToList();

        var services = dichVuTraTien.Where(s => InRange(s.ThoiGian)).ToList();

        // Dùng thêm trong ngày = dùng mã quà (bất kỳ lúc đổi) hoặc có lượt dịch vụ trả tiền cùng ngày.
        var extraDays = new HashSet<(int, DateTime)>();
        foreach (var r in doiQua.Where(r => r.TrangThai == RedemptionStatus.DaDung && r.DungLuc != null))
            extraDays.Add((r.CustomerId, r.DungLuc!.Value.Date));
        foreach (var s in dichVuTraTien.Where(s => s.CustomerId != null))
            extraDays.Add((s.CustomerId!.Value, s.ThoiGian.Date));

        var chargeDays = claimsTrongKy
            .Where(c => InRange(c.Ngay))
            .GroupBy(c => (c.CustomerId, c.Ngay.Date))
            .Select(g => (Key: g.Key, Phut: g.Max(x => x.PhutSac)))
            .ToList();
        // Khách sạc lúc gần nửa đêm hay dùng dịch vụ hôm sau → tính cả ngày kế tiếp.
        bool Extra((int CustomerId, DateTime Date) k) =>
            extraDays.Contains((k.CustomerId, k.Date)) || extraDays.Contains((k.CustomerId, k.Date.AddDays(1)));

        var buckets = KhungCho.Select(b =>
        {
            var inB = chargeDays.Where(x => x.Phut is double m && m >= b.Tu && m < b.Den).ToList();
            return new WaitBucketStat(b.Nhan, inB.Count, inB.Count(x => Extra(x.Key)));
        }).ToList();

        var report = new ServiceStatsReport
        {
            TongPhien = tongPhien,
            TheoLoai = theoLoai,
            TopQua = topQua,
            CoRuaXe = coRuaXe,
            LuotRuaXe = services.Count,
            DoanhThuRuaXe = services.Sum(s => s.DoanhThu),
            NgayKhachSac = chargeDays.Count,
            NgayKhachDungThem = chargeDays.Count(x => Extra(x.Key)),
            TheoThoiGianCho = buckets,
        };
        report.GoiY.AddRange(Insights(report));
        return report;
    }

    private static IEnumerable<InsightNote> Insights(ServiceStatsReport r)
    {
        if (r.TheoLoai.Count > 0 && r.TheoLoai.All(x => x.Loai == RewardCategory.Khac))
            yield return new("tb", "Các quà chưa được phân loại. Vào Quà → Sửa, chọn loại (rửa xe, cà phê, nước uống...) để thống kê đúng.");
        if (r.TongLuotDoi >= 10 && r.TyLeDungMaPhanTram < 60)
            yield return new("cao", $"Chỉ {r.TyLeDungMaPhanTram:0.#}% mã đổi được dùng. Kiểm tra quầy phục vụ có dễ tìm, nhân viên có quét mã nhanh không; nhắc khách qua Zalo trước khi mã hết hạn.");
        var best = r.TheoThoiGianCho.Where(b => b.NgayKhach >= 5).OrderByDescending(b => b.TyLePhanTram).FirstOrDefault();
        if (best != null && best.TyLePhanTram > 0)
            yield return new("tot", $"Khách chờ sạc {best.Nhan.ToLowerInvariant()} dùng thêm dịch vụ nhiều nhất ({best.TyLePhanTram:0.#}%). Ưu tiên mời đồ uống / rửa xe cho nhóm này ngay khi cắm sạc.");
        if (r.NgayKhachSac >= 10 && r.TyLeDungThemPhanTram < 15)
            yield return new("tb", $"Chỉ {r.TyLeDungThemPhanTram:0.#}% lượt khách sạc có dùng thêm dịch vụ. Thử combo \"sạc + cà phê\" hoặc tặng điểm khi mua kèm.");
    }
}
