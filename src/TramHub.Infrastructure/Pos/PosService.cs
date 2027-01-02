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

    /// <summary>
    /// Món đang bán của một người bán: quán <paramref name="shopId"/>, hoặc quầy chủ trạm ở trạm <paramref name="stationId"/> (shopId null).
    /// Món đang báo hết ở trạm này vẫn trả về, kèm <see cref="PosProduct.HetMon"/>.
    /// </summary>
    public static async Task<List<PosProduct>> MenuAsync(AppDbContext db, int tenantId, int stationId, int? shopId, CancellationToken ct = default)
    {
        var menu = await db.PosProducts.AsNoTracking().Include(p => p.TuyChon).ThenInclude(x => x.Group).ThenInclude(g => g!.Options)
            .Where(p => p.TenantId == tenantId && p.DangBan
                        && (shopId != null ? p.ShopId == shopId : p.ShopId == null && (p.StationId == null || p.StationId == stationId)))
            .OrderBy(p => p.Nhom).ThenBy(p => p.ThuTu).ThenBy(p => p.Ten)
            .ToListAsync(ct);
        var now = DateTime.Now;
        var het = (await db.PosSoldOuts.AsNoTracking().Where(x => x.TenantId == tenantId && x.StationId == stationId && x.Den > now)
            .Select(x => x.ProductId).ToListAsync(ct)).ToHashSet();
        var theoDoi = menu.Where(p => p.TheoDoiKho).Select(p => p.Id).ToList();
        var ton = theoDoi.Count == 0 ? [] : await db.PosStocks.AsNoTracking().Where(s => s.StationId == stationId && theoDoi.Contains(s.ProductId))
            .ToDictionaryAsync(s => s.ProductId, s => s.Ton, ct);
        foreach (var p in menu)
        {
            p.HetMon = het.Contains(p.Id);
            p.TonKho = p.TheoDoiKho ? ton.GetValueOrDefault(p.Id) : null;
        }
        return menu;
    }

    /// <summary>Báo hết món ở một trạm đến hết hôm nay, hoặc bán lại. Món phải thuộc thực đơn của người bán này.</summary>
    public static async Task<ServiceResult<PosProduct>> SetSoldOutAsync(AppDbContext db, int tenantId, int stationId, int? shopId, int productId, bool het,
        string nguoi, CancellationToken ct = default)
    {
        var p = (await MenuAsync(db, tenantId, stationId, shopId, ct)).FirstOrDefault(x => x.Id == productId);
        if (p == null) return ServiceResult<PosProduct>.Fail("Món này không còn trong thực đơn.");
        var row = await db.PosSoldOuts.FirstOrDefaultAsync(x => x.StationId == stationId && x.ProductId == productId, ct);
        if (het)
        {
            if (row == null) db.PosSoldOuts.Add(row = new PosSoldOut { TenantId = tenantId, StationId = stationId, ProductId = productId });
            row.Den = PosEditRules.HetDen(DateTime.Now);
            row.NguoiBao = Cut(nguoi, 150);
        }
        else if (row != null) db.PosSoldOuts.Remove(row);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); }   // hai máy cùng báo một món: kết quả như nhau
        p.HetMon = het;
        return ServiceResult<PosProduct>.Success(p);
    }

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

    public async Task<ServiceResult<PosOrder>> CreateAsync(AppDbContext db, Station station, int? shopId, PosCart? cart,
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
        var byId = (await MenuAsync(db, station.TenantId, station.Id, shopId, ct)).ToDictionary(p => p.Id);
        if (CartError(byId, cart) is { } loi) return ServiceResult<PosOrder>.Fail(loi);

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
        };
        if (AddLines(order, byId, cart, tenKhach) is { } loiMon) return ServiceResult<PosOrder>.Fail(loiMon);
        PosPriceRules.Reprice(order, await PromotionsAsync(db, station.TenantId, station.Id, shopId, ct));
        db.PosOrders.Add(order);
        if (ban != null)
        {
            var b = await db.PosTables.FirstAsync(t => t.Id == ban.Id, ct);
            b.CoKhachTu = PosTableRules.CoKhachTu(b, [], now) ?? now;
        }
        await db.SaveChangesAsync(ct);
        return ServiceResult<PosOrder>.Success(order);
    }

    private static string? CartError(Dictionary<int, PosProduct> byId, PosCart cart)
    {
        var ids = cart.Items.Select(i => i.ProductId).Distinct().ToList();
        if (ids.Any(id => !byId.ContainsKey(id))) return "Có món vừa ngừng bán. Vui lòng chọn lại.";
        var het = ids.Where(id => byId[id].HetMon).Select(id => byId[id].Ten).ToList();
        return het.Count == 0 ? null : $"Vừa hết món: {string.Join(", ", het)}. Vui lòng chọn món khác.";
    }

    /// <summary>Thêm các dòng của giỏ vào đơn (gộp dòng y hệt); giá và tên lựa chọn lấy từ thực đơn. Trả câu lỗi, null = xong.</summary>
    private static string? AddLines(PosOrder o, Dictionary<int, PosProduct> byId, PosCart cart, string? nguoiGoi)
    {
        foreach (var i in cart.Items)
        {
            var p = byId[i.ProductId];
            var (loi, them, ten) = PosOptionRules.Resolve(p, i.Options);
            if (loi != null) return loi;
            var gia = p.Gia + them;
            var von = PosStockRules.CostOf(p, i.Options?.ToList());
            var l = o.Lines.FirstOrDefault(x => x.ProductId == p.Id && x.DonGia == gia && x.TuyChon == ten && x.GhiChu == i.GhiChu && x.NguoiGoi == nguoiGoi && x.GiaVon == von);
            if (l == null)
                o.Lines.Add(new PosOrderLine
                {
                    TenantId = o.TenantId, ProductId = p.Id, TenMon = p.Ten, TuyChon = ten, GhiChu = i.GhiChu, DonGia = gia, SoLuong = i.Qty, NguoiGoi = nguoiGoi, GiaVon = von,
                });
            else if (l.SoLuong + i.Qty > PosRules.MaxQuantity) return $"Mỗi món tối đa {PosRules.MaxQuantity} phần một hóa đơn.";
            else l.SoLuong += i.Qty;
        }
        return o.Lines.Count > PosRules.MaxLines ? $"Mỗi hóa đơn tối đa {PosRules.MaxLines} món khác nhau." : null;
    }

    /// <summary>Chương trình giảm giá / phụ thu đang bật của người bán (chưa xét giờ).</summary>
    public static Task<List<PosPromotion>> PromotionsAsync(AppDbContext db, int tenantId, int stationId, int? shopId, CancellationToken ct = default) =>
        db.PosPromotions.AsNoTracking().Where(p => p.TenantId == tenantId && p.DangBat && p.ShopId == shopId && (p.StationId == null || p.StationId == stationId)).ToListAsync(ct);

    private static async Task RepriceAsync(AppDbContext db, PosOrder o, CancellationToken ct) =>
        PosPriceRules.Reprice(o, await PromotionsAsync(db, o.TenantId, o.StationId, o.ShopId, ct));

    // ---------- Giảm giá ----------

    /// <summary>
    /// Giảm giá tay: đúng một trong <paramref name="phanTram"/> / <paramref name="soTien"/>, bắt buộc có lý do, ghi <see cref="PosVoid"/>.
    /// <paramref name="toiDaPhanTram"/> null = không giới hạn (chủ trạm, quản lý quán).
    /// </summary>
    public static async Task<ServiceResult<PosOrder>> DiscountAsync(AppDbContext db, long orderId, int? phanTram, decimal? soTien, string? lyDo, PosActor nguoi,
        int? toiDaPhanTram, CancellationToken ct = default)
    {
        lyDo = PosEditRules.LyDo(lyDo);
        if (lyDo == null) return ServiceResult<PosOrder>.Fail("Nhập lý do giảm giá.");
        if ((phanTram == null) == (soTien == null)) return ServiceResult<PosOrder>.Fail("Nhập phần trăm hoặc số tiền muốn giảm.");
        var o = await UnpaidAsync(db, orderId, ct);
        if (o == null) return ServiceResult<PosOrder>.Fail(DaXuLy);
        var hang = PosRules.Total(o.Lines);
        if (phanTram is < 1 or > 100) return ServiceResult<PosOrder>.Fail("Phần trăm giảm từ 1 đến 100.");
        if (soTien is decimal st && (st <= 0 || st > hang)) return ServiceResult<PosOrder>.Fail($"Số tiền giảm từ 1 đ đến {PosRules.Money(hang)}.");
        if (toiDaPhanTram is int max && (phanTram > max || soTien > hang * max / 100m))
            return ServiceResult<PosOrder>.Fail(max <= 0 ? "Bạn chưa được phép giảm giá. Nhờ chủ quán giảm giúp." : $"Bạn được giảm tối đa {max}% ({PosRules.Money(PosPriceRules.Percent(hang, max))}). Muốn giảm hơn, nhờ chủ quán.");
        var cu = o.GiamGia;
        o.KhuyenMaiId = null;
        o.GiamPhanTram = phanTram;
        o.GiamSoTien = soTien;
        o.LyDoGiam = lyDo;
        await RepriceAsync(db, o, ct);
        if (o.GiamGia != cu) Log(db, o, PosVoidKind.GiamGia, $"Giảm {(phanTram is int pt ? $"{pt}% = " : "")}{PosRules.Money(o.GiamGia)} trên hóa đơn {PosRules.Money(hang)}", Math.Max(0, o.GiamGia - cu), lyDo, nguoi);
        return await SaveAsync(db, o, ct);
    }

    /// <summary>Áp mã giảm giá khách đưa (thay phần giảm đang có).</summary>
    public static async Task<ServiceResult<PosOrder>> ApplyCodeAsync(AppDbContext db, long orderId, string? ma, PosActor nguoi, CancellationToken ct = default)
    {
        var o = await UnpaidAsync(db, orderId, ct);
        if (o == null) return ServiceResult<PosOrder>.Fail(DaXuLy);
        var key = PosPriceRules.NormalizeCode(ma);
        var promos = await PromotionsAsync(db, o.TenantId, o.StationId, o.ShopId, ct);
        var p = key == null ? null : promos.FirstOrDefault(x => x.Ma == key);
        if (p == null) return ServiceResult<PosOrder>.Fail("Mã giảm giá không đúng hoặc đã ngừng.");
        if (!PosPriceRules.IsActive(p, o.TaoLuc)) return ServiceResult<PosOrder>.Fail($"Mã {key} chưa áp dụng lúc này ({PosPriceRules.When(p)}).");
        var hang = PosRules.Total(o.Lines);
        if (hang < p.DonToiThieu) return ServiceResult<PosOrder>.Fail($"Mã {key} dùng cho đơn từ {PosRules.Money(p.DonToiThieu)}.");
        if (p.SoLuot is int luot && await db.PosOrders.CountAsync(x => x.KhuyenMaiId == p.Id && x.Id != o.Id && x.TrangThai != PosOrderStatus.DaHuy, ct) >= luot)
            return ServiceResult<PosOrder>.Fail($"Mã {key} đã hết lượt dùng.");
        var cu = o.GiamGia;
        PosPriceRules.Freeze(o, 0, null);
        o.KhuyenMaiId = p.Id;
        PosPriceRules.Reprice(o, promos);
        if (o.GiamGia != cu) Log(db, o, PosVoidKind.GiamGia, $"Mã {key}: giảm {PosRules.Money(o.GiamGia)} trên hóa đơn {PosRules.Money(hang)}", Math.Max(0, o.GiamGia - cu), "Khách đưa mã giảm giá", nguoi);
        return await SaveAsync(db, o, ct);
    }

    /// <summary>Bỏ giảm tay / mã, trở về chương trình tự áp (nếu có).</summary>
    public static async Task<ServiceResult<PosOrder>> ClearDiscountAsync(AppDbContext db, long orderId, CancellationToken ct = default)
    {
        var o = await UnpaidAsync(db, orderId, ct);
        if (o == null) return ServiceResult<PosOrder>.Fail(DaXuLy);
        PosPriceRules.Freeze(o, 0, null);
        o.KhuyenMaiId = null;
        await RepriceAsync(db, o, ct);
        return await SaveAsync(db, o, ct);
    }

    private const string DaXuLy = "Hóa đơn này đã xử lý xong.";
    private static Task<PosOrder?> UnpaidAsync(AppDbContext db, long id, CancellationToken ct) =>
        db.PosOrders.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id && x.TrangThai == PosOrderStatus.ChoThanhToan, ct);

    /// <summary>
    /// Thêm món vào đơn bán tại quầy chưa thu. Đơn của bàn / khách tự gọi thì ghi thành đơn MỚI (<see cref="CreateAsync"/>) để bếp không sót món.
    /// </summary>
    public static async Task<ServiceResult<PosOrder>> AddItemsAsync(AppDbContext db, long orderId, PosCart? cart, CancellationToken ct = default)
    {
        if (cart == null) return ServiceResult<PosOrder>.Fail("Chưa chọn món nào.");
        var o = await db.PosOrders.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == orderId, ct);
        if (o == null || o.TrangThai != PosOrderStatus.ChoThanhToan) return ServiceResult<PosOrder>.Fail("Hóa đơn này đã xử lý xong.");
        if (PosRules.CoNoiGiao(o)) return ServiceResult<PosOrder>.Fail("Đơn này đã gửi bếp. Hãy ghi món thêm thành đơn mới.");
        var byId = (await MenuAsync(db, o.TenantId, o.StationId, o.ShopId, ct)).ToDictionary(p => p.Id);
        if (CartError(byId, cart) is { } loi) return ServiceResult<PosOrder>.Fail(loi);
        if (AddLines(o, byId, cart, null) is { } loiMon)
        {
            db.ChangeTracker.Clear();
            return ServiceResult<PosOrder>.Fail(loiMon);
        }
        await RepriceAsync(db, o, ct);
        return await SaveAsync(db, o, ct);
    }

    /// <summary>
    /// Thu tiền hóa đơn. <paramref name="verifiedCustomerId"/> CHỈ truyền khi khách đã xác minh (OTP) — bắt buộc nếu dùng điểm.
    /// <paramref name="phone"/> (nhân viên nhập) chỉ để CỘNG điểm khi mua.
    /// </summary>
    /// <param name="tongDaXem">Tổng tiền nhân viên nhìn thấy lúc bấm thu; khác tổng hiện tại (bàn vừa gộp / bớt món) thì từ chối.</param>
    /// <param name="tienMat">Phần tiền mặt khi <paramref name="method"/> = <see cref="PosMoneyMethod.CaHai"/>.</param>
    /// <param name="khachDua">Tiền mặt khách đưa (để tính, in tiền thối).</param>
    /// <param name="daMangRa">false = khách trả trước, món chưa mang ra → đơn còn ở màn hình "Đơn theo bàn".</param>
    public async Task<ServiceResult<PosOrder>> PayAsync(AppDbContext db, long orderId, int soDiem, int? verifiedCustomerId,
        string? phone, PosMoneyMethod method, string nguoiThu, CancellationToken ct = default, string? nguoiThuId = null,
        decimal? tongDaXem = null, bool daMangRa = true, decimal? tienMat = null, decimal? khachDua = null)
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
        if (PosEditRules.Money(pay.TienConLai, method, tienMat) is not { } tien)
            return ServiceResult<PosOrder>.Fail($"Số tiền mặt phải lớn hơn 0 và nhỏ hơn {PosRules.Money(pay.TienConLai)}.");
        if (tien.TienMat == 0) khachDua = null;
        if (khachDua is decimal dua && dua < tien.TienMat)
            return ServiceResult<PosOrder>.Fail($"Khách đưa chưa đủ, còn thiếu {PosRules.Money(tien.TienMat - dua)}.");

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
        order.TienMat = tien.TienMat;
        order.ChuyenKhoan = tien.ChuyenKhoan;
        order.TienKhachDua = khachDua;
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
            soHoaDon = order.SoHoaDon, tramId = order.StationId, quanId = order.ShopId, tongTien = order.TongTien, giamGia = order.GiamGia, phuThu = order.PhuThu, tienMat = order.TienMat, chuyenKhoan = order.ChuyenKhoan,
            soDiemTru = order.SoDiemTru, soDiemCong = order.SoDiemCong, khachId = order.CustomerId,
            mon = order.Lines.Select(l => new { ten = l.TenMon, tuyChon = l.TuyChon, ghiChu = l.GhiChu, donGia = l.DonGia, soLuong = l.SoLuong }),
        });
        await db.SaveChangesAsync(ct);
        // Tiền đã thu xong: trừ kho lỗi thì không báo lỗi thu tiền, trang kho sẽ trừ bù (CatchUpAsync).
        try { await PosInventory.SellAsync(db, order.Id, ct); }
        catch (Exception ex) { _log.LogError(ex, "Chưa trừ được kho cho hóa đơn {So}", order.SoHoaDon); }
        // Hóa đơn điện tử cũng không được làm hỏng việc thu tiền: thiếu thì trang Hóa đơn điện tử liệt kê để xuất bù.
        try { await PosEInvoiceService.AutoAsync(db, order, shop, ct); }
        catch (Exception ex) { _log.LogError(ex, "Chưa xếp hàng được hóa đơn điện tử cho {So}", order.SoHoaDon); }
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

    /// <summary>Ghi SĐT khách lên hóa đơn chưa thu — tiền chuyển khoản tự thu thì khách vẫn được cộng điểm. Trống = bỏ số.</summary>
    public static async Task<bool> SetPhoneAsync(AppDbContext db, long orderId, string? phone, CancellationToken ct = default)
    {
        var p = TextNormalizer.Phone(phone);
        if (p == null && !string.IsNullOrWhiteSpace(phone)) return false;
        var o = await db.PosOrders.FirstOrDefaultAsync(x => x.Id == orderId && x.TrangThai == PosOrderStatus.ChoThanhToan, ct);
        if (o == null) return false;
        o.SoDienThoai = p;
        return (await SaveAsync(db, o, ct)).Ok;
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

    /// <summary>
    /// Bớt <paramref name="bot"/> phần của một món khỏi đơn chưa thu; bớt hết món cuối cùng thì hủy đơn. Bắt buộc có lý do, ghi
    /// <see cref="PosVoid"/>.
    /// </summary>
    public static async Task<ServiceResult<PosOrder>> ReduceLineAsync(AppDbContext db, long orderId, long lineId, int bot, string? lyDo, PosActor nguoi,
        CancellationToken ct = default)
    {
        lyDo = PosEditRules.LyDo(lyDo);
        if (lyDo == null) return ServiceResult<PosOrder>.Fail("Chọn lý do bớt món.");
        var o = await db.PosOrders.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == orderId, ct);
        var l = o?.Lines.FirstOrDefault(x => x.Id == lineId);
        if (o == null || l == null) return ServiceResult<PosOrder>.Fail("Món này không còn trong đơn.");
        if (o.TrangThai != PosOrderStatus.ChoThanhToan) return ServiceResult<PosOrder>.Fail("Hóa đơn này đã xử lý xong.");
        if (bot < 1 || bot > l.SoLuong) return ServiceResult<PosOrder>.Fail("Số lượng bớt chưa đúng. Tải lại trang để xem đơn mới nhất.");
        if (bot == l.SoLuong && o.Lines.Count == 1) return await CancelUnpaidAsync(db, o, lyDo, nguoi, ct);

        Log(db, o, PosVoidKind.BotMon, $"{bot}× {PosOptionRules.FullName(l)}", bot * l.DonGia, lyDo, nguoi);
        if (bot < l.SoLuong) l.SoLuong -= bot;
        else
        {
            o.Lines.Remove(l);
            db.PosOrderLines.Remove(l);
        }
        await RepriceAsync(db, o, ct);
        return await SaveAsync(db, o, ct);
    }

    private static Task<ServiceResult<PosOrder>> CancelUnpaidAsync(AppDbContext db, PosOrder o, string lyDo, PosActor nguoi, CancellationToken ct)
    {
        Log(db, o, PosVoidKind.HuyDonChuaThu, PosEditRules.Summary(o.Lines), o.TongTien, lyDo, nguoi);
        o.TrangThai = PosOrderStatus.DaHuy;
        o.LyDoHuy = Cut(lyDo, 300);
        return SaveAsync(db, o, ct);
    }

    private static void Log(AppDbContext db, PosOrder o, PosVoidKind viec, string mon, decimal soTien, string lyDo, PosActor nguoi) =>
        db.PosVoids.Add(new PosVoid
        {
            TenantId = o.TenantId, StationId = o.StationId, ShopId = o.ShopId, OrderId = o.Id, SoHoaDon = o.SoHoaDon, Viec = viec,
            Mon = mon, SoTien = soTien, LyDo = Cut(lyDo, 300)!, SauTamTinh = o.InTamTinhLuc != null, NguoiLam = Cut(nguoi.Ten, 150) ?? "Nhân viên", NguoiLamId = nguoi.Id,
        });

    /// <summary>Tách một phần món sang hóa đơn mới (cùng bàn / nơi bán) để thu riêng. Trả hóa đơn MỚI.</summary>
    public static async Task<ServiceResult<PosOrder>> SplitAsync(AppDbContext db, long orderId, IReadOnlyDictionary<long, int> lay, CancellationToken ct = default)
    {
        var o = await db.PosOrders.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == orderId, ct);
        if (o == null || o.TrangThai != PosOrderStatus.ChoThanhToan) return ServiceResult<PosOrder>.Fail("Hóa đơn này đã xử lý xong.");
        var goc = o.Lines.ToList();
        var moi = new PosOrder
        {
            TenantId = o.TenantId, StationId = o.StationId, ShopId = o.ShopId, SoHoaDon = await NewNumberAsync(db, DateTime.Now, ct),
            Nguon = o.Nguon, ViTri = o.ViTri, TableId = o.TableId, GhiChu = o.GhiChu, TenKhach = o.TenKhach,
            // Giữ giờ gọi, trạng thái làm món và dấu đã in: tách hóa đơn không phải đơn mới với bếp.
            TaoLuc = o.TaoLuc, NhanDonLuc = o.NhanDonLuc, PhucVuXongLuc = o.PhucVuXongLuc, DaInBepLuc = o.DaInBepLuc, InTamTinhLuc = o.InTamTinhLuc,
        };
        if (PosEditRules.Split(o, moi, lay) is { } loi) return ServiceResult<PosOrder>.Fail(loi);
        db.PosOrderLines.RemoveRange(goc.Except(o.Lines));
        db.PosOrders.Add(moi);
        var r = await SaveAsync(db, o, ct);
        return r.Ok ? ServiceResult<PosOrder>.Success(moi) : r;
    }

    /// <summary>Gộp mọi đơn chưa thu của bàn thành một hóa đơn để thu một lần (<see cref="PosTableRules.Merge"/>).</summary>
    public static async Task<ServiceResult<PosOrder>> MergeTableAsync(AppDbContext db, int tableId, CancellationToken ct = default)
    {
        var orders = await OpenOfTableAsync(db, tableId, ct);
        if (orders.Count == 0) return ServiceResult<PosOrder>.Fail("Bàn này không còn đơn nào chờ thu tiền.");
        var truoc = orders.Sum(o => o.TongTien);
        var dich = PosTableRules.Merge(orders);
        // Chưa ai được giảm: hóa đơn chung có thể vừa đủ mức tối thiểu của chương trình. Không để khách trả nhiều hơn vì gộp.
        if (orders.Count > 1 && dich.GiamGia == 0)
        {
            await RepriceAsync(db, dich, ct);
            if (dich.TongTien > truoc) (dich.PhuThu, dich.TongTien) = (dich.PhuThu - (dich.TongTien - truoc), truoc);
        }
        return await SaveAsync(db, dich, ct);
    }

    /// <summary>Chuyển mọi đơn chưa thu sang bàn khác của CÙNG quầy / quán (khách đổi chỗ, ghép bàn).</summary>
    public static async Task<ServiceResult<int>> MoveTableAsync(AppDbContext db, PosTable tu, int denId, CancellationToken ct = default)
    {
        var den = await db.PosTables.FirstOrDefaultAsync(t => t.Id == denId && t.DangDung && t.TenantId == tu.TenantId
                                                              && t.StationId == tu.StationId && t.ShopId == tu.ShopId, ct);
        if (den == null || den.Id == tu.Id) return ServiceResult<int>.Fail("Chọn bàn muốn chuyển tới.");
        var orders = await db.PosOrders.Where(o => o.TableId == tu.Id
            && (o.TrangThai == PosOrderStatus.ChoThanhToan || (o.TrangThai == PosOrderStatus.DaThanhToan && o.PhucVuXongLuc == null))).ToListAsync(ct);
        var now = DateTime.Now;
        var nguon = await db.PosTables.FirstAsync(t => t.Id == tu.Id, ct);
        var ngoi = PosTableRules.CoKhachTu(nguon, orders, now);
        if (ngoi == null) return ServiceResult<int>.Fail("Bàn này đang trống.");
        // Ghép vào bàn đang có khách thì giữ giờ của người ngồi sớm hơn.
        den.CoKhachTu = PosTableRules.CoKhachTu(den, [], now) is { } cu && cu < ngoi ? cu : ngoi;
        (nguon.CoKhachTu, nguon.GoiLuc) = (null, null);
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

    /// <summary>Hủy hóa đơn (bắt buộc có lý do, ghi <see cref="PosVoid"/>): đã thu thì chỉ trong ngày, hoàn điểm đã trừ và thu lại điểm đã cộng.</summary>
    public async Task<ServiceResult<PosOrder>> CancelAsync(AppDbContext db, long orderId, string? lyDo, PosActor actor, CancellationToken ct = default)
    {
        var nguoi = actor.Ten;
        lyDo = PosEditRules.LyDo(lyDo);
        var order = await db.PosOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order == null) return ServiceResult<PosOrder>.Fail("Không tìm thấy hóa đơn.");
        if (order.TrangThai == PosOrderStatus.DaHuy) return ServiceResult<PosOrder>.Fail("Hóa đơn đã hủy trước đó.");
        if (lyDo == null) return ServiceResult<PosOrder>.Fail("Chọn lý do hủy đơn.");
        if (order.TrangThai == PosOrderStatus.ChoThanhToan) return await CancelUnpaidAsync(db, order, lyDo, actor, ct);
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
        Log(db, order, PosVoidKind.HuyDonDaThu, PosEditRules.Summary(order.Lines), order.TongTien, lyDo, actor);
        order.TrangThai = PosOrderStatus.DaHuy;
        order.LyDoHuy = Cut(lyDo, 300);
        var kq = await SaveAsync(db, order, ct);
        if (kq.Ok)
        {
            try { await PosInventory.ReturnAsync(db, order.Id, nguoi, ct); }
            catch (Exception ex) { _log.LogError(ex, "Chưa trả lại kho được cho hóa đơn hủy {So}", order.SoHoaDon); }
            // Hóa đơn điện tử đã gửi thì không rút lại được (chỗ gọi báo người dùng); chưa gửi thì bỏ, worker cũng tự kiểm lại đơn.
            try { await PosEInvoiceService.OrderCancelledAsync(db, order.Id, ct); }
            catch (Exception ex) { _log.LogError(ex, "Chưa bỏ được hóa đơn điện tử của {So}", order.SoHoaDon); }
        }
        return kq;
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
        services.AddScoped<PosAiPhotos>();
        services.AddScoped<PosBankService>();
        services.AddSingleton<EInvoiceSecretProtector>();
        services.AddSingleton<SePayEInvoiceClient>();   // giữ mã truy cập dùng lại trong 24 giờ
        services.AddScoped<PosEInvoiceService>();
        services.AddHttpClient(SePayEInvoiceClient.ClientName, c => c.Timeout = TimeSpan.FromSeconds(40));
        services.AddHostedService<PosEInvoiceWorker>();
        return services;
    }
}
