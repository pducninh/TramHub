using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Shared;

/// <param name="DaCo">Số này đã có tài khoản từ trước (không sửa gì của tài khoản đó).</param>
public sealed record CustomerSignupResult(Customer? Customer, bool DaCo = false, string? Loi = null);

/// <summary>
/// Mở tài khoản KHÔNG cần phiếu sạc (khách không có xe điện dùng rửa xe, café…): khách tự làm trên Zalo OA hoặc nhân viên tạo tại quầy.
/// CHỈ tạo mới; số đã có tài khoản thì trả lại đúng tài khoản đó, không đổi tên, không cấp quyền gì.
/// </summary>
public static class CustomerSignup
{
    /// <param name="tenantId">Nơi mở tài khoản — chủ trạm này thấy khách ngay cả khi khách chưa dùng dịch vụ nào (null = OA chung).</param>
    public static async Task<CustomerSignupResult> CreateAsync(AppDbContext db, string? soDienThoai, string? hoTen, int? tenantId, CancellationToken ct = default)
    {
        if (TextNormalizer.Phone(soDienThoai) is not { } phone)
            return new(null, Loi: "Số điện thoại chưa đúng (10 chữ số).");
        if (await db.Customers.FirstOrDefaultAsync(c => c.SoDienThoai == phone, ct) is { } co)
            return new(co, DaCo: true);

        var ten = string.IsNullOrWhiteSpace(hoTen) ? null : hoTen.Trim();
        var moi = new Customer { SoDienThoai = phone, HoTen = ten?.Length > 150 ? ten[..150] : ten, TaoTaiTenantId = tenantId };
        db.Customers.Add(moi);
        try
        {
            await db.SaveChangesAsync(ct);
            return new(moi);
        }
        catch (DbUpdateException)
        {
            // Cùng lúc có nơi khác vừa tạo số này.
            db.Entry(moi).State = EntityState.Detached;
            var vuaCo = await db.Customers.FirstOrDefaultAsync(c => c.SoDienThoai == phone, ct);
            if (vuaCo == null) throw;
            return new(vuaCo, DaCo: true);
        }
    }
}
