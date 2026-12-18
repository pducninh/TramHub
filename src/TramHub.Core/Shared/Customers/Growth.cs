namespace TramHub.Core.Shared;

/// <summary>Khách giới thiệu khách: mã, mã tham chiếu bút toán, giới hạn chống lạm dụng.</summary>
public static class ReferralRules
{
    public const int CodeLength = 6;

    /// <summary>Tối đa số lần một khách được thưởng giới thiệu trong một tháng.</summary>
    public const int MaxRewardsPerMonth = 20;

    /// <summary>Chỉ xét thưởng cho khách mới tạo trong vòng này (phiếu đầu tiên phải đến sớm).</summary>
    public const int XetTrongNgay = 90;

    public static readonly int[] MucThuong = [10, 20, 30, 50, 100];

    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string NewCode(Random? rnd = null)
    {
        rnd ??= Random.Shared;
        return new string(Enumerable.Range(0, CodeLength).Select(_ => Alphabet[rnd.Next(Alphabet.Length)]).ToArray());
    }

    public static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = new string(raw.Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        return s.Length == CodeLength && s.All(c => Alphabet.Contains(c)) ? s : null;
    }

    /// <summary>ReferenceId bút toán thưởng: người được giới thiệu / người giới thiệu (mỗi khách mới chỉ thưởng một lần).</summary>
    public static string RefMoi(int customerId) => $"GT-{customerId}-MOI";
    public static string RefNguoiGioiThieu(int customerId) => $"GT-{customerId}-NGT";
}

/// <summary>Đánh giá trạm của khách đã sạc / mua hàng ở trạm (mỗi khách một đánh giá / trạm, sửa được).</summary>
public class StationReview : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public int StationId { get; set; }
    public int CustomerId { get; set; }

    /// <summary>1–5 sao.</summary>
    public int SoSao { get; set; }
    public string? NhanXet { get; set; }
    public DateTime TaoLuc { get; set; } = DateTime.Now;
    public DateTime? SuaLuc { get; set; }

    /// <summary>Chủ đầu tư ẩn khỏi trang công khai (ngôn từ không phù hợp…). Vẫn tính vào điểm trung bình nội bộ.</summary>
    public bool An { get; set; }

    public string? PhanHoi { get; set; }
    public DateTime? PhanHoiLuc { get; set; }

    public Station? Station { get; set; }
}

public static class ReviewRules
{
    public const int MaxNhanXet = 500;

    /// <summary>Hiện điểm trung bình công khai khi có ít nhất bấy nhiêu đánh giá.</summary>
    public const int ToiThieuDeHien = 3;

    public static bool ValidStars(int s) => s is >= 1 and <= 5;

    public static (double TrungBinh, int SoLuong) Summary(IEnumerable<int> stars)
    {
        var list = stars.Where(ValidStars).ToList();
        return list.Count == 0 ? (0, 0) : (Math.Round(list.Average(), 1), list.Count);
    }

    /// <summary>Tên hiển thị công khai: "Anh Nam" → "Nam", không có tên → "Khách ***678".</summary>
    public static string PublicName(string? hoTen, string soDienThoai)
    {
        var last = hoTen?.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return !string.IsNullOrEmpty(last) ? last : "Khách ***" + (soDienThoai.Length >= 3 ? soDienThoai[^3..] : "");
    }
}

/// <summary>Loại thưởng chào mừng khách mới.</summary>
public enum WelcomeBonusKind
{
    /// <summary>Khách đặt mật khẩu ví (kích hoạt tài khoản).</summary>
    KichHoat = 1,
    /// <summary>Khách liên kết Zalo OA với ví (đã xác minh).</summary>
    LienKetZalo = 2,
}

/// <summary>
/// Thưởng chào mừng khách MỚI: kích hoạt ví và liên kết Zalo OA, mỗi loại MỘT lần cho mỗi khách trên toàn nền tảng.
/// Chủ đầu tư nơi khách được cộng điểm thật đầu tiên (sạc / mua hàng) quyết định số điểm — chặn tạo tài khoản ảo lấy thưởng.
/// </summary>
public static class WelcomeBonusRules
{
    /// <summary>Chỉ thưởng khách tạo tài khoản trong vòng này.</summary>
    public const int XetTrongNgay = 90;

    public static readonly int[] MucThuong = [10, 20, 30, 50, 100];

    public static bool ValidLevel(int? diem) => diem == null || MucThuong.Contains(diem.Value);

    public static string Ref(WelcomeBonusKind kind, int customerId) =>
        kind == WelcomeBonusKind.KichHoat ? $"KH-{customerId}" : $"ZL-{customerId}";

    /// <summary>Bút toán thưởng (giới thiệu, chào mừng) — không tính là "điểm thật đầu tiên".</summary>
    public static bool IsBonusRef(string referenceId) =>
        referenceId.StartsWith("GT-") || referenceId.StartsWith("KH-") || referenceId.StartsWith("ZL-");

    public static string Note(WelcomeBonusKind kind) =>
        kind == WelcomeBonusKind.KichHoat ? "Thưởng kích hoạt tài khoản" : "Thưởng liên kết Zalo OA";

    public static int? Points(Tenant t, WelcomeBonusKind kind) =>
        kind == WelcomeBonusKind.KichHoat ? t.ThuongKichHoatDiem : t.ThuongLienKetZaloDiem;
}
