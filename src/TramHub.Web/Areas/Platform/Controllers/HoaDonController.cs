using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Platform.Controllers;

/// <summary>Super Admin: hóa đơn phí dịch vụ của mọi chủ đầu tư — xác nhận tiền về, hủy, tạo hóa đơn báo giá riêng.</summary>
[Area("Platform"), Authorize(Policy = Policies.SuperAdmin)]
public class HoaDonController : Controller
{
    private readonly AppDbContext _db;
    private readonly BillingService _billing;
    private readonly AuditWriter _audit;
    private readonly BillingNotifier _notify;

    public HoaDonController(AppDbContext db, BillingService billing, AuditWriter audit, BillingNotifier notify)
    {
        _db = db;
        _billing = billing;
        _audit = audit;
        _notify = notify;
    }

    public async Task<IActionResult> Index(string? trangThai = "cho", string? q = null, CancellationToken ct = default)
    {
        var query = _db.Invoices.AsNoTracking().Include(i => i.Tenant).AsQueryable();
        query = trangThai switch
        {
            "cho" => query.Where(i => i.TrangThai == InvoiceStatus.ChoThanhToan || i.TrangThai == InvoiceStatus.MotPhan),
            "da" => query.Where(i => i.TrangThai == InvoiceStatus.DaThanhToan),
            "huy" => query.Where(i => i.TrangThai == InvoiceStatus.DaHuy),
            "anh" => query.Where(i => _db.PaymentProofs.IgnoreQueryFilters().Any(p => p.InvoiceId == i.Id && (p.TrangThai == PaymentProofStatus.TamKichHoat || p.TrangThai == PaymentProofStatus.ChoXuLy))),
            _ => query,
        };
        var items = await query.OrderByDescending(i => i.Id).Take(500).ToListAsync(ct);
        var key = TextNormalizer.Key(q);
        if (key.Length > 0)
            items = items.Where(i => TextNormalizer.Key(i.Ma).Contains(key) || TextNormalizer.Key(i.Tenant?.Ten).Contains(key)
                || TextNormalizer.Key(i.Tenant?.SoDienThoai).Contains(key)).ToList();

        var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var pending = await _db.Invoices.AsNoTracking()
            .Where(i => i.TrangThai == InvoiceStatus.ChoThanhToan || i.TrangThai == InvoiceStatus.MotPhan)
            .Select(i => new { i.TongTien, i.DaTra }).ToListAsync(ct);
        return View(new HoaDonListViewModel
        {
            Items = items,
            TrangThai = trangThai,
            TuKhoa = q,
            SoCho = pending.Count,
            TienCho = pending.Sum(p => Math.Max(0, p.TongTien - p.DaTra)),
            SoAnhCho = await _db.PaymentProofs.IgnoreQueryFilters().CountAsync(p => p.TrangThai == PaymentProofStatus.TamKichHoat || p.TrangThai == PaymentProofStatus.ChoXuLy, ct),
            DaThuThangNay = await _db.Payments.Where(p => p.ThoiGian >= monthStart).SumAsync(p => (decimal?)p.SoTien, ct) ?? 0,
        });
    }

    public async Task<IActionResult> ChiTiet(long id, CancellationToken ct)
    {
        var inv = await _db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
        if (inv == null) return NotFound();
        return View("~/Views/Shared/Billing/HoaDon.cshtml", await BillingViews.InvoiceAsync(_db, inv, laQuanTri: true, ct));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> XacNhan(long id, string? soTien, string? maGiaoDich, string? ghiChu, CancellationToken ct)
    {
        var digits = new string((soTien ?? "").Where(char.IsAsciiDigit).ToArray());
        if (!decimal.TryParse(digits, out var amount) || amount <= 0)
        {
            TempData["Error"] = "Số tiền không hợp lệ.";
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        var r = await _billing.RecordPaymentAsync(_db, id, amount, PaymentSource.XacNhanTay, maGiaoDich, null, User.Identity?.Name ?? "", ghiChu, ct);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction(nameof(ChiTiet), new { id });
        }
        var o = r.Value!;
        var tenant = await _db.Tenants.AsNoTracking().FirstAsync(t => t.Id == o.Invoice.TenantId, ct);
        await _notify.PaymentAsync(_db, o, amount, ct);
        _audit.Add("Xác nhận thanh toán", $"{o.Invoice.Ma} – {tenant.Ten} – {BillingRules.Money(amount)}{(maGiaoDich is { Length: > 0 } ? " – GD " + maGiaoDich : "")}", tenant.Id);
        await _db.SaveChangesAsync(ct);

        TempData["Success"] = o.VuaKichHoat
            ? $"Đã ghi nhận {BillingRules.Money(amount)}. Gói {o.Invoice.TenGoi} của {tenant.Ten} dùng đến hết {tenant.HetHan:dd/MM/yyyy}."
              + (o.TienThua > 0 ? $" Chuyển thừa {BillingRules.Money(o.TienThua)} — ghi chú để trừ kỳ sau." : "")
            : $"Đã ghi nhận {BillingRules.Money(amount)}. Hóa đơn còn thiếu {BillingRules.Money(o.Invoice.ConThieu)}.";
        return RedirectToAction(nameof(ChiTiet), new { id });
    }


    /// <summary>Xem ảnh chuyển khoản chủ đầu tư gửi.</summary>
    public async Task<IActionResult> AnhChuyenKhoan(long id, [FromServices] PaymentProofService proofs, CancellationToken ct)
    {
        var p = await _db.PaymentProofs.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        var path = p == null ? null : proofs.FilePath(p);
        if (path == null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        return PhysicalFile(path, "image/jpeg");
    }

    /// <summary>Không thấy tiền về: từ chối ảnh (đang mở tạm thì đóng ngay). Đánh dấu gian lận → chủ đầu tư không được tự mở tạm nữa.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TuChoiAnh(long id, string? lyDo, bool gianLan, CancellationToken ct)
    {
        var r = await _billing.RejectProofAsync(_db, id, lyDo ?? "", gianLan, User.Identity?.Name ?? "", ct);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            var invId = await _db.PaymentProofs.IgnoreQueryFilters().Where(x => x.Id == id).Select(x => (long?)x.InvoiceId).FirstOrDefaultAsync(ct);
            return invId is long i ? RedirectToAction(nameof(ChiTiet), new { id = i }) : RedirectToAction(nameof(Index));
        }
        var p = r.Value!;
        await _notify.ProofRejectedAsync(_db, p, ct);
        _audit.Add("Từ chối ảnh chuyển khoản", $"{p.Invoice?.Ma}{(gianLan ? " – GIAN LẬN" : "")}: {p.LyDo}", p.TenantId);
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã từ chối ảnh chuyển khoản và báo chủ đầu tư qua Zalo.";
        return RedirectToAction(nameof(ChiTiet), new { id = p.InvoiceId });
    }
    /// <summary>Giao dịch ngân hàng báo về qua webhook (mặc định: chỉ những giao dịch chưa khớp được hóa đơn).</summary>
    public async Task<IActionResult> NganHang(bool tatCa = false, CancellationToken ct = default)
    {
        var q = _db.BankTransactions.AsNoTracking().AsQueryable();
        if (!tatCa)
            q = q.Where(x => x.KetQua == BankTxResult.KhongThayMa || x.KetQua == BankTxResult.KhongThayHoaDon
                || x.KetQua == BankTxResult.HoaDonKhongCho || x.KetQua == BankTxResult.Loi);
        ViewBag.TatCa = tatCa;
        return View(await q.OrderByDescending(x => x.Id).Take(200).ToListAsync(ct));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Huy(long id, string? lyDo, CancellationToken ct)
    {
        var r = await _billing.CancelInvoiceAsync(_db, id, User.Identity?.Name ?? "", lyDo, ct);
        if (!r.Ok) TempData["Error"] = r.Error;
        else
        {
            _audit.Add("Hủy hóa đơn", r.Value!.Ma, r.Value.TenantId);
            await _db.SaveChangesAsync(ct);
            TempData["Success"] = $"Đã hủy hóa đơn {r.Value.Ma}.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Tao(int tenantId, CancellationToken ct)
    {
        var t = await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == tenantId, ct);
        if (t == null) return NotFound();
        var plans = await _db.Plans.AsNoTracking().Where(p => !p.LaDungThu).OrderBy(p => p.ThuTu).ToListAsync(ct);
        return View(new TaoHoaDonViewModel
        {
            TenantId = t.Id,
            TenChuDauTu = t.Ten,
            Plans = plans,
            PlanId = t.PlanId is int pid && plans.Any(p => p.Id == pid) ? pid : plans.FirstOrDefault(p => p.Ma == PlanCodes.ChuyenNghiep)?.Id ?? 0,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Tao(TaoHoaDonViewModel vm, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            var r = await _billing.CreateInvoiceAsync(_db, vm.TenantId, vm.PlanId, vm.SoThang, User.Identity?.Name ?? "",
                quanTri: true, soTram: vm.SoTram, giamThem: vm.GiamThem, ghiChu: vm.GhiChu, ct: ct);
            if (r.Ok)
            {
                _audit.Add("Tạo hóa đơn", $"{r.Value!.Ma} – {BillingRules.Money(r.Value.TongTien)}", vm.TenantId);
                await _db.SaveChangesAsync(ct);
                TempData["Success"] = $"Đã tạo hóa đơn {r.Value.Ma}. Chủ đầu tư thấy hóa đơn và mã QR ở trang Gói dịch vụ.";
                return RedirectToAction(nameof(ChiTiet), new { id = r.Value.Id });
            }
            ModelState.AddModelError(string.Empty, r.Error!);
        }
        vm.TenChuDauTu = await _db.Tenants.Where(x => x.Id == vm.TenantId).Select(x => x.Ten).FirstOrDefaultAsync(ct) ?? "";
        vm.Plans = await _db.Plans.AsNoTracking().Where(p => !p.LaDungThu).OrderBy(p => p.ThuTu).ToListAsync(ct);
        return View(vm);
    }
}
