using System.Globalization;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;

namespace TramHub.Core.Loyalty;

/// <summary>Cấu hình của chủ đầu tư quyết định câu chữ trong thể lệ.</summary>
public sealed record ProgramTermsInput
{
    public int? HanDiemThang { get; init; }
    public int? ThuongGioiThieu { get; init; }
    public int? ThuongKichHoat { get; init; }
    public int? ThuongLienKetZalo { get; init; }

    /// <summary>Zalo OA đã kết nối (khách gửi ảnh, liên kết được thật).</summary>
    public bool CoZalo { get; init; }
    public bool CoQua { get; init; }
    public LeaderboardMode XepHang { get; init; }
    public string? GiaiThuongXepHang { get; init; }
}

public sealed record TermsSection(string Id, string TieuDe, IReadOnlyList<string> Y);

/// <summary>Một dòng trong bảng mức điểm của thể lệ.</summary>
public sealed record TermsRate(string Ten, string PhamVi, decimal Diem)
{
    public string DiemText => Diem.ToString("0.##", ProgramTerms.Vn) + " điểm/kWh";
}

/// <summary>
/// Thể lệ tích điểm tự dựng từ cấu hình của chủ đầu tư — trang /the-le và bản in dùng chung, chủ trạm không phải soạn.
/// Con số lấy từ hằng số / cấu hình mà hệ thống dùng để tính thật, không viết cứng.
/// </summary>
public static class ProgramTerms
{
    internal static readonly CultureInfo Vn = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>
    /// Bảng mức điểm theo đúng thứ tự hệ thống xét (<see cref="PointRules.ThuTuXet"/>), dòng cuối là mức mặc định.
    /// <paramref name="tram"/>: trạm công khai (Id → tên); mức riêng của trạm ngoài danh sách thì không hiện.
    /// </summary>
    public static List<TermsRate> Rates(IEnumerable<PointRateRule> rules, IReadOnlyDictionary<int, string> tram, DateTime homNay)
    {
        var hien = PointRules.ThuTuXet(rules.Where(r => r.DangBat && r.DiemMoiKwh > 0 && !PointRates.DaKetThuc(r, homNay)
                && (r.StationId == null || tram.ContainsKey(r.StationId.Value))))
            .Select(r => new TermsRate(
                string.IsNullOrWhiteSpace(r.Ten) ? "Khung giờ" : r.Ten,
                (r.StationId is int id ? $"Riêng {tram[id]}, " : "") + PointRates.PhamVi(r, homNay),
                r.DiemMoiKwh)).ToList();
        hien.Add(hien.Count == 0
            ? new TermsRate("Mọi lượt sạc", "cả ngày, mọi loại trụ", PointRules.DefaultRate)
            : new TermsRate("Còn lại", "ngoài các mức trên", PointRules.DefaultRate));
        return hien;
    }

    public static List<TermsSection> Sections(ProgramTermsInput x)
    {
        var ds = new List<TermsSection>
        {
            new("cach-tinh", "Cách tính điểm",
            [
                $"Điểm tính theo số kWh và giờ sạc trong dữ liệu của trạm, làm tròn xuống. Ví dụ sạc 25,7 kWh ở mức 1 điểm/kWh được {PointRules.FromKwh(25.7m)} điểm.",
                "Lượt sạc kéo dài qua nhiều mức điểm thì chia theo số phút ở từng mức. Cùng lúc khớp nhiều mức thì tính theo mức nằm trên trong bảng.",
                "Lượt sạc được miễn phí vẫn tích điểm.",
                "Khi trạm đổi mức điểm, lượt sạc trước ngày đổi vẫn tính theo mức cũ.",
            ]),
            new("phieu-hop-le", "Ảnh được nhận khi",
            [
                "Chụp thẳng màn hình chi tiết phiên sạc trong ứng dụng VinFast, thấy rõ ngày giờ, tên trạm, mã dịch vụ và số kWh.",
                $"Gửi trong {ClaimRules.HanGuiNgay} ngày kể từ lúc bắt đầu sạc.",
                "Sạc tại một trạm trong mục \"Trạm áp dụng\" bên dưới.",
                "Mỗi lượt sạc chỉ tích điểm một lần, cho một số điện thoại.",
            ]),
            new("xem-lai", "Khi ảnh cần xem lại hoặc bị từ chối",
            [
                "Số liệu trên ảnh bị thiếu hoặc khác với dữ liệu của trạm: nhân viên xem lại trước khi cộng điểm.",
                $"Gửi quá {ClaimRules.SoPhieuToiDaMoiNgay} ảnh trong một ngày: các ảnh sau cũng chờ nhân viên xem lại.",
                "Không đọc được mã dịch vụ, gửi quá hạn, ảnh bị chỉnh sửa hoặc lượt sạc đã tích điểm: không được cộng điểm.",
            ]),
        };

        var doi = new List<string>();
        if (x.CoQua)
        {
            doi.Add(x.CoZalo
                ? "Đổi quà ngay trên Zalo đã liên kết, hoặc trong ví trên web sau khi kích hoạt. Kích hoạt một lần, miễn phí."
                : "Kích hoạt ví một lần trước khi đổi quà, miễn phí.");
            doi.Add("Đổi quà xong bạn nhận một mã. Đưa mã cho nhân viên để nhận quà trong thời hạn ghi trên mã.");
            doi.Add("Mã quá hạn mà chưa dùng thì điểm được trả lại ví.");
        }
        doi.Add(x.HanDiemThang is int han and > 0
            ? $"Điểm có hạn {han} tháng kể từ ngày được cộng. Điểm cũ được dùng trước."
            : "Điểm hiện không có hạn dùng.");
        doi.Add("Điểm chỉ dùng tại các trạm trong thể lệ này, không quy đổi ra tiền mặt.");
        doi.Add("Hạng thành viên xét theo điểm tích được trong 12 tháng gần nhất: "
            + string.Join(", ", MemberTiers.Muc.Where(m => m.TuDiem > 0).Select(m => $"{MemberTiers.Label(m.Hang)} từ {m.TuDiem.ToString("N0", Vn)}")) + " điểm.");
        ds.Add(new("dung-diem", x.CoQua ? "Đổi quà và hạn điểm" : "Dùng điểm", doi));

        var thuong = new List<string>();
        if (x.ThuongKichHoat is int kh and > 0) thuong.Add($"Kích hoạt ví lần đầu: thưởng {kh.ToString("N0", Vn)} điểm.");
        if (x.CoZalo && x.ThuongLienKetZalo is int zl and > 0) thuong.Add($"Liên kết Zalo lần đầu: thưởng {zl.ToString("N0", Vn)} điểm.");
        if (x.ThuongGioiThieu is int gt and > 0)
            thuong.Add($"Giới thiệu bạn mới: mỗi người được {gt.ToString("N0", Vn)} điểm khi bạn mới có điểm sạc hoặc mua hàng đầu tiên tại đây. Người giới thiệu được thưởng tối đa {ReferralRules.MaxRewardsPerMonth} lần mỗi tháng.");
        if (thuong.Count > 0)
        {
            thuong.Add($"Thưởng dành cho khách mới mở tài khoản trong {WelcomeBonusRules.XetTrongNgay} ngày và có điểm sạc hoặc mua hàng đầu tiên tại đây. Mỗi khách nhận một lần cho mỗi loại thưởng.");
            ds.Add(new("thuong", "Thưởng thêm", thuong));
        }
        if (x.XepHang != LeaderboardMode.Tat)
        {
            var hang = LeaderboardRules.Rules(x.XepHang);
            if (!string.IsNullOrWhiteSpace(x.GiaiThuongXepHang)) hang.Insert(0, "Giải thưởng: " + x.GiaiThuongXepHang.Trim());
            ds.Add(new("xep-hang", "Bảng xếp hạng tháng", hang));
        }
        return ds;
    }
}
