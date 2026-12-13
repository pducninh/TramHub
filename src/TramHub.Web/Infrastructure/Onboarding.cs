using TramHub.Infrastructure.Data;
using TramHub.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Infrastructure;

/// <summary>Các bước khởi đầu của chủ trạm mới — "xong" tính từ dữ liệu thật, không cần bấm đánh dấu.</summary>
public static class Onboarding
{
    public static async Task<List<OnboardingStep>> StepsAsync(AppDbContext db, int tenantId, CancellationToken ct = default)
    {
        var tenant = await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId, ct);
        var coTram = await db.Stations.AnyAsync(s => s.TenantId == tenantId, ct);
        var coAnh = await db.StationPhotos.AnyAsync(p => db.Stations.Any(s => s.Id == p.StationId && s.TenantId == tenantId), ct);
        var coQua = await db.Rewards.AnyAsync(r => r.TenantId == tenantId, ct);
        var coExcel = await db.ImportBatches.AnyAsync(b => b.TenantId == tenantId, ct);
        var coPhieu = await db.PointClaims.AnyAsync(c => c.TenantId == tenantId, ct);
        var coZalo = !string.IsNullOrWhiteSpace(tenant.ZaloOaUrl) || await db.ZaloOas.AnyAsync(o => o.TenantId == tenantId, ct);

        return new List<OnboardingStep>
        {
            new(OnboardingStepKey.Tram, "Thêm trạm đầu tiên", "Nhập mã trạm (đúng mã trên file Excel V-Green), địa chỉ, giờ mở cửa.", coTram, "/Manage/Tram/Create", "Thêm trạm"),
            new(OnboardingStepKey.AnhTram, "Đăng ảnh trạm", "Vài ảnh mặt tiền, chỗ đỗ, quán café giúp khách dễ tìm và tin tưởng.", coAnh, "/Manage/Tram", "Mở danh sách trạm"),
            new(OnboardingStepKey.QuaTang, "Tạo quà đổi điểm", "VD: 50 điểm đổi 1 ly cà phê, 100 điểm đổi 1 lần rửa xe.", coQua, "/Manage/QuaTang", "Tạo quà"),
            new(OnboardingStepKey.Excel, "Nhập file Excel phiên sạc", "Tải file từ V-Green rồi nhập — hệ thống đối soát và cộng điểm tự động.", coExcel, "/Manage/NhapExcel", "Nhập Excel"),
            new(OnboardingStepKey.QrTichDiem, "Dán mã QR tích điểm tại trạm", "In mã QR ở trang sửa trạm, dán tại trụ sạc. Xong khi có phiếu đầu tiên.", coPhieu, "/Manage/Tram", "Lấy mã QR"),
            new(OnboardingStepKey.Zalo, "Kết nối Zalo OA", "Khách tích điểm, xem điểm, nhận thông báo ngay trong Zalo.", coZalo, "/Manage/ZaloOa", "Kết nối Zalo"),
        };
    }
}
