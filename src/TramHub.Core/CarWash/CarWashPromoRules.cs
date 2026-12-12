namespace TramHub.Core.CarWash;

/// <summary>Ngữ cảnh lịch sử của khách hàng để xét đủ điều kiện khuyến mãi (thuần, không phụ thuộc CSDL).</summary>
public sealed class CarWashCustomerPromoContext
{
    public int? CustomerId { get; init; }
    /// <summary>Tổng số lượt rửa đã hoàn thành trước đây của khách tại chủ đầu tư (dùng cho ưu đãi Khách lần đầu).</summary>
    public int TongLuotHoanThanhTruocDay { get; init; }
    /// <summary>Số lượt trả phí/điểm hoàn thành trong tháng dương lịch hiện tại.</summary>
    public int LuotTraPhiThangNay { get; init; }
    /// <summary>Số lượt trả phí/điểm hoàn thành trong 30 ngày gần nhất.</summary>
    public int LuotTraPhi30Ngay { get; init; }
    /// <summary>Số lượt miễn phí đã dùng (hoặc đang chạy) theo từng PromotionId trong tháng dương lịch hiện tại.</summary>
    public Dictionary<int, int> LuotMienPhiDaDungThangNay { get; init; } = new();
    /// <summary>Số lượt miễn phí đã dùng (hoặc đang chạy) theo từng PromotionId trong 30 ngày gần nhất.</summary>
    public Dictionary<int, int> LuotMienPhiDaDung30Ngay { get; init; } = new();
    /// <summary>Số kWh sạc gần đây theo từng mốc giờ (VD: 24h → kWh).</summary>
    public Dictionary<int, decimal> KwhSacTheoSoGio { get; init; } = new();
}

/// <summary>Tiến độ tích lượt hiển thị trên điện thoại khách (VD: 4/5 lần tháng này).</summary>
public sealed record CarWashStampProgress(
    int PromotionId,
    string TenKhuyenMai,
    CarWashPromoCycle ChuKy,
    int DaRua,
    int CanDat,
    int LuotMienPhiSanCo);

/// <summary>Kết quả áp dụng khuyến mãi tốt nhất cho một gói rửa cụ thể.</summary>
public sealed record CarWashPromoEvaluation(
    int? PromotionId,
    string? TenKhuyenMai,
    CarWashPromoType? Loai,
    bool MienPhiHoanToan,
    decimal? GiaGoc,
    decimal? GiaSauGiam,
    decimal SoTienGiam,
    int? DiemGoc,
    int? DiemSauGiam,
    int SoDiemGiam)
{
    public bool CoKhuyenMai => PromotionId != null;

    public static CarWashPromoEvaluation None(CarWashPackage pkg) =>
        new(null, null, null, false, pkg.GiaTien, pkg.GiaTien, 0m, pkg.SoDiem, pkg.SoDiem, 0);
}

/// <summary>Bộ quy tắc xét khuyến mãi thuần cho Rửa xe tự động (Tích lượt, Giờ vàng, Khách lần đầu, Combo Sạc+Rửa).</summary>
public static class CarWashPromoRules
{
    public static string TypeLabel(CarWashPromoType type) => type switch
    {
        CarWashPromoType.TichLuotMienPhi => "Tích lượt tặng miễn phí",
        CarWashPromoType.KhungGioVang => "Khung giờ vàng",
        CarWashPromoType.KhachLanDau => "Khách rửa lần đầu",
        CarWashPromoType.ComboSacRua => "Combo Sạc + Rửa xe",
        _ => type.ToString(),
    };

    public static string CycleLabel(CarWashPromoCycle cycle) => cycle switch
    {
        CarWashPromoCycle.ThangDuongLich => "Tháng dương lịch",
        CarWashPromoCycle.BaMuoiNgayGanNhat => "30 ngày gần nhất",
        _ => cycle.ToString(),
    };

    public static string DiscountLabel(CarWashPromotion p) => p.KieuGiam switch
    {
        CarWashDiscountType.MienPhi => "Miễn phí 100%",
        CarWashDiscountType.PhanTram => $"Giảm {p.GiaTriGiam:0.#}%" + (p.GiamToiDaVnd is > 0 ? $" (tối đa {CarWashRules.FormatMoney(p.GiamToiDaVnd.Value)})" : ""),
        CarWashDiscountType.SoTienCoDinh => $"Giảm {CarWashRules.FormatMoney(p.GiaTriGiam)}",
        _ => "",
    };

    public static DateTime GetCycleStart(CarWashPromoCycle cycle, DateTime now) => cycle switch
    {
        CarWashPromoCycle.ThangDuongLich => new DateTime(now.Year, now.Month, 1),
        CarWashPromoCycle.BaMuoiNgayGanNhat => now.Date.AddDays(-29),
        _ => new DateTime(now.Year, now.Month, 1),
    };

    /// <summary>Tính tiến độ tích lượt: cứ đủ N lượt trả phí/điểm hoàn thành thì nhận 1 lượt miễn phí.</summary>
    public static (int DaRuaTrongChuKy, int LuotMienPhiSanCo) ComputeStampProgress(
        int paidCompletedCount,
        int freeUsedCount,
        int requiredCount)
    {
        if (requiredCount <= 0) return (0, 0);
        var earned = paidCompletedCount / requiredCount;
        var available = Math.Max(0, earned - Math.Max(0, freeUsedCount));
        var progress = available > 0 ? requiredCount : (paidCompletedCount % requiredCount);
        return (progress, available);
    }

    /// <summary>Kiểm tra giờ hiện tại có nằm trong khung giờ vàng (hỗ trợ xuyên nửa đêm, VD 21:00 → 06:00).</summary>
    public static bool IsInTimeWindow(TimeOnly nowTime, TimeOnly? from, TimeOnly? to)
    {
        if (from == null || to == null) return true;
        if (from == to) return true;
        return from < to
            ? nowTime >= from && nowTime < to
            : nowTime >= from || nowTime < to;
    }

    public static bool IsActiveAt(CarWashPromotion p, DateTime now)
    {
        if (!p.DangBat) return false;
        if (p.TuNgay.HasValue && now.Date < p.TuNgay.Value.Date) return false;
        if (p.DenNgay.HasValue && now.Date > p.DenNgay.Value.Date) return false;
        return true;
    }

    public static List<CarWashStampProgress> GetStampProgressList(
        IEnumerable<CarWashPromotion> promotions,
        int? stationId,
        CarWashCustomerPromoContext ctx,
        DateTime now)
    {
        var result = new List<CarWashStampProgress>();
        foreach (var p in promotions.Where(x => x.Loai == CarWashPromoType.TichLuotMienPhi && IsActiveAt(x, now)))
        {
            if (p.StationId != null && stationId != null && p.StationId != stationId) continue;
            var req = Math.Max(1, p.SoLuotYeuCau);
            if (ctx.CustomerId == null)
            {
                result.Add(new CarWashStampProgress(p.Id, p.Ten, p.ChuKyTichLuot, 0, req, 0));
                continue;
            }
            var paid = p.ChuKyTichLuot == CarWashPromoCycle.ThangDuongLich ? ctx.LuotTraPhiThangNay : ctx.LuotTraPhi30Ngay;
            var usedMap = p.ChuKyTichLuot == CarWashPromoCycle.ThangDuongLich ? ctx.LuotMienPhiDaDungThangNay : ctx.LuotMienPhiDaDung30Ngay;
            var used = usedMap.GetValueOrDefault(p.Id, 0);
            var (daRua, freeAvail) = ComputeStampProgress(paid, used, req);
            result.Add(new CarWashStampProgress(p.Id, p.Ten, p.ChuKyTichLuot, daRua, req, freeAvail));
        }
        return result;
    }

    /// <summary>Đánh giá toàn bộ khuyến mãi đang bật và chọn ra 1 khuyến mãi có lợi nhất cho khách trên gói rửa này.</summary>
    public static CarWashPromoEvaluation EvaluateBest(
        IEnumerable<CarWashPromotion> promotions,
        CarWashPackage pkg,
        int stationId,
        CarWashCustomerPromoContext ctx,
        DateTime now)
    {
        CarWashPromoEvaluation? best = null;
        int bestPriority = int.MinValue;

        foreach (var p in promotions)
        {
            if (!IsActiveAt(p, now)) continue;
            if (p.StationId != null && p.StationId != stationId) continue;
            if (p.PackageId != null && p.PackageId != pkg.Id) continue;
            if (!IsEligible(p, pkg, ctx, now)) continue;

            var eval = ComputeDiscount(p, pkg);
            if (!eval.CoKhuyenMai) continue;

            if (best == null || IsBetter(eval, p.UuTien, best, bestPriority))
            {
                best = eval;
                bestPriority = p.UuTien;
            }
        }

        return best ?? CarWashPromoEvaluation.None(pkg);
    }

    private static bool IsEligible(CarWashPromotion p, CarWashPackage pkg, CarWashCustomerPromoContext ctx, DateTime now)
    {
        switch (p.Loai)
        {
            case CarWashPromoType.TichLuotMienPhi:
            {
                if (ctx.CustomerId == null) return false;
                if (p.GiamToiDaVnd is > 0 && pkg.GiaTien is decimal gt && gt > p.GiamToiDaVnd.Value && p.KieuGiam == CarWashDiscountType.MienPhi)
                    return false;
                var req = Math.Max(1, p.SoLuotYeuCau);
                var paid = p.ChuKyTichLuot == CarWashPromoCycle.ThangDuongLich ? ctx.LuotTraPhiThangNay : ctx.LuotTraPhi30Ngay;
                var usedMap = p.ChuKyTichLuot == CarWashPromoCycle.ThangDuongLich ? ctx.LuotMienPhiDaDungThangNay : ctx.LuotMienPhiDaDung30Ngay;
                var used = usedMap.GetValueOrDefault(p.Id, 0);
                var (_, freeAvail) = ComputeStampProgress(paid, used, req);
                return freeAvail > 0;
            }
            case CarWashPromoType.KhungGioVang:
                return IsInTimeWindow(TimeOnly.FromDateTime(now), p.TuGio, p.DenGio);

            case CarWashPromoType.KhachLanDau:
                return ctx.CustomerId != null && ctx.TongLuotHoanThanhTruocDay == 0;

            case CarWashPromoType.ComboSacRua:
            {
                if (ctx.CustomerId == null) return false;
                var minKwh = p.SacToiThieuKwh ?? 0m;
                var hours = Math.Clamp(p.SacTrongSoGio, 1, 168);
                var charged = ctx.KwhSacTheoSoGio.GetValueOrDefault(hours, 0m);
                return charged > 0 && charged >= minKwh;
            }
            default:
                return false;
        }
    }

    private static CarWashPromoEvaluation ComputeDiscount(CarWashPromotion p, CarWashPackage pkg)
    {
        var origMoney = pkg.GiaTien;
        var origPoints = pkg.SoDiem;

        if (p.KieuGiam == CarWashDiscountType.MienPhi)
        {
            return new CarWashPromoEvaluation(
                p.Id, p.Ten, p.Loai, MienPhiHoanToan: true,
                origMoney, origMoney != null ? 0m : null, origMoney ?? 0m,
                origPoints, origPoints != null ? 0 : null, origPoints ?? 0);
        }

        if (p.KieuGiam == CarWashDiscountType.PhanTram)
        {
            var pct = Math.Clamp(p.GiaTriGiam, 0m, 100m);
            if (pct <= 0) return CarWashPromoEvaluation.None(pkg);

            decimal moneyDisc = 0m;
            decimal? finalMoney = origMoney;
            if (origMoney is > 0)
            {
                moneyDisc = Math.Round(origMoney.Value * pct / 100m, 0, MidpointRounding.AwayFromZero);
                if (p.GiamToiDaVnd is > 0) moneyDisc = Math.Min(moneyDisc, p.GiamToiDaVnd.Value);
                moneyDisc = Math.Min(moneyDisc, origMoney.Value);
                finalMoney = origMoney.Value - moneyDisc;
            }

            int ptsDisc = 0;
            int? finalPts = origPoints;
            if (origPoints is > 0)
            {
                ptsDisc = (int)Math.Round(origPoints.Value * pct / 100m, 0, MidpointRounding.AwayFromZero);
                ptsDisc = Math.Min(ptsDisc, origPoints.Value);
                finalPts = origPoints.Value - ptsDisc;
            }

            var isFree = (finalMoney == null || finalMoney == 0m) && (finalPts == null || finalPts == 0);
            if (moneyDisc == 0 && ptsDisc == 0 && !isFree) return CarWashPromoEvaluation.None(pkg);

            return new CarWashPromoEvaluation(
                p.Id, p.Ten, p.Loai, isFree,
                origMoney, finalMoney, moneyDisc,
                origPoints, finalPts, ptsDisc);
        }

        // Giảm số tiền cố định (VNĐ)
        if (p.KieuGiam == CarWashDiscountType.SoTienCoDinh && p.GiaTriGiam > 0 && origMoney is > 0)
        {
            var moneyDisc = Math.Min(Math.Round(p.GiaTriGiam, 0, MidpointRounding.AwayFromZero), origMoney.Value);
            var finalMoney = origMoney.Value - moneyDisc;
            var isFree = finalMoney == 0m;
            return new CarWashPromoEvaluation(
                p.Id, p.Ten, p.Loai, isFree,
                origMoney, finalMoney, moneyDisc,
                origPoints, origPoints, 0);
        }

        return CarWashPromoEvaluation.None(pkg);
    }

    private static bool IsBetter(CarWashPromoEvaluation candidate, int candPrio, CarWashPromoEvaluation current, int currPrio)
    {
        if (candidate.MienPhiHoanToan != current.MienPhiHoanToan) return candidate.MienPhiHoanToan;
        if (candidate.SoTienGiam != current.SoTienGiam) return candidate.SoTienGiam > current.SoTienGiam;
        if (candidate.SoDiemGiam != current.SoDiemGiam) return candidate.SoDiemGiam > current.SoDiemGiam;
        return candPrio > currPrio;
    }
}
