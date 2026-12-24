using TramHub.Core.Shared;
using TramHub.Core.Shared.Fleet;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Shared;

public enum VehicleUseResult { DaLuu, KhongHopLe, QuaGioiHan }

/// <summary>
/// "Xe của tôi": các biển số khách đã dùng. Xe đang dùng = <see cref="CustomerVehicle.LanDungCuoi"/> mới nhất —
/// phiếu không ghi biển số tự gắn xe này. Dùng chung cho web, Zalo, và sau này POS / rửa xe.
/// </summary>
public static class CustomerVehicles
{
    public static Task<List<CustomerVehicle>> ListAsync(AppDbContext db, int customerId, CancellationToken ct = default) =>
        db.CustomerVehicles.AsNoTracking()
            .Where(v => v.CustomerId == customerId)
            .OrderByDescending(v => v.LanDungCuoi)
            .ToListAsync(ct);

    /// <summary>Biển số xe đang dùng (chuẩn hóa) hoặc null.</summary>
    public static Task<string?> CurrentAsync(AppDbContext db, int customerId, CancellationToken ct = default) =>
        db.CustomerVehicles.AsNoTracking()
            .Where(v => v.CustomerId == customerId)
            .OrderByDescending(v => v.LanDungCuoi)
            .Select(v => v.BienSo)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Ghi nhận khách dùng xe này (thêm nếu chưa có, đặt làm xe đang dùng). Chưa SaveChanges.
    /// <paramref name="boXeCuNhat"/> = true (luồng gửi phiếu): đủ số xe tối đa thì bỏ xe lâu không dùng nhất;
    /// false (khách tự thêm): báo <see cref="VehicleUseResult.QuaGioiHan"/>.
    /// </summary>
    public static async Task<VehicleUseResult> UseAsync(AppDbContext db, Customer customer, string? rawPlate, DateTime now,
        bool boXeCuNhat, CancellationToken ct = default)
    {
        var plate = VehiclePlate.Normalize(rawPlate);
        if (plate == null) return VehicleUseResult.KhongHopLe;

        var list = customer.Id == 0
            ? new List<CustomerVehicle>()
            : await db.CustomerVehicles.Where(v => v.CustomerId == customer.Id).ToListAsync(ct);
        var existing = list.FirstOrDefault(v => v.BienSo == plate);
        if (existing != null)
        {
            existing.LanDungCuoi = now;
        }
        else
        {
            if (list.Count >= CustomerVehicle.ToiDaMoiKhach)
            {
                if (!boXeCuNhat) return VehicleUseResult.QuaGioiHan;
                db.CustomerVehicles.RemoveRange(list.OrderBy(v => v.LanDungCuoi).Take(list.Count - CustomerVehicle.ToiDaMoiKhach + 1));
            }
            db.CustomerVehicles.Add(new CustomerVehicle { Customer = customer, CustomerId = customer.Id, BienSo = plate, NgayThem = now, LanDungCuoi = now });
        }
        customer.BienSo = VehiclePlate.Format(plate);
        return VehicleUseResult.DaLuu;
    }

    /// <summary>Xóa một xe khỏi danh sách của khách. Chưa SaveChanges. Trả false nếu không có.</summary>
    public static async Task<bool> RemoveAsync(AppDbContext db, int customerId, string? rawPlate, CancellationToken ct = default)
    {
        var plate = VehiclePlate.Normalize(rawPlate);
        if (plate == null) return false;
        var v = await db.CustomerVehicles.FirstOrDefaultAsync(x => x.CustomerId == customerId && x.BienSo == plate, ct);
        if (v == null) return false;
        db.CustomerVehicles.Remove(v);
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == customerId, ct);
        if (customer != null && customer.BienSo == VehiclePlate.Format(plate))
        {
            var next = await db.CustomerVehicles.Where(x => x.CustomerId == customerId && x.Id != v.Id)
                .OrderByDescending(x => x.LanDungCuoi).Select(x => x.BienSo).FirstOrDefaultAsync(ct);
            customer.BienSo = next == null ? null : VehiclePlate.Format(next);
        }
        return true;
    }
}
