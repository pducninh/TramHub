using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Data.Security;

namespace TramHub.Infrastructure.Channels.Zalo;

public enum WalletProofStatus
{
    DuDieuKien,
    /// <summary>Phiếu mở ví chưa được đối soát — thử lại sau.</summary>
    ChoDoiSoat,
    /// <summary>Không tự xác minh được (không nói rõ lý do cho người nhắn) → nhờ nhân viên.</summary>
    CanNhanVien,
}

public sealed record WalletProofClaim(string MaPhien, DateTime Ngay);

public sealed record WalletProofPlan(WalletProofStatus Status, int CustomerId, IReadOnlyList<WalletProofClaim> Phien);

/// <summary>
/// Khách tự chứng minh là chủ ví bằng ảnh phiên sạc cũ (lịch sử sạc nằm trong ứng dụng VinFast của chủ xe).
/// BẮT BUỘC phiếu đã MỞ ví, kèm phiếu được cộng điểm kế tiếp (nếu có): ai cũng gửi phiếu của mình vào số người khác được,
/// nên phiếu bất kỳ không chứng minh được gì — phiếu mở ví thì không chen vào trước được.
/// </summary>
public static class ZaloWalletProof
{
    public const int SoPhien = 2;
    private static readonly TimeSpan MoViTrong = TimeSpan.FromMinutes(5);

    public static async Task<WalletProofPlan> PlanAsync(AppDbContext systemDb, string phone, CancellationToken ct = default)
    {
        var no = new WalletProofPlan(WalletProofStatus.CanNhanVien, 0, []);
        var cus = await systemDb.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.SoDienThoai == phone, ct);
        // Đã có mật khẩu hoặc Zalo khác đang giữ ví: tự thay bằng ảnh là chiếm ví → chỉ nhân viên xử lý.
        if (cus == null || !cus.DangHoatDong || cus.DaKichHoat) return no;
        if (await systemDb.ZaloFollowers.AnyAsync(f => f.CustomerId == cus.Id, ct)) return no;

        var first = await systemDb.PointClaims.AsNoTracking().Where(p => p.CustomerId == cus.Id).OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
        if (first == null || (first.NgayGui - cus.NgayTao).Duration() > MoViTrong) return no;   // ví mở từ dịch vụ khác
        // Nhân viên trạm xem được mã phiên → ví dùng ở nhiều chủ đầu tư không tự xác minh cách này.
        if (await StaffCustomerReset.UsedByOtherTenantAsync(systemDb, cus.Id, first.TenantId, ct)) return no;
        if (first.TrangThai is ClaimStatus.ChoDoiSoat or ClaimStatus.CanXemLai) return no with { Status = WalletProofStatus.ChoDoiSoat };
        if (first.TrangThai != ClaimStatus.DaXacNhan) return no;

        var list = await systemDb.PointClaims.AsNoTracking()
            .Where(p => p.CustomerId == cus.Id && p.TrangThai == ClaimStatus.DaXacNhan)
            .OrderBy(p => p.Id).Take(SoPhien)
            .Select(p => new WalletProofClaim(p.MaPhien, p.BatDauTheoMa)).ToListAsync(ct);
        return new WalletProofPlan(WalletProofStatus.DuDieuKien, cus.Id, list);
    }
}
