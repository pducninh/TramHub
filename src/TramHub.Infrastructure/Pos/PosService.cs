using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Pos;

/// <summary>
/// Nghiệp vụ bán hàng café / đồ ăn: tạo hóa đơn (tại quầy hoặc khách gọi tại xe), thanh toán hỗn hợp
/// (điểm + tiền mặt / chuyển khoản), cộng điểm khi mua, hủy hóa đơn (hoàn điểm). Điểm CHỈ qua <see cref="IWalletService"/>
/// với ReferenceId = số hóa đơn. Truyền <see cref="AppDbContext"/> theo chủ đầu tư (trang quản trị) hoặc ngữ cảnh hệ thống (khách).
/// </summary>
public sealed class PosService
{
    private readonly IWalletService _wallet;
    private readonly ILogger<PosService> _log;

    public PosService(IWalletService wallet, ILogger<PosService> log)
    {
        _wallet = wallet;
        _log = log;
    }

    public static async Task<PosSetting> SettingAsync(AppDbContext db, int tenantId, CancellationToken ct = default) =>
        await db.PosSettings.FirstOrDefaultAsync(s => s.TenantId == tenantId, ct) ?? new PosSetting { TenantId = tenantId };

    /// <summary>Món đang bán của một người bán: quán <paramref name="shopId"/>, hoặc quầy chủ trạm ở trạm <paramref name="stationId"/> (shopId null).</summary>
    public static Task<List<PosProduct>> MenuAsync(AppDbContext db, int tenantId, int stationId, int? shopId, CancellationToken ct = default) =>
        db.PosProducts.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.DangBan
                        && (shopId != null ? p.ShopId == shopId : p.ShopId == null && (p.StationId == null || p.StationId == stationId)))
            .OrderBy(p => p.Nhom).ThenBy(p => p.ThuTu).ThenBy(p => p.Ten)
            .ToListAsync(ct);

    /// <summary>Trạm nhận gọi món tại xe: trạm + chủ đầu tư hoạt động, bật & phát hành POS, còn dùng dịch vụ, bật gọi món.</summary>
    public static async Task<Station?> OrderableStationAsync(AppDbContext db, string? maTram, DateTime now, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(maTram)) return null;
        var st = await db.Stations.AsNoTracking().Include(s => s.Tenant)
            .FirstOrDefaultAsync(s => s.MaTram == maTram.Trim().ToUpper() && s.DangHoatDong, ct);
        var t = st?.Tenant;
        if (st == null || t == null || !t.DangHoatDong || !TenantModules.IsAvailable(t, SourceModule.Pos)) return null;
        if (!SubscriptionRules.Evaluate(t, now).ChoDichVu) return null;
        var setting = await SettingAsync(db, t.Id, ct);
        return setting.ChoGoiMonTaiXe ? st : null;
    }

    public async Task<ServiceResult<PosOrder>> CreateAsync(AppDbContext db, Station station, int? shopId, Dictionary<int, int>? cart,
        PosOrderSource nguon, string? viTri, string? phone, string? ghiChu, CancellationToken ct = default)
    {
        if (cart == null) return ServiceResult<PosOrder>.Fail("Chưa chọn món nào.");
        if (shopId != null && !await db.PosShops.AnyAsync(s => s.Id == shopId && s.StationId == station.Id && s.TenantId == station.TenantId && s.DangHoatDong, ct))
            return ServiceResult<PosOrder>.Fail("Quán này đang tạm nghỉ.");
        var products = await MenuAsync(db, station.TenantId, station.Id, shopId, ct);
        var byId = products.ToDictionary(p => p.Id);
        if (cart.Keys.Any(id => !byId.ContainsKey(id)))
            return ServiceResult<PosOrder>.Fail("Có món vừa ngừng bán. Vui lòng chọn lại.");

        var now = DateTime.Now;
        var order = new PosOrder
        {
            TenantId = station.TenantId,
            StationId = station.Id,
            ShopId = shopId,
            SoHoaDon = await NewNumberAsync(db, now, ct),
            Nguon = nguon,
            ViTri = Cut(viTri, 50),
            SoDienThoai = TextNormalizer.Phone(phone),
            GhiChu = Cut(ghiChu, 300),
            TaoLuc = now,
            Lines = cart.Select(kv => new PosOrderLine
            {
                TenantId = station.TenantId,
                ProductId = kv.Key,
                TenMon = byId[kv.Key].Ten,
                DonGia = byId[kv.Key].Gia,
                SoLuong = kv.Value,
            }).ToList(),
        };
        order.TongTien = PosRules.Total(order.Lines);
        db.PosOrders.Add(order);
        await db.SaveChangesAsync(ct);
        return ServiceResult<PosOrder>.Success(order);
    }

    /// <summary>
    /// Thu tiền hóa đơn. <paramref name="verifiedCustomerId"/> CHỈ truyền khi khách đã xác minh (OTP) — bắt buộc nếu dùng điểm.
    /// <paramref name="phone"/> (nhân viên nhập) chỉ để CỘNG điểm khi mua.
    /// </summary>
    public async Task<ServiceResult<PosOrder>> PayAsync(AppDbContext db, long orderId, int soDiem, int? verifiedCustomerId,
        string? phone, PosMoneyMethod method, string nguoiThu, CancellationToken ct = default, string? nguoiThuId = null)
    {
        var order = await db.PosOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order == null) return ServiceResult<PosOrder>.Fail("Không tìm thấy hóa đơn.");
        if (order.TrangThai != PosOrderStatus.ChoThanhToan) return ServiceResult<PosOrder>.Fail("Hóa đơn này đã xử lý xong.");

        var setting = await SettingAsync(db, order.TenantId, ct);
        var shop = order.ShopId is int sid ? await db.PosShops.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid, ct) : null;
        var maxDiem = PosShopRules.MaxPoints(shop, order.TongTien, setting.GiaTriMotDiemVnd);
        if (soDiem > 0 && maxDiem == 0) return ServiceResult<PosOrder>.Fail("Quán này không nhận trả bằng điểm.");
        var pay = PosRules.Split(order.TongTien, Math.Min(soDiem, maxDiem), setting.GiaTriMotDiemVnd);
        var earnRate = PosShopRules.EarnRate(shop, setting);
        if (pay.SoDiem > 0 && verifiedCustomerId == null)
            return ServiceResult<PosOrder>.Fail("Muốn trừ điểm, khách cần đọc mã OTP nhận qua Zalo.");

        Customer? customer = null;
        if (verifiedCustomerId is int vid) customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == vid, ct);
        else if (TextNormalizer.Phone(phone) is { } p)
        {
            customer = await db.Customers.FirstOrDefaultAsync(c => c.SoDienThoai == p, ct);
            if (customer == null && PosRules.EarnPoints(pay.TienConLai, earnRate) > 0)
            {
                customer = new Customer { SoDienThoai = p };
                db.Customers.Add(customer);
                await db.SaveChangesAsync(ct);
            }
        }
        if (customer is { DangHoatDong: false }) return ServiceResult<PosOrder>.Fail("Tài khoản khách đang bị khóa.");

        if (pay.SoDiem > 0)
        {
            var r = await _wallet.DeductAsync(customer!.Id, order.TenantId, pay.SoDiem, SourceModule.Pos, order.SoHoaDon,
                $"Thanh toán hóa đơn {order.SoHoaDon}", nguoiThu, ct);
            if (!r.Ok) return ServiceResult<PosOrder>.Fail(r.Error ?? "Không trừ được điểm.");
        }

        order.CustomerId = customer?.Id ?? order.CustomerId;
        order.SoDienThoai = customer?.SoDienThoai ?? order.SoDienThoai;
        order.SoDiemTru = pay.SoDiem;
        order.TienTruBangDiem = pay.TienTruBangDiem;
        order.TienMat = method == PosMoneyMethod.TienMat ? pay.TienConLai : 0;
        order.ChuyenKhoan = method == PosMoneyMethod.ChuyenKhoan ? pay.TienConLai : 0;
        order.TrangThai = PosOrderStatus.DaThanhToan;
        order.ThanhToanLuc = DateTime.Now;
        order.NguoiThu = Cut(nguoiThu, 150);
        order.NguoiThuId = nguoiThuId;
        await db.SaveChangesAsync(ct);

        var earn = PosRules.EarnPoints(pay.TienConLai, earnRate);
        if (customer != null && earn > 0)
        {
            var r = await _wallet.EarnAsync(customer.Id, order.TenantId, earn, SourceModule.Pos, order.SoHoaDon,
                $"Mua hàng {order.SoHoaDon}", nguoiThu, ct);
            if (r.Ok)
            {
                order.SoDiemCong = earn;
                await db.SaveChangesAsync(ct);
            }
            else _log.LogWarning("Không cộng được điểm hóa đơn {So}: {Loi}", order.SoHoaDon, r.Error);
        }
        TramHub.Infrastructure.Shared.Integrations.Webhooks.Enqueue(db, order.TenantId, TramHub.Core.Shared.Integrations.WebhookEvents.BanHang, new
        {
            soHoaDon = order.SoHoaDon, tramId = order.StationId, quanId = order.ShopId, tongTien = order.TongTien, tienMat = order.TienMat, chuyenKhoan = order.ChuyenKhoan,
            soDiemTru = order.SoDiemTru, soDiemCong = order.SoDiemCong, khachId = order.CustomerId,
            mon = order.Lines.Select(l => new { ten = l.TenMon, donGia = l.DonGia, soLuong = l.SoLuong }),
        });
        await db.SaveChangesAsync(ct);
        return ServiceResult<PosOrder>.Success(order);
    }

    /// <summary>Hủy hóa đơn: chưa thu → hủy luôn; đã thu (chỉ trong ngày) → hoàn điểm đã trừ, thu lại điểm đã cộng.</summary>
    public async Task<ServiceResult<PosOrder>> CancelAsync(AppDbContext db, long orderId, string? lyDo, string nguoi, CancellationToken ct = default)
    {
        var order = await db.PosOrders.FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order == null) return ServiceResult<PosOrder>.Fail("Không tìm thấy hóa đơn.");
        if (order.TrangThai == PosOrderStatus.DaHuy) return ServiceResult<PosOrder>.Fail("Hóa đơn đã hủy trước đó.");
        if (order.TrangThai == PosOrderStatus.DaThanhToan)
        {
            if (string.IsNullOrWhiteSpace(lyDo)) return ServiceResult<PosOrder>.Fail("Vui lòng ghi lý do hủy hóa đơn đã thu tiền.");
            if (order.ThanhToanLuc?.Date != DateTime.Today) return ServiceResult<PosOrder>.Fail("Chỉ hủy được hóa đơn đã thu trong ngày.");
            if (order.CustomerId is int cid)
            {
                if (order.SoDiemTru > 0)
                {
                    var r = await _wallet.EarnAsync(cid, order.TenantId, order.SoDiemTru, SourceModule.Pos, order.SoHoaDon + "-HOAN",
                        $"Hoàn điểm hóa đơn hủy {order.SoHoaDon}", nguoi, ct);
                    if (!r.Ok) return ServiceResult<PosOrder>.Fail(r.Error ?? "Không hoàn được điểm.");
                }
                if (order.SoDiemCong > 0)
                {
                    var r = await _wallet.DeductAsync(cid, order.TenantId, order.SoDiemCong, SourceModule.Pos, order.SoHoaDon + "-THU",
                        $"Thu lại điểm hóa đơn hủy {order.SoHoaDon}", nguoi, ct);
                    if (!r.Ok) _log.LogWarning("Không thu lại được điểm hóa đơn {So}: {Loi}", order.SoHoaDon, r.Error);
                }
            }
        }
        order.TrangThai = PosOrderStatus.DaHuy;
        order.LyDoHuy = Cut(string.IsNullOrWhiteSpace(lyDo) ? "Hủy đơn chưa thu" : lyDo.Trim(), 300);
        await db.SaveChangesAsync(ct);
        return ServiceResult<PosOrder>.Success(order);
    }

    private static async Task<string> NewNumberAsync(AppDbContext db, DateTime now, CancellationToken ct)
    {
        for (var i = 0; ; i++)
        {
            var so = PosRules.NewInvoiceNo(now);
            if (i >= 5 || !await db.PosOrders.IgnoreQueryFilters().AnyAsync(o => o.SoHoaDon == so, ct)) return so;
        }
    }

    private static string? Cut(string? s, int max) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Trim() is var t && t.Length > max ? t[..max] : s.Trim();
}

public static class PosModule
{
    /// <summary>Module Bán hàng café / đồ ăn (POS) + gọi món tại xe.</summary>
    public static IServiceCollection AddPosModule(this IServiceCollection services)
    {
        services.AddScoped<PosService>();
        services.AddScoped<PosPhotos>();
        return services;
    }
}
