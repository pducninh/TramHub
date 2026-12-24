using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Infrastructure.Shared.Billing;

/// <summary>
/// Module cung cấp số đơn vị tính phí (VD rửa xe: số khoang đang hoạt động). Module tự đăng ký —
/// nền tảng không tham chiếu bảng của module.
/// </summary>
public interface IBillableUnits
{
    SourceModule Module { get; }
    Task<int> CountAsync(AppDbContext db, int tenantId, CancellationToken ct = default);
}

/// <summary>
/// Gói dịch vụ & thu phí chủ đầu tư. Nơi DUY NHẤT đổi <see cref="Tenant.PlanId"/>, <see cref="Tenant.HetHan"/>,
/// <see cref="Tenant.LaDungThu"/> — mọi thay đổi ghi <see cref="SubscriptionHistory"/>.
/// Nhận DbContext của người gọi (trang chủ đầu tư: theo chủ đầu tư; Super Admin / tác vụ nền: hệ thống).
/// </summary>
public sealed class BillingService
{
    private readonly IEnumerable<IBillableUnits> _units;
    private readonly TimeProvider _clock;

    public BillingService(IEnumerable<IBillableUnits> units, TimeProvider clock)
    {
        _units = units;
        _clock = clock;
    }

    private DateTime Now => _clock.GetLocalNow().DateTime;

    // ------------------------------------------------------------------ cấu hình & bảng gói

    public static async Task<BillingSettings> SettingsAsync(AppDbContext db, CancellationToken ct = default) =>
        await db.BillingSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new BillingSettings();

    /// <summary>Tạo bảng gói mặc định, dòng cấu hình, và chuyển chủ đầu tư chưa có gói sang gói Chuyên nghiệp tặng 60 ngày.</summary>
    public async Task<int> EnsureSeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (!await db.Plans.AnyAsync(ct))
        {
            const PlanFeature full = PlanFeature.ZaloOaRieng | PlanFeature.ThongKeLoiNhuan | PlanFeature.DoanhNghiep;
            db.Plans.AddRange(
                new Plan { Ma = PlanCodes.DungThu, Ten = "Dùng thử", MoTa = "30 ngày miễn phí, đủ tính năng, 1 trạm.", LaDungThu = true, SoNgayDungThu = 30,
                    GioiHanTram = 1, GioiHanPhieuAiTramThang = 200, GioiHanNhanVienTram = 2, TinhNang = full, DangBan = false, ThuTu = 0 },
                new Plan { Ma = PlanCodes.CoBan, Ten = "Cơ bản", MoTa = "Tích điểm, đổi quà, Zalo OA chung, thống kê.", GiaTramThang = 199_000,
                    GioiHanPhieuAiTramThang = 500, GioiHanNhanVienTram = 3, TinhNang = PlanFeature.None, ThuTu = 1 },
                new Plan { Ma = PlanCodes.ChuyenNghiep, Ten = "Chuyên nghiệp", MoTa = "Zalo OA riêng, thống kê lợi nhuận, khách doanh nghiệp.", GiaTramThang = 399_000,
                    GioiHanPhieuAiTramThang = 3000, GioiHanNhanVienTram = 10, TinhNang = full, ThuTu = 2 },
                new Plan { Ma = PlanCodes.Chuoi, Ten = "Chuỗi", MoTa = "Từ 10 trạm: báo giá riêng, API, hỗ trợ ưu tiên.", GiaTramThang = 349_000,
                    TinhNang = full | PlanFeature.Api | PlanFeature.HoTroUuTien, DangBan = false, LienHe = true, ThuTu = 3 });
            await db.SaveChangesAsync(ct);
        }
        if (!await db.BillingSettings.AnyAsync(ct))
        {
            db.BillingSettings.Add(new BillingSettings());
            await db.SaveChangesAsync(ct);
        }

        var legacy = await db.Tenants.Where(t => t.PlanId == null).ToListAsync(ct);
        if (legacy.Count == 0) return 0;
        var pro = await db.Plans.FirstAsync(p => p.Ma == PlanCodes.ChuyenNghiep, ct);
        var today = Now.Date;
        foreach (var t in legacy)
        {
            var old = t.HetHan;
            t.PlanId = pro.Id;
            t.LaDungThu = false;
            t.HetHan ??= today.AddDays(59); // 60 ngày tính cả hôm nay
            t.SoTramDangKy = await db.Stations.IgnoreQueryFilters().CountAsync(s => s.TenantId == t.Id && s.DangHoatDong, ct);
            Log(db, t, SubscriptionChange.ChuyenDoi, pro, old, "Ưu đãi chủ đầu tư dùng sớm: tặng 60 ngày gói Chuyên nghiệp.", "Hệ thống");
        }
        await db.SaveChangesAsync(ct);
        return legacy.Count;
    }

    public static Task<List<Plan>> PlansForSaleAsync(AppDbContext db, CancellationToken ct = default) =>
        db.Plans.AsNoTracking().Where(p => !p.LaDungThu && (p.DangBan || p.LienHe)).OrderBy(p => p.ThuTu).ToListAsync(ct);

    // ------------------------------------------------------------------ báo giá & hóa đơn

    /// <summary>Số trạm tính phí = số trạm đang hoạt động (tối thiểu 1).</summary>
    public static async Task<int> BillableStationsAsync(AppDbContext db, int tenantId, CancellationToken ct = default) =>
        Math.Max(1, await db.Stations.IgnoreQueryFilters().CountAsync(s => s.TenantId == tenantId && s.DangHoatDong, ct));

    public async Task<List<BillingAddon>> AddonsAsync(AppDbContext db, Tenant tenant, BillingSettings s, CancellationToken ct = default)
    {
        var list = new List<BillingAddon>();
        foreach (var u in _units)
        {
            if (!TenantModules.IsAvailable(tenant, u.Module)) continue;
            var (moTa, donVi, gia) = u.Module switch
            {
                SourceModule.CarWash => ("Rửa xe tự động IoT", "khoang", s.GiaRuaXeKhoangThang),
                SourceModule.Pos => ("Bán hàng POS", "trạm", s.GiaPosTramThang),
                _ => ("", "", 0m),
            };
            if (gia <= 0) continue;
            var n = await u.CountAsync(db, tenant.Id, ct);
            if (n > 0) list.Add(new BillingAddon(moTa, donVi, n, gia));
        }
        return list;
    }

    public async Task<InvoiceQuote> QuoteAsync(AppDbContext db, Tenant tenant, Plan plan, int soThang, BillingSettings s,
        int? soTram = null, decimal giamThem = 0, CancellationToken ct = default)
    {
        var cycle = BillingRules.ParseCycles(s.KyThanhToan).FirstOrDefault(c => c.SoThang == soThang);
        var tram = soTram ?? await BillableStationsAsync(db, tenant.Id, ct);
        return BillingRules.Quote(plan, tram, await AddonsAsync(db, tenant, s, ct), soThang, cycle?.PhanTramGiam ?? 0, s.ThueSuatPhanTram, giamThem);
    }

    /// <summary>
    /// Tạo hóa đơn gia hạn / chuyển gói. Mỗi chủ đầu tư chỉ có MỘT hóa đơn đang chờ: hóa đơn chờ chưa trả đồng nào
    /// được hủy và thay bằng hóa đơn mới. <paramref name="quanTri"/> = Super Admin (được chọn gói báo giá riêng, kỳ bất kỳ, giảm thêm).
    /// </summary>
    public async Task<ServiceResult<Invoice>> CreateInvoiceAsync(AppDbContext db, int tenantId, int planId, int soThang, string nguoiTao,
        bool quanTri = false, int? soTram = null, decimal giamThem = 0, string? ghiChu = null, bool tuDong = false, string? maGiamGia = null,
        CancellationToken ct = default)
    {
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant == null) return ServiceResult<Invoice>.Fail("Không tìm thấy chủ đầu tư.");
        var plan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == planId, ct);
        if (plan == null || plan.LaDungThu) return ServiceResult<Invoice>.Fail("Gói không hợp lệ.");
        if (!quanTri && !plan.DangBan)
            return ServiceResult<Invoice>.Fail(plan.LienHe ? $"Gói {plan.Ten} báo giá riêng — vui lòng liên hệ để được tư vấn." : "Gói này hiện không mở bán.");
        if (soThang is < 1 or > 36) return ServiceResult<Invoice>.Fail("Số tháng không hợp lệ.");

        var s = await SettingsAsync(db, ct);
        if (!quanTri && BillingRules.ParseCycles(s.KyThanhToan).All(c => c.SoThang != soThang))
            return ServiceResult<Invoice>.Fail("Kỳ thanh toán không hợp lệ.");

        Coupon? coupon = null;
        if (!string.IsNullOrWhiteSpace(maGiamGia))
        {
            var ma = CouponRules.Normalize(maGiamGia);
            coupon = ma == null ? null : await db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Ma == ma, ct);
            var daTra = await db.Invoices.AnyAsync(i => i.TenantId == tenantId && i.TrangThai == InvoiceStatus.DaThanhToan, ct);
            if (CouponRules.Problem(coupon, Now, daTra) is { } loi) return ServiceResult<Invoice>.Fail(loi);
        }

        var pending = await db.Invoices.Where(i => i.TenantId == tenantId && (i.TrangThai == InvoiceStatus.ChoThanhToan || i.TrangThai == InvoiceStatus.MotPhan)).ToListAsync(ct);
        if (pending.FirstOrDefault(i => i.DaTra > 0) is { } partial)
            return ServiceResult<Invoice>.Fail($"Hóa đơn {partial.Ma} đã trả một phần, còn thiếu {BillingRules.Money(partial.ConThieu)}. Vui lòng hoàn tất hóa đơn này trước.");
        foreach (var p in pending)
        {
            p.TrangThai = InvoiceStatus.DaHuy;
            p.GhiChu = Cut((p.GhiChu + " · Thay bằng hóa đơn mới.").Trim(' ', '·'));
        }

        var quote = await QuoteAsync(db, tenant, plan, soThang, s, soTram, giamThem, ct);
        decimal tienGiamMa = 0;
        if (coupon != null)
        {
            // Mã giảm tính trên số tiền đã giảm theo kỳ (trước thuế).
            tienGiamMa = CouponRules.Discount(coupon, quote.TienTruocGiam - quote.TienGiam);
            quote = await QuoteAsync(db, tenant, plan, soThang, s, soTram, giamThem + tienGiamMa, ct);
        }
        var today = Now.Date;
        var invoice = new Invoice
        {
            TenantId = tenantId,
            PlanId = plan.Id,
            TenGoi = plan.Ten,
            SoTram = (int)quote.Lines[0].SoLuong,
            SoThang = soThang,
            ChiTiet = BillingRules.SerializeLines(quote.Lines),
            TienTruocGiam = quote.TienTruocGiam,
            PhanTramGiam = quote.PhanTramGiam,
            TienGiam = quote.TienGiam,
            ThueSuatPhanTram = quote.ThueSuatPhanTram,
            TienThue = quote.TienThue,
            TongTien = quote.TongTien,
            NgayTao = Now,
            // Còn hạn: hạn trả = ngày hết hạn; đã quá hạn / dùng thử hết: trả trong ngày.
            HanThanhToan = tenant.HetHan is DateTime h && h.Date >= today ? h.Date : today,
            TuDongTao = tuDong,
            NguoiTao = nguoiTao,
            GhiChu = Cut(ghiChu),
            HoaDonTenDonVi = tenant.HoaDonTenDonVi ?? tenant.Ten,
            HoaDonMaSoThue = tenant.HoaDonMaSoThue,
            HoaDonDiaChi = tenant.HoaDonDiaChi ?? tenant.DiaChi,
            HoaDonEmail = tenant.HoaDonEmail ?? tenant.Email,
            MaGiamGia = coupon?.Ma,
            TienGiamMa = tienGiamMa,
        };
        if (invoice.TongTien <= 0) return ServiceResult<Invoice>.Fail("Số tiền hóa đơn phải lớn hơn 0.");
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(ct);
        invoice.Ma = BillingRules.InvoiceCode(invoice.Id);
        await db.SaveChangesAsync(ct);
        return ServiceResult<Invoice>.Success(invoice);
    }

    public async Task<ServiceResult<Invoice>> CancelInvoiceAsync(AppDbContext db, long invoiceId, string nguoi, string? lyDo, CancellationToken ct = default)
    {
        var inv = await db.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (inv == null) return ServiceResult<Invoice>.Fail("Không tìm thấy hóa đơn.");
        if (!inv.DangCho) return ServiceResult<Invoice>.Fail("Hóa đơn không còn ở trạng thái chờ thanh toán.");
        if (inv.DaTra > 0) return ServiceResult<Invoice>.Fail("Hóa đơn đã trả một phần, không hủy được — liên hệ quản trị nền tảng.");
        inv.TrangThai = InvoiceStatus.DaHuy;
        inv.GhiChu = Cut($"{inv.GhiChu} · Hủy bởi {nguoi}{(string.IsNullOrWhiteSpace(lyDo) ? "" : ": " + lyDo.Trim())}".Trim(' ', '·'));
        await CloseProofsAsync(db, inv, PaymentProofStatus.TuChoi, "Hóa đơn đã hủy", nguoi, ct);
        await db.SaveChangesAsync(ct);
        return ServiceResult<Invoice>.Success(inv);
    }

    // ------------------------------------------------------------------ thanh toán

    /// <param name="NguoiGioiThieu">Chủ đầu tư vừa được thưởng ngày vì đã giới thiệu (để báo tin), nếu có.</param>
    public sealed record PaymentOutcome(Invoice Invoice, Payment Payment, bool VuaKichHoat, decimal TienThua, Tenant? NguoiGioiThieu = null, int NgayThuong = 0);

    /// <summary>
    /// Ghi nhận tiền về cho hóa đơn. Đủ tiền (cho phép thiếu <see cref="BillingSettings.TienThieuChoPhep"/>) → kích hoạt kỳ mới
    /// ngay. Mã giao dịch ngân hàng trùng → từ chối (không cộng hai lần).
    /// </summary>
    public async Task<ServiceResult<PaymentOutcome>> RecordPaymentAsync(AppDbContext db, long invoiceId, decimal soTien, PaymentSource nguon,
        string? maGiaoDich, string? noiDung, string nguoi, string? ghiChu = null, CancellationToken ct = default)
    {
        if (soTien <= 0) return ServiceResult<PaymentOutcome>.Fail("Số tiền phải lớn hơn 0.");
        maGiaoDich = string.IsNullOrWhiteSpace(maGiaoDich) ? null : maGiaoDich.Trim();
        if (maGiaoDich != null && await db.Payments.IgnoreQueryFilters().AnyAsync(p => p.MaGiaoDich == maGiaoDich, ct))
            return ServiceResult<PaymentOutcome>.Fail($"Giao dịch {maGiaoDich} đã được ghi nhận trước đó.");

        var inv = await db.Invoices.FirstOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (inv == null) return ServiceResult<PaymentOutcome>.Fail("Không tìm thấy hóa đơn.");
        if (!inv.DangCho) return ServiceResult<PaymentOutcome>.Fail($"Hóa đơn {inv.Ma} đang ở trạng thái \"{InvoiceStatuses.Label(inv.TrangThai)}\".");

        var s = await SettingsAsync(db, ct);
        var payment = new Payment
        {
            TenantId = inv.TenantId,
            InvoiceId = inv.Id,
            SoTien = soTien,
            Nguon = nguon,
            MaGiaoDich = maGiaoDich,
            NoiDung = Cut(noiDung),
            ThoiGian = Now,
            NguoiXacNhan = nguoi,
            GhiChu = Cut(ghiChu),
        };
        db.Payments.Add(payment);
        inv.DaTra += soTien;
        inv.TrangThai = BillingRules.StatusAfterPayment(inv.TongTien, inv.DaTra, s.TienThieuChoPhep);

        var activated = false;
        Tenant? referrer = null;
        if (inv.TrangThai == InvoiceStatus.DaThanhToan)
        {
            await CloseProofsAsync(db, inv, PaymentProofStatus.DaXacNhan, null, nguoi, ct);
            await ActivateAsync(db, inv, nguoi, ct);
            activated = true;
            if (inv.MaGiamGia != null && await db.Coupons.FirstOrDefaultAsync(c => c.Ma == inv.MaGiamGia, ct) is { } coupon)
                coupon.DaDung++;
            referrer = await RewardReferralAsync(db, inv.TenantId, s, ct);
            await AccrueAgentCommissionAsync(db, inv, ct);
        }
        await db.SaveChangesAsync(ct);
        return ServiceResult<PaymentOutcome>.Success(new PaymentOutcome(inv, payment, activated, Math.Max(0, inv.DaTra - inv.TongTien),
            referrer, referrer != null ? s.NgayThuongGioiThieu : 0));
    }

    /// <summary>Hóa đơn của chủ đầu tư do đại lý mang về được trả đủ (trong thời hạn hưởng) → ghi một dòng hoa hồng (một hóa đơn một dòng).</summary>
    private async Task AccrueAgentCommissionAsync(AppDbContext db, Invoice inv, CancellationToken ct)
    {
        var t = await db.Tenants.AsNoTracking().FirstAsync(x => x.Id == inv.TenantId, ct);
        if (t.DaiLyId is not int agentId || t.DaiLyGanLuc is not DateTime gan) return;
        var agent = await db.Agents.AsNoTracking().FirstOrDefaultAsync(a => a.Id == agentId, ct);
        if (agent == null || !agent.DangHoatDong) return;
        if (await db.AgentCommissions.AnyAsync(c => c.InvoiceId == inv.Id, ct)) return;
        var tien = AgentRules.Commission(inv.TongTien, inv.TienThue, agent.TyLeHoaHong, gan, agent.SoThangHuong, Now);
        if (tien == null) return;
        db.AgentCommissions.Add(new AgentCommission
        {
            AgentId = agent.Id, TenantId = inv.TenantId, InvoiceId = inv.Id,
            TienTinh = Math.Max(0, inv.TongTien - inv.TienThue), TyLe = agent.TyLeHoaHong, SoTien = tien.Value, TaoLuc = Now,
        });
    }

    private async Task ActivateAsync(AppDbContext db, Invoice inv, string nguoi, CancellationToken ct)
    {
        var tenant = await db.Tenants.FirstAsync(t => t.Id == inv.TenantId, ct);
        var plan = await db.Plans.AsNoTracking().FirstAsync(p => p.Id == inv.PlanId, ct);
        var oldPlan = tenant.PlanId is int pid ? await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid, ct) : null;
        var today = Now.Date;
        var old = tenant.HetHan;

        DateTime start, end;
        string note;
        var conLai = old is DateTime h && h.Date >= today ? (h.Date - today).Days + 1 : 0;
        if (!tenant.LaDungThu && oldPlan != null && oldPlan.Id != plan.Id && conLai > 0)
        {
            // Đổi gói giữa kỳ: quy đổi ngày còn lại theo giá, kỳ mới tính từ hôm nay.
            var quyDoi = SubscriptionRules.QuyDoiNgayConLai(conLai, oldPlan.GiaTramThang, plan.GiaTramThang);
            start = today;
            end = today.AddDays(quyDoi).AddMonths(inv.SoThang).AddDays(-1);
            note = $"Đổi gói {oldPlan.Ten} → {plan.Ten}: {conLai} ngày còn lại quy đổi thành {quyDoi} ngày.";
        }
        else
        {
            // Cùng gói hoặc từ dùng thử: nối tiếp ngày còn lại (trả sớm không mất ngày).
            start = SubscriptionRules.NgayBatDauKyMoi(old, today);
            end = SubscriptionRules.HetHanSauGiaHan(old, inv.SoThang, today);
            note = tenant.LaDungThu ? "Chuyển từ dùng thử sang trả phí (giữ ngày dùng thử còn lại)." : $"Gia hạn {BillingRules.KyLabel(inv.SoThang)}.";
        }

        tenant.PlanId = plan.Id;
        tenant.HetHan = end;
        tenant.LaDungThu = false;
        tenant.SoTramDangKy = inv.SoTram;
        inv.KyTu = start;
        inv.KyDen = end;
        inv.NgayThanhToan = Now;
        if (inv.DaTra > inv.TongTien) note += $" Chuyển thừa {BillingRules.Money(inv.DaTra - inv.TongTien)}.";
        Log(db, tenant, SubscriptionChange.ThanhToan, plan, old, $"Hóa đơn {inv.Ma}: {note}", nguoi, inv.Id);
    }

    /// <summary>
    /// Lần trả phí đầu tiên của chủ đầu tư được giới thiệu: tặng <see cref="BillingSettings.NgayThuongGioiThieu"/> ngày cho cả hai bên
    /// (chỉ một lần). Người giới thiệu đang không giới hạn / ngừng hoạt động thì chỉ người được giới thiệu nhận.
    /// </summary>
    private async Task<Tenant?> RewardReferralAsync(AppDbContext db, int tenantId, BillingSettings s, CancellationToken ct)
    {
        if (s.NgayThuongGioiThieu <= 0) return null;
        var t = await db.Tenants.Include(x => x.Plan).FirstAsync(x => x.Id == tenantId, ct);
        if (t.GioiThieuBoiId is not int refId || t.DaThuongGioiThieu || refId == t.Id) return null;
        t.DaThuongGioiThieu = true;
        var days = s.NgayThuongGioiThieu;

        var old = t.HetHan;
        t.HetHan = SubscriptionRules.CongNgay(t.HetHan, days, Now);
        Log(db, t, SubscriptionChange.ThuongGioiThieu, t.Plan, old, $"+{days} ngày: được giới thiệu, trả phí lần đầu.", "Hệ thống");

        var r = await db.Tenants.Include(x => x.Plan).FirstOrDefaultAsync(x => x.Id == refId, ct);
        if (r == null || !r.DangHoatDong || r.HetHan == null) return null;
        var oldR = r.HetHan;
        r.HetHan = SubscriptionRules.CongNgay(r.HetHan, days, Now);
        Log(db, r, SubscriptionChange.ThuongGioiThieu, r.Plan, oldR, $"+{days} ngày: giới thiệu {t.Ten} trả phí lần đầu.", "Hệ thống");
        return r;
    }

    // ------------------------------------------------------------------ dùng thử & điều chỉnh của Super Admin

    public async Task<ServiceResult<Tenant>> StartTrialAsync(AppDbContext db, Tenant tenant, string nguoi, CancellationToken ct = default)
    {
        var plan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Ma == PlanCodes.DungThu, ct);
        if (plan == null) return ServiceResult<Tenant>.Fail("Chưa có gói dùng thử.");
        var old = tenant.HetHan;
        tenant.PlanId = plan.Id;
        tenant.LaDungThu = true;
        tenant.HetHan = SubscriptionRules.HetHanDungThu(Now, plan.SoNgayDungThu);
        Log(db, tenant, SubscriptionChange.DungThu, plan, old, $"Dùng thử {plan.SoNgayDungThu} ngày.", nguoi);
        return ServiceResult<Tenant>.Success(tenant);
    }

    public async Task<ServiceResult<Tenant>> ExtendTrialAsync(AppDbContext db, int tenantId, string lyDo, string nguoi, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(lyDo)) return ServiceResult<Tenant>.Fail("Vui lòng ghi lý do gia hạn dùng thử.");
        var t = await db.Tenants.Include(x => x.Plan).FirstOrDefaultAsync(x => x.Id == tenantId, ct);
        if (t == null) return ServiceResult<Tenant>.Fail("Không tìm thấy chủ đầu tư.");
        if (!t.LaDungThu) return ServiceResult<Tenant>.Fail("Chủ đầu tư không ở gói dùng thử.");
        if (t.DaGiaHanDungThu) return ServiceResult<Tenant>.Fail("Đã gia hạn dùng thử một lần — không gia hạn thêm được.");
        var old = t.HetHan;
        t.HetHan = SubscriptionRules.CongNgay(t.HetHan, SubscriptionRules.SoNgayGiaHanDungThu, Now);
        t.DaGiaHanDungThu = true;
        Log(db, t, SubscriptionChange.GiaHanDungThu, t.Plan, old, lyDo, nguoi);
        await db.SaveChangesAsync(ct);
        return ServiceResult<Tenant>.Success(t);
    }

    public async Task<ServiceResult<Tenant>> GrantDaysAsync(AppDbContext db, int tenantId, int soNgay, string lyDo, string nguoi, CancellationToken ct = default)
    {
        if (soNgay is < 1 or > 365) return ServiceResult<Tenant>.Fail("Số ngày tặng từ 1 đến 365.");
        if (string.IsNullOrWhiteSpace(lyDo)) return ServiceResult<Tenant>.Fail("Vui lòng ghi lý do tặng ngày.");
        var t = await db.Tenants.Include(x => x.Plan).FirstOrDefaultAsync(x => x.Id == tenantId, ct);
        if (t == null) return ServiceResult<Tenant>.Fail("Không tìm thấy chủ đầu tư.");
        if (t.HetHan == null) return ServiceResult<Tenant>.Fail("Chủ đầu tư đang dùng không giới hạn thời gian.");
        var old = t.HetHan;
        t.HetHan = SubscriptionRules.CongNgay(t.HetHan, soNgay, Now);
        Log(db, t, SubscriptionChange.TangNgay, t.Plan, old, $"+{soNgay} ngày: {lyDo.Trim()}", nguoi);
        await db.SaveChangesAsync(ct);
        return ServiceResult<Tenant>.Success(t);
    }

    /// <summary>Super Admin đặt thẳng gói + hạn (null = không giới hạn), VD hợp đồng ký ngoài, tài khoản nội bộ.</summary>
    public async Task<ServiceResult<Tenant>> SetPlanAsync(AppDbContext db, int tenantId, int planId, DateTime? hetHan, string lyDo, string nguoi, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(lyDo)) return ServiceResult<Tenant>.Fail("Vui lòng ghi lý do.");
        var t = await db.Tenants.FirstOrDefaultAsync(x => x.Id == tenantId, ct);
        if (t == null) return ServiceResult<Tenant>.Fail("Không tìm thấy chủ đầu tư.");
        var plan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == planId, ct);
        if (plan == null) return ServiceResult<Tenant>.Fail("Gói không hợp lệ.");
        var old = t.HetHan;
        t.PlanId = plan.Id;
        t.LaDungThu = plan.LaDungThu;
        t.HetHan = hetHan?.Date;
        Log(db, t, SubscriptionChange.DoiGoi, plan, old, lyDo, nguoi);
        await db.SaveChangesAsync(ct);
        return ServiceResult<Tenant>.Success(t);
    }

    // ------------------------------------------------------------------ tác vụ định kỳ

    /// <summary>
    /// Tạo sẵn hóa đơn gia hạn cho chủ đầu tư trả phí còn ≤ 15 ngày (hoặc đang ân hạn), chưa có hóa đơn chờ,
    /// và chưa được tạo hóa đơn trong 15 ngày qua (tránh tạo lại hóa đơn chủ đầu tư vừa hủy).
    /// </summary>
    public async Task<int> CreateRenewalInvoicesAsync(AppDbContext db, CancellationToken ct = default)
    {
        var today = Now.Date;
        var from = today.AddDays(-SubscriptionRules.SoNgayAnHan);
        var to = today.AddDays(SubscriptionRules.SoNgayNhacTruoc);
        var recent = Now.AddDays(-SubscriptionRules.SoNgayNhacTruoc);
        var due = await db.Tenants.AsNoTracking()
            .Where(t => t.DangHoatDong && !t.LaDungThu && t.PlanId != null && t.HetHan != null && t.HetHan >= from && t.HetHan <= to)
            .Where(t => !db.Invoices.Any(i => i.TenantId == t.Id && (i.TrangThai == InvoiceStatus.ChoThanhToan || i.TrangThai == InvoiceStatus.MotPhan || i.NgayTao >= recent)))
            .Select(t => new { t.Id, PlanId = t.PlanId!.Value })
            .ToListAsync(ct);

        var n = 0;
        foreach (var t in due)
        {
            var plan = await db.Plans.AsNoTracking().FirstAsync(p => p.Id == t.PlanId, ct);
            if (plan.LaDungThu || plan.GiaTramThang <= 0) continue;
            var lastMonths = await db.Invoices.Where(i => i.TenantId == t.Id && i.TrangThai == InvoiceStatus.DaThanhToan)
                .OrderByDescending(i => i.NgayThanhToan).Select(i => (int?)i.SoThang).FirstOrDefaultAsync(ct) ?? 1;
            var r = await CreateInvoiceAsync(db, t.Id, plan.Id, lastMonths, "Hệ thống", quanTri: true, tuDong: true,
                ghiChu: "Hóa đơn gia hạn tự động.", ct: ct);
            if (r.Ok) n++;
        }
        return n;
    }

    /// <summary>Email nhận thông báo: email xuất hóa đơn → email chủ đầu tư → email tài khoản chủ đầu tư.</summary>
    public static async Task<string?> OwnerEmailAsync(AppDbContext db, Tenant t, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(t.HoaDonEmail)) return t.HoaDonEmail;
        if (!string.IsNullOrWhiteSpace(t.Email)) return t.Email;
        var ownerRole = await db.Roles.Where(r => r.Name == Roles.ChuDauTu).Select(r => r.Id).FirstOrDefaultAsync(ct);
        return await db.Users.Where(u => u.TenantId == t.Id && u.Email != null && db.UserRoles.Any(r => r.UserId == u.Id && r.RoleId == ownerRole))
            .Select(u => u.Email).FirstOrDefaultAsync(ct);
    }

    /// <summary>Nhắc gia hạn qua email theo cùng lịch nhắc Zalo (<see cref="SubscriptionRules.NenNhac"/>).</summary>
    public static async Task<int> EmailRenewalRemindersAsync(AppDbContext db, Email.EmailQueue email, DateTime now, CancellationToken ct = default)
    {
        if (!email.Options.Enabled) return 0;
        var tenants = await db.Tenants.Where(t => t.DangHoatDong && t.HetHan != null).ToListAsync(ct);
        var n = 0;
        foreach (var t in tenants)
        {
            var a = SubscriptionRules.Evaluate(t, now);
            if (!SubscriptionRules.NenNhac(a)) continue;
            var den = await OwnerEmailAsync(db, t, ct);
            var hanhDong = a.TrangThai == TenantLifecycle.DungThu ? "Chọn gói để tiếp tục dùng" : "Gia hạn ngay";
            if (email.Add(db, den, "nhac-gia-han", $"{t.Ten}: {SubscriptionRules.Describe(a)}", new[]
                {
                    $"Xin chào {t.Ten},",
                    SubscriptionRules.Describe(a),
                    "Thanh toán bằng mã QR chuyển khoản trong trang Gói dịch vụ — gói kích hoạt ngay khi nhận tiền. Dữ liệu của bạn luôn được giữ.",
                }, hanhDong, email.Options.Url("/Manage/GoiDichVu"), t.Id)) n++;
        }
        await db.SaveChangesAsync(ct);
        return n;
    }

    // ------------------------------------------------------------------ mở tạm theo ảnh chuyển khoản

    /// <summary>Chủ đầu tư có được mở tạm thêm lần nữa không (chưa bị đánh dấu gian lận, không có lần mở tạm khác đang chạy, hóa đơn chưa từng mở tạm).</summary>
    public async Task<string?> ProvisionBlockedAsync(AppDbContext db, Invoice inv, CancellationToken ct = default)
    {
        var proofs = await db.PaymentProofs.IgnoreQueryFilters().AsNoTracking().Where(p => p.TenantId == inv.TenantId)
            .Select(p => new { p.TrangThai, p.LaGianLan, p.TamKichHoatDen, p.GuiLuc }).ToListAsync(ct);
        if (proofs.Any(p => p.LaGianLan)) return "Tài khoản từng gửi ảnh chuyển khoản không hợp lệ — chờ quản trị đối soát";
        if (proofs.Any(p => p.TrangThai == PaymentProofStatus.TamKichHoat)) return "Đang có một lần mở tạm chờ đối soát";
        // Lần mở tạm trước không thành (hết hạn / bị từ chối / hủy hóa đơn) trong 90 ngày → chờ quản trị.
        var since = Now.AddDays(-PaymentProofRules.SoNgayChanMoTamLai);
        if (proofs.Any(p => p.TamKichHoatDen != null && p.GuiLuc >= since && p.TrangThai is PaymentProofStatus.HetHan or PaymentProofStatus.TuChoi))
            return "Lần mở tạm trước chưa đối soát được tiền";
        return null;
    }

    /// <summary>
    /// Ghi ảnh chuyển khoản đã kiểm. <paramref name="khop"/> = ảnh khớp hóa đơn và được phép → mở tạm đến hết
    /// <see cref="PaymentProofRules.HanMoTam"/> (<see cref="Tenant.TamKichHoatDen"/>, KHÔNG đổi hạn thật); ngược lại chờ Super Admin.
    /// </summary>
    public async Task AddProofAsync(AppDbContext db, Invoice inv, PaymentProof proof, bool khop, string nguoi, CancellationToken ct = default)
    {
        proof.TenantId = inv.TenantId;
        proof.InvoiceId = inv.Id;
        proof.GuiLuc = Now;
        proof.NguoiGui = nguoi;
        proof.TrangThai = khop ? PaymentProofStatus.TamKichHoat : PaymentProofStatus.ChoXuLy;
        db.PaymentProofs.Add(proof);
        if (khop)
        {
            var den = PaymentProofRules.HanMoTam(Now);
            proof.TamKichHoatDen = den;
            var tenant = await db.Tenants.Include(t => t.Plan).FirstAsync(t => t.Id == inv.TenantId, ct);
            tenant.TamKichHoatDen = den;
            Log(db, tenant, SubscriptionChange.MoTam, tenant.Plan, tenant.HetHan,
                $"Hóa đơn {inv.Ma}: ảnh chuyển khoản khớp — mở tạm đến hết {den:dd/MM/yyyy}, chờ đối soát.", nguoi, inv.Id);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Super Admin từ chối ảnh (không thấy tiền về). Đang mở tạm thì đóng ngay; <paramref name="gianLan"/> chặn mở tạm về sau.</summary>
    public async Task<ServiceResult<PaymentProof>> RejectProofAsync(AppDbContext db, long proofId, string lyDo, bool gianLan, string nguoi, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(lyDo)) return ServiceResult<PaymentProof>.Fail("Vui lòng ghi lý do từ chối.");
        var p = await db.PaymentProofs.Include(x => x.Invoice).FirstOrDefaultAsync(x => x.Id == proofId, ct);
        if (p == null) return ServiceResult<PaymentProof>.Fail("Không tìm thấy ảnh chuyển khoản.");
        if (!p.DangMo) return ServiceResult<PaymentProof>.Fail("Ảnh này đã được xử lý.");
        var wasOpen = p.TrangThai == PaymentProofStatus.TamKichHoat;
        p.TrangThai = PaymentProofStatus.TuChoi;
        p.LaGianLan = gianLan;
        p.LyDo = Cut(lyDo.Trim());
        p.XuLyLuc = Now;
        p.NguoiXuLy = nguoi;
        if (wasOpen) await EndProvisionAsync(db, p.TenantId, SubscriptionChange.HuyMoTam, $"Hóa đơn {p.Invoice?.Ma}: từ chối ảnh chuyển khoản — {lyDo.Trim()}", nguoi, p.InvoiceId, ct);
        await db.SaveChangesAsync(ct);
        return ServiceResult<PaymentProof>.Success(p);
    }

    /// <summary>Việc hằng ngày: lần mở tạm quá hạn mà chưa đối soát → hết hạn, gói về trạng thái thật. Trả các ảnh vừa hết hạn (để báo tin).</summary>
    public async Task<List<PaymentProof>> ExpireProofsAsync(AppDbContext db, CancellationToken ct = default)
    {
        var today = Now.Date;
        var list = await db.PaymentProofs.Include(x => x.Invoice)
            .Where(x => x.TrangThai == PaymentProofStatus.TamKichHoat && x.TamKichHoatDen < today).ToListAsync(ct);
        foreach (var p in list)
        {
            p.TrangThai = PaymentProofStatus.HetHan;
            p.XuLyLuc = Now;
            p.NguoiXuLy = "hệ thống";
            await EndProvisionAsync(db, p.TenantId, SubscriptionChange.HetMoTam, $"Hóa đơn {p.Invoice?.Ma}: hết hạn mở tạm, chưa đối soát được tiền.", "hệ thống", p.InvoiceId, ct);
        }
        await db.SaveChangesAsync(ct);
        return list;
    }

    private async Task EndProvisionAsync(AppDbContext db, int tenantId, SubscriptionChange loai, string note, string nguoi, long invoiceId, CancellationToken ct)
    {
        var t = await db.Tenants.Include(x => x.Plan).FirstAsync(x => x.Id == tenantId, ct);
        if (t.TamKichHoatDen == null) return;
        t.TamKichHoatDen = null;
        Log(db, t, loai, t.Plan, t.HetHan, note, nguoi, invoiceId);
    }

    /// <summary>Hóa đơn trả đủ / bị hủy → đóng các ảnh còn mở và bỏ mở tạm (trả đủ thì hạn thật thay thế).</summary>
    private async Task CloseProofsAsync(AppDbContext db, Invoice inv, PaymentProofStatus status, string? lyDo, string nguoi, CancellationToken ct)
    {
        var open = await db.PaymentProofs.Where(p => p.InvoiceId == inv.Id
            && (p.TrangThai == PaymentProofStatus.TamKichHoat || p.TrangThai == PaymentProofStatus.ChoXuLy)).ToListAsync(ct);
        if (open.Count == 0) return;
        foreach (var p in open)
        {
            p.TrangThai = status;
            p.LyDo = lyDo;
            p.XuLyLuc = Now;
            p.NguoiXuLy = nguoi;
        }
        if (open.Any(p => p.TamKichHoatDen != null))
        {
            var t = await db.Tenants.FirstAsync(x => x.Id == inv.TenantId, ct);
            t.TamKichHoatDen = null;
        }
    }

    // ------------------------------------------------------------------

    private void Log(AppDbContext db, Tenant t, SubscriptionChange loai, Plan? plan, DateTime? hetHanCu, string? ghiChu, string nguoi, long? invoiceId = null) =>
        db.SubscriptionHistories.Add(new SubscriptionHistory
        {
            TenantId = t.Id,
            Loai = loai,
            PlanId = plan?.Id,
            TenGoi = plan?.Ten ?? "",
            HetHanCu = hetHanCu,
            HetHanMoi = t.HetHan,
            InvoiceId = invoiceId,
            GhiChu = Cut(ghiChu),
            NguoiThucHien = nguoi,
            ThoiGian = Now,
        });

    private static string? Cut(string? s) => s == null ? null : s.Length > 500 ? s[..500] : s;
}
