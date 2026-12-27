using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Data.Security;

/// <summary>
/// Nhân viên trạm cấp mã đặt mật khẩu cho khách tại quầy (kích hoạt / quên mật khẩu).
/// Tài khoản khách dùng chung TOÀN NỀN TẢNG (một SĐT, ví ở nhiều chủ đầu tư) — nếu nhân viên của chủ đầu tư A được đặt
/// mật khẩu cho khách cũng có điểm ở chủ đầu tư B thì A chiếm được ví ở B (đổi quà, liên kết Zalo). Vì vậy chỉ cho cấp
/// tại quầy khi khách CHƯA dùng dịch vụ ở chủ đầu tư nào khác; ngược lại khách tự đặt lại bằng mã OTP gửi về Zalo của chính khách.
/// Nơi ghép (Data) vì phải đọc dữ liệu cả 3 module trên CSDL hệ thống (không lọc chủ đầu tư).
/// </summary>
public static class StaffCustomerReset
{
    public const string BlockedMessage =
        "Khách này còn tích điểm ở đơn vị khác trên nền tảng nên không cấp mật khẩu hay mã liên kết Zalo tại quầy được (để bảo vệ ví của khách). " +
        "Hướng dẫn khách tự đặt: trang Ví điểm → Đăng nhập → \"Đăng nhập bằng mã Zalo\" — mã gửi về Zalo khách đã liên kết. " +
        "Khách chưa liên kết Zalo: nhờ quản trị nền tảng cấp mã.";

    /// <summary>Khách mở tài khoản ở, hoặc có phiếu, điểm, lượt rửa xe hoặc hóa đơn bán hàng ở chủ đầu tư khác <paramref name="tenantId"/>.</summary>
    /// <param name="systemDb">CSDL hệ thống (<see cref="SystemDbFactory.Create"/>) — thấy mọi chủ đầu tư.</param>
    public static async Task<bool> UsedByOtherTenantAsync(AppDbContext systemDb, int customerId, int tenantId, CancellationToken ct = default) =>
        await systemDb.Customers.AnyAsync(c => c.Id == customerId && c.TaoTaiTenantId != null && c.TaoTaiTenantId != tenantId, ct)
        || await systemDb.PointLedgers.AnyAsync(l => l.CustomerId == customerId && l.TenantId != tenantId, ct)
        || await systemDb.MoneyLedgers.AnyAsync(l => l.CustomerId == customerId && l.TenantId != tenantId, ct)
        || await systemDb.PointClaims.AnyAsync(p => p.CustomerId == customerId && p.TenantId != tenantId, ct)
        || await systemDb.CarWashSessions.AnyAsync(w => w.CustomerId == customerId && w.TenantId != tenantId, ct)
        || await systemDb.PosOrders.AnyAsync(o => o.CustomerId == customerId && o.TenantId != tenantId, ct);
}
