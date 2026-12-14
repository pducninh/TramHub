using Microsoft.EntityFrameworkCore;
using TramHub.Core.CarWash;
using TramHub.Core.Pos;
using TramHub.Infrastructure.Data;

namespace TramHub.Web.Infrastructure;

/// <summary>
/// Giá trị 1 điểm (đồng) khi khách trả bằng điểm — MỘT giá trị cho mỗi chủ đầu tư, dùng chung bán hàng và rửa xe
/// (khách có một ví). Hai module lưu ở bảng cấu hình riêng (không tham chiếu nhau), nên đổi ở đâu cũng ghi cả hai tại đây (gốc ghép).
/// Chạy trên <see cref="AppDbContext"/> theo chủ đầu tư; người gọi tự SaveChanges.
/// </summary>
public static class PointValue
{
    public const int Min = 100, Max = 100_000, MacDinh = 1000;

    public static async Task SetAsync(AppDbContext db, int vnd, CancellationToken ct)
    {
        var pos = await db.PosSettings.FirstOrDefaultAsync(ct);
        if (pos == null) db.PosSettings.Add(pos = new PosSetting());
        pos.GiaTriMotDiemVnd = vnd;

        var cw = await db.CarWashSettings.FirstOrDefaultAsync(ct);
        if (cw == null) db.CarWashSettings.Add(cw = new CarWashSetting());
        cw.GiaTriMotDiemVnd = vnd;
    }

    /// <summary>Giá trị đang dùng (cấu hình nào đã lưu thì lấy; chưa lưu gì thì mặc định).</summary>
    public static async Task<int> CurrentAsync(AppDbContext db, CancellationToken ct) =>
        await db.PosSettings.AsNoTracking().Select(s => (int?)s.GiaTriMotDiemVnd).FirstOrDefaultAsync(ct)
        ?? await db.CarWashSettings.AsNoTracking().Select(s => (int?)s.GiaTriMotDiemVnd).FirstOrDefaultAsync(ct)
        ?? MacDinh;
}
