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
        bool quanTri = false, int? soTram = null, decimal giamThem = 0, string? ghiChu = null, bool tuDong = false, CancellationToken ct = default)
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

        var pending = await db.Invoices.Where(i => i.TenantId == tenantId && (i.TrangThai == InvoiceStatus.ChoThanhToan || i.TrangThai == InvoiceStatus.MotPhan)).ToListAsync(ct);
        if (pending.FirstOrDefault(i => i.DaTra > 0) is { } partial)
            return ServiceResult<Invoice>.Fail($"Hóa đơn {partial.Ma} đã trả một phần, còn thiếu {BillingRules.Money(partial.ConThieu)}. Vui lòng hoàn tất hóa đơn này trước.");
        foreach (var p in pending)
        {
            p.TrangThai = InvoiceStatus.DaHuy;
            p.GhiChu = Cut((p.GhiChu + " · Thay bằng hóa đơn mới.").Trim(' ', '·'));
        }

        var quote = await QuoteAsync(db, tenant, plan, soThang, s, soTram, giamThem, ct);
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
        await db.SaveChangesAsync(ct);
        return ServiceResult<Invoice>.Success(inv);
    }

    // ------------------------------------------------------------------ thanh toán

    public sealed record PaymentOutcome(Invoice Invoice, Payment Payment, bool VuaKichHoat, decimal TienThua);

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
        if (inv.TrangThai == InvoiceStatus.DaThanhToan)
        {
            await ActivateAsync(db, inv, nguoi, ct);
            activated = true;
        }
        await db.SaveChangesAsync(ct);
        return ServiceResult<PaymentOutcome>.Success(new PaymentOutcome(inv, payment, activated, Math.Max(0, inv.DaTra - inv.TongTien)));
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
