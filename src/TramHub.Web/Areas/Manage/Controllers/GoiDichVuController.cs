using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>
/// Gói dịch vụ của chủ đầu tư: trạng thái, chọn gói / kỳ, hóa đơn + mã VietQR, thông tin xuất hóa đơn.
/// Vào được ở MỌI trạng thái gói (kể cả tạm ngưng). Nhân viên chỉ xem trạng thái.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram)]
public class GoiDichVuController : Controller
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly BillingService _billing;
    private readonly AuditWriter _audit;
    private readonly SiteOptions _site;
    private readonly ModuleAccess _modules;

    public GoiDichVuController(AppDbContext db, ITenantContext tenant, BillingService billing, AuditWriter audit, SiteOptions site, ModuleAccess modules)
    {
        _modules = modules;
        _db = db;
        _tenant = tenant;
        _billing = billing;
        _audit = audit;
        _site = site;
    }

    private int TenantId => _tenant.TenantId ?? throw new InvalidOperationException("Thiếu chủ đầu tư.");
    private bool IsOwner => User.IsInRole(Roles.ChuDauTu);

    public async Task<IActionResult> Index(int? goi, CancellationToken ct)
    {
        var tenant = await _db.Tenants.AsNoTracking().Include(t => t.Plan).FirstAsync(t => t.Id == TenantId, ct);
        var access = SubscriptionRules.Evaluate(tenant, DateTime.Now);
        var settings = await BillingService.SettingsAsync(_db, ct);
        var offers = new List<PlanOffer>();
        var addons = new List<BillingAddon>();
        var soTram = await BillingService.BillableStationsAsync(_db, tenant.Id, ct);
        List<Invoice> invoices = new();
        Invoice? pending = null;

        if (IsOwner)
        {
            addons = await _billing.AddonsAsync(_db, tenant, settings, ct);
            var cycles = BillingRules.ParseCycles(settings.KyThanhToan);
            foreach (var p in await BillingService.PlansForSaleAsync(_db, ct))
            {
                offers.Add(new PlanOffer
                {
                    Plan = p,
                    LaGoiHienTai = !tenant.LaDungThu && tenant.PlanId == p.Id,
                    Ky = cycles.Select(c => new CycleQuote
                    {
                        SoThang = c.SoThang,
                        PhanTramGiam = c.PhanTramGiam,
                        Quote = BillingRules.Quote(p, soTram, addons, c.SoThang, c.PhanTramGiam, settings.ThueSuatPhanTram),
                    }).ToList(),
                });
            }
            invoices = await _db.Invoices.AsNoTracking().OrderByDescending(i => i.Id).Take(24).ToListAsync(ct);
            pending = invoices.FirstOrDefault(i => i.DangCho);
        }

        return View(new GoiDichVuViewModel
        {
            Tenant = tenant,
            Plan = tenant.Plan,
            Access = access,
            LaChu = IsOwner,
            SoTramTinhPhi = soTram,
            Addons = addons,
            Goi = offers,
            HoaDonCho = pending,
            HoaDon = invoices,
            CoTaiKhoanNhanTien = settings.CoTaiKhoanNhanTien,
            DienThoaiHoTro = _site.DienThoaiLienHe,
            GoiChon = goi,
            SuDung = IsOwner ? await UsageAsync(ct) : new(),
            LinkGioiThieu = IsOwner && settings.NgayThuongGioiThieu > 0 && !string.IsNullOrEmpty(tenant.Slug) ? _site.Url("/dang-ky?gt=" + tenant.Slug) : null,
            NgayThuongGioiThieu = settings.NgayThuongGioiThieu,
        });
    }

    private async Task<List<PlanUsageLine>> UsageAsync(CancellationToken ct)
    {
        var list = await PlanLimits.UsageAsync(_db, TenantId, ct);
        if (await _modules.IsEnabledAsync(SourceModule.Loyalty))
            list.Add(await AiReceiptQuota.UsageAsync(_db, TenantId, DateTime.Now, ct));
        return list;
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> TaoHoaDon(int planId, int soThang, string? maGiamGia, CancellationToken ct)
    {
        var r = await _billing.CreateInvoiceAsync(_db, TenantId, planId, soThang, User.Identity?.Name ?? "", maGiamGia: maGiamGia, ct: ct);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction(nameof(Index));
        }
        _audit.Add("Tạo hóa đơn gói dịch vụ", $"{r.Value!.Ma} – {r.Value.TenGoi} {BillingRules.KyLabel(r.Value.SoThang)} – {BillingRules.Money(r.Value.TongTien)}");
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(HoaDon), new { id = r.Value.Id });
    }

    [Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> HoaDon(long id, CancellationToken ct)
    {
        var inv = await _db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        if (inv == null) return NotFound();
        return View("~/Views/Shared/Billing/HoaDon.cshtml", await BillingViews.InvoiceAsync(_db, inv, laQuanTri: false, ct));
    }

    /// <summary>Trang hóa đơn hỏi định kỳ: đã thanh toán thì tải lại để hiện kết quả.</summary>
    [Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> TrangThai(long id, CancellationToken ct)
    {
        var inv = await _db.Invoices.AsNoTracking().Where(i => i.Id == id).Select(i => new { i.TrangThai, i.DaTra }).FirstOrDefaultAsync(ct);
        return inv == null ? NotFound() : Json(new { trangThai = (int)inv.TrangThai, daTra = inv.DaTra });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> HuyHoaDon(long id, CancellationToken ct)
    {
        var r = await _billing.CancelInvoiceAsync(_db, id, User.Identity?.Name ?? "", null, ct);
        if (!r.Ok) TempData["Error"] = r.Error;
        else
        {
            _audit.Add("Hủy hóa đơn gói dịch vụ", r.Value!.Ma);
            await _db.SaveChangesAsync(ct);
            TempData["Success"] = $"Đã hủy hóa đơn {r.Value.Ma}.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpGet, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> ThongTinHoaDon(CancellationToken ct)
    {
        var t = await _db.Tenants.AsNoTracking().FirstAsync(x => x.Id == TenantId, ct);
        return View(new ThongTinHoaDonViewModel
        {
            HoaDonTenDonVi = t.HoaDonTenDonVi ?? t.Ten,
            HoaDonMaSoThue = t.HoaDonMaSoThue,
            HoaDonDiaChi = t.HoaDonDiaChi ?? t.DiaChi,
            HoaDonEmail = t.HoaDonEmail ?? t.Email,
        });
    }

    // Thông tin xuất hóa đơn sửa được cả khi gói hết hạn (cần để thanh toán).
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> ThongTinHoaDon(ThongTinHoaDonViewModel vm, CancellationToken ct)
    {
        vm.HoaDonMaSoThue = vm.HoaDonMaSoThue?.Replace(" ", "").Trim();
        if (!ModelState.IsValid) return View(vm);
        var t = await _db.Tenants.FirstAsync(x => x.Id == TenantId, ct);
        t.HoaDonTenDonVi = Clean(vm.HoaDonTenDonVi);
        t.HoaDonMaSoThue = Clean(vm.HoaDonMaSoThue);
        t.HoaDonDiaChi = Clean(vm.HoaDonDiaChi);
        t.HoaDonEmail = Clean(vm.HoaDonEmail);
        _audit.Add("Sửa thông tin xuất hóa đơn", t.HoaDonTenDonVi);
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã lưu thông tin xuất hóa đơn (áp dụng cho hóa đơn tạo từ bây giờ).";
        return RedirectToAction(nameof(Index));
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
