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

    /// <summary>
    /// Trạm nhận gọi món tại xe: trạm + chủ đầu tư hoạt động, bật & phát hành POS, còn dùng dịch vụ, bật gọi món.
    /// <paramref name="taiBan"/>: gọi món tại bàn — không phụ thuộc công tắc "gọi món ra xe" (có tạo bàn là có nhận).
    /// </summary>
    public static async Task<Station?> OrderableStationAsync(AppDbContext db, string? maTram, DateTime now, CancellationToken ct = default, bool taiBan = false)
    {
        if (string.IsNullOrWhiteSpace(maTram)) return null;
        var st = await db.Stations.AsNoTracking().Include(s => s.Tenant)
            .FirstOrDefaultAsync(s => s.MaTram == maTram.Trim().ToUpper() && s.DangHoatDong, ct);
        var t = st?.Tenant;
        if (st == null || t == null || !t.DangHoatDong || !TenantModules.IsAvailable(t, SourceModule.Pos)) return null;
        if (!SubscriptionRules.Evaluate(t, now).ChoDichVu) return null;
        if (taiBan) return st;
        var setting = await SettingAsync(db, t.Id, ct);
        return setting.ChoGoiMonTaiXe ? st : null;
    }

    public async Task<ServiceResult<PosOrder>> CreateAsync(AppDbContext db, Station station, int? shopId, Dictionary<int, int>? cart,
        PosOrderSource nguon, string? viTri, string? phone, string? ghiChu, CancellationToken ct = default,
        PosTable? ban = null, string? tenKhach = null)
    {
        if (cart == null) return ServiceResult<PosOrder>.Fail("Chưa chọn món nào.");
        tenKhach = PosTableRules.Clean(tenKhach, PosTableRules.MaxTenKhach);
        if (ban != null)
        {
            if (!ban.DangDung || ban.TenantId != station.TenantId || ban.StationId != station.Id || ban.ShopId != shopId)
                return ServiceResult<PosOrder>.Fail("Bàn này không còn dùng. Vui lòng gọi nhân viên.");
            if (nguon == PosOrderSource.TaiBan)
            {
                if (tenKhach == null) return ServiceResult<PosOrder>.Fail("Bạn cho quán biết tên để mang đúng món nhé.");
                if (await db.PosOrders.CountAsync(o => o.TableId == ban.Id && o.TrangThai == PosOrderStatus.ChoThanhToan, ct) >= PosTableRules.MaxDonMo)
                    return ServiceResult<PosOrder>.Fail("Bàn đang có quá nhiều đơn chưa thanh toán. Bạn gọi nhân viên giúp nhé.");
            }
            viTri = ban.Ten;
        }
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
            TableId = ban?.Id,
            TenKhach = tenKhach,
            NhanDonLuc = nguon == PosOrderSource.TaiQuay ? now : null,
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
                NguoiGoi = tenKhach,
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
    /// <param name="tongDaXem">Tổng tiền nhân viên nhìn thấy lúc bấm thu; khác tổng hiện tại (bàn vừa gộp / bớt món) thì từ chối.</param>
    /// <param name="daMangRa">false = khách trả trước, món chưa mang ra → đơn còn ở màn hình "Đơn theo bàn".</param>
    public async Task<ServiceResult<PosOrder>> PayAsync(AppDbContext db, long orderId, int soDiem, int? verifiedCustomerId,
        string? phone, PosMoneyMethod method, string nguoiThu, CancellationToken ct = default, string? nguoiThuId = null,
        decimal? tongDaXem = null, bool daMangRa = true)
    {
        var order = await db.PosOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order == null) return ServiceResult<PosOrder>.Fail("Không tìm thấy hóa đơn.");
        if (order.TrangThai != PosOrderStatus.ChoThanhToan) return ServiceResult<PosOrder>.Fail("Hóa đơn này đã xử lý xong.");
        if (tongDaXem is decimal xem && xem != order.TongTien)
            return ServiceResult<PosOrder>.Fail($"Hóa đơn vừa thay đổi, tổng mới là {PosRules.Money(order.TongTien)}. Kiểm tra lại rồi thu tiền.");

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
        if (daMangRa) order.PhucVuXongLuc ??= order.ThanhToanLuc;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            await RefundLostPaymentAsync(db, orderId, customer?.Id, pay.SoDiem, nguoiThu, ct);
            return ServiceResult<PosOrder>.Fail(VuaDoi);
        }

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

    private const string VuaDoi = "Hóa đơn vừa được xử lý ở máy khác. Tải lại trang để xem.";

    /// <summary>Đã trừ điểm nhưng hóa đơn bị máy khác xử lý trước (thu không dùng điểm / gộp / hủy) → trả lại điểm.</summary>
    private async Task RefundLostPaymentAsync(AppDbContext db, long orderId, int? customerId, int soDiem, string nguoi, CancellationToken ct)
    {
        if (soDiem <= 0 || customerId is not int cid) return;
        var o = await db.PosOrders.AsNoTracking().FirstAsync(x => x.Id == orderId, ct);
        // Máy kia đã thu bằng chính số điểm này (trừ điểm lũy đẳng theo số hóa đơn) → không hoàn.
        if (o.TrangThai == PosOrderStatus.DaThanhToan && o.SoDiemTru > 0) return;
        var r = await _wallet.EarnAsync(cid, o.TenantId, soDiem, SourceModule.Pos, o.SoHoaDon + "-HOAN",
            $"Hoàn điểm hóa đơn {o.SoHoaDon} (chưa thu được)", nguoi, ct);
        if (!r.Ok) _log.LogError("Không hoàn được {Diem} điểm hóa đơn {So}: {Loi}", soDiem, o.SoHoaDon, r.Error);
    }

    /// <summary>Quán nhận đơn (bắt đầu làm món).</summary>
    public static Task<ServiceResult<PosOrder>> AcceptAsync(AppDbContext db, long orderId, CancellationToken ct = default) =>
        ServeAsync(db, orderId, o => o.NhanDonLuc ??= DateTime.Now, ct);

    /// <summary>Đã mang đủ món ra cho khách.</summary>
    public static Task<ServiceResult<PosOrder>> ServedAsync(AppDbContext db, long orderId, CancellationToken ct = default) =>
        ServeAsync(db, orderId, o => { o.NhanDonLuc ??= DateTime.Now; o.PhucVuXongLuc ??= DateTime.Now; }, ct);

    private static async Task<ServiceResult<PosOrder>> ServeAsync(AppDbContext db, long orderId, Action<PosOrder> change, CancellationToken ct)
    {
        var o = await db.PosOrders.FirstOrDefaultAsync(x => x.Id == orderId, ct);
        if (o == null || o.TrangThai == PosOrderStatus.DaHuy) return ServiceResult<PosOrder>.Fail("Đơn này đã hủy hoặc đã gộp.");
        change(o);
        return await SaveAsync(db, o, ct);
    }

    /// <summary>Bỏ một món khỏi đơn chưa thu (VD hết món). Bỏ món cuối cùng thì hủy đơn.</summary>
    public static async Task<ServiceResult<PosOrder>> RemoveLineAsync(AppDbContext db, long orderId, long lineId, CancellationToken ct = default)
    {
        var o = await db.PosOrders.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == orderId, ct);
        var l = o?.Lines.FirstOrDefault(x => x.Id == lineId);
        if (o == null || l == null) return ServiceResult<PosOrder>.Fail("Món này không còn trong đơn.");
        if (o.TrangThai != PosOrderStatus.ChoThanhToan) return ServiceResult<PosOrder>.Fail("Hóa đơn này đã xử lý xong.");
        if (o.Lines.Count == 1)
        {
            o.TrangThai = PosOrderStatus.DaHuy;
            o.LyDoHuy = Cut($"Bỏ món: {l.TenMon}", 300);
        }
        else
        {
            o.Lines.Remove(l);
            db.PosOrderLines.Remove(l);
            o.TongTien = PosRules.Total(o.Lines);
        }
        return await SaveAsync(db, o, ct);
    }

    /// <summary>Gộp mọi đơn chưa thu của bàn thành một hóa đơn để thu một lần (<see cref="PosTableRules.Merge"/>).</summary>
    public static async Task<ServiceResult<PosOrder>> MergeTableAsync(AppDbContext db, int tableId, CancellationToken ct = default)
    {
        var orders = await OpenOfTableAsync(db, tableId, ct);
        if (orders.Count == 0) return ServiceResult<PosOrder>.Fail("Bàn này không còn đơn nào chờ thu tiền.");
        return await SaveAsync(db, PosTableRules.Merge(orders), ct);
    }

    /// <summary>Chuyển mọi đơn chưa thu sang bàn khác của CÙNG quầy / quán (khách đổi chỗ, ghép bàn).</summary>
    public static async Task<ServiceResult<int>> MoveTableAsync(AppDbContext db, PosTable tu, int denId, CancellationToken ct = default)
    {
        var den = await db.PosTables.FirstOrDefaultAsync(t => t.Id == denId && t.DangDung && t.TenantId == tu.TenantId
                                                              && t.StationId == tu.StationId && t.ShopId == tu.ShopId, ct);
        if (den == null || den.Id == tu.Id) return ServiceResult<int>.Fail("Chọn bàn muốn chuyển tới.");
        var orders = await db.PosOrders.Where(o => o.TableId == tu.Id
            && (o.TrangThai == PosOrderStatus.ChoThanhToan || (o.TrangThai == PosOrderStatus.DaThanhToan && o.PhucVuXongLuc == null))).ToListAsync(ct);
        if (orders.Count == 0) return ServiceResult<int>.Fail("Bàn này không có đơn để chuyển.");
        foreach (var o in orders)
        {
            o.TableId = den.Id;
            o.ViTri = den.Ten;
        }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return ServiceResult<int>.Fail(VuaDoi); }
        return ServiceResult<int>.Success(den.Id);
    }

    private static Task<List<PosOrder>> OpenOfTableAsync(AppDbContext db, int tableId, CancellationToken ct) =>
        db.PosOrders.Include(o => o.Lines).Where(o => o.TableId == tableId && o.TrangThai == PosOrderStatus.ChoThanhToan)
            .OrderBy(o => o.Id).ToListAsync(ct);

    private static async Task<ServiceResult<PosOrder>> SaveAsync(AppDbContext db, PosOrder o, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return ServiceResult<PosOrder>.Fail(VuaDoi);
        }
        return ServiceResult<PosOrder>.Success(o);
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
        return await SaveAsync(db, order, ct);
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
