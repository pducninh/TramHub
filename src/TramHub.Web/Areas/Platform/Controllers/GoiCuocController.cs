using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Payments;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Platform.Controllers;

/// <summary>Super Admin: bảng gói (giá, giới hạn, tính năng) và cấu hình thu phí (tài khoản nhận tiền, kỳ trả trước, thuế).</summary>
[Area("Platform"), Authorize(Policy = Policies.SuperAdmin)]
public class GoiCuocController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly BankWebhookOptions _webhook;
    private readonly SiteOptions _site;

    public GoiCuocController(AppDbContext db, AuditWriter audit, BankWebhookOptions webhook, SiteOptions site)
    {
        _webhook = webhook;
        _site = site;
        _db = db;
        _audit = audit;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var s = await _db.BillingSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new BillingSettings();
        return View(new GoiCuocIndexViewModel
        {
            Plans = await _db.Plans.AsNoTracking().OrderBy(p => p.ThuTu).ToListAsync(ct),
            SoChuDauTuTheoGoi = await _db.Tenants.Where(t => t.PlanId != null).GroupBy(t => t.PlanId!.Value)
                .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct),
            Settings = new BillingSettingsFormViewModel
            {
                NganHangBin = s.NganHangBin,
                SoTaiKhoan = s.SoTaiKhoan,
                TenTaiKhoan = s.TenTaiKhoan,
                ThueSuatPhanTram = s.ThueSuatPhanTram,
                KyThanhToan = s.KyThanhToan,
                GiaRuaXeKhoangThang = s.GiaRuaXeKhoangThang,
                GiaPosTramThang = s.GiaPosTramThang,
                TienThieuChoPhep = s.TienThieuChoPhep,
                GhiChuThanhToan = s.GhiChuThanhToan,
                TenDonVi = s.TenDonVi,
                DiaChiDonVi = s.DiaChiDonVi,
                MaSoThue = s.MaSoThue,
                ChoPhepTuDangKy = s.ChoPhepTuDangKy,
                NgayThuongGioiThieu = s.NgayThuongGioiThieu,
            },
            Coupons = await _db.Coupons.AsNoTracking().OrderByDescending(c => c.DangBat).ThenByDescending(c => c.Id).ToListAsync(ct),
            WebhookBat = !string.IsNullOrWhiteSpace(_webhook.WebhookApiKey),
            WebhookUrl = _site.Url("/webhook/ngan-hang"),
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CaiDat([Bind(Prefix = "Settings")] BillingSettingsFormViewModel vm, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(vm.NganHangBin) && VietBanks.FindByBin(vm.NganHangBin) == null)
            ModelState.AddModelError("Settings.NganHangBin", "Ngân hàng không hợp lệ.");
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Distinct());
            return RedirectToAction(nameof(Index));
        }
        var s = await _db.BillingSettings.FirstOrDefaultAsync(ct);
        if (s == null) _db.BillingSettings.Add(s = new BillingSettings());
        s.NganHangBin = string.IsNullOrWhiteSpace(vm.NganHangBin) ? null : vm.NganHangBin.Trim();
        s.SoTaiKhoan = string.IsNullOrWhiteSpace(vm.SoTaiKhoan) ? null : vm.SoTaiKhoan.Trim();
        s.TenTaiKhoan = string.IsNullOrWhiteSpace(vm.TenTaiKhoan) ? null : vm.TenTaiKhoan.Trim().ToUpperInvariant();
        s.ThueSuatPhanTram = vm.ThueSuatPhanTram;
        s.KyThanhToan = BillingRules.FormatCycles(BillingRules.ParseCycles(vm.KyThanhToan));
        s.GiaRuaXeKhoangThang = vm.GiaRuaXeKhoangThang;
        s.GiaPosTramThang = vm.GiaPosTramThang;
        s.TienThieuChoPhep = vm.TienThieuChoPhep;
        s.GhiChuThanhToan = string.IsNullOrWhiteSpace(vm.GhiChuThanhToan) ? null : vm.GhiChuThanhToan.Trim();
        s.TenDonVi = string.IsNullOrWhiteSpace(vm.TenDonVi) ? null : vm.TenDonVi.Trim();
        s.DiaChiDonVi = string.IsNullOrWhiteSpace(vm.DiaChiDonVi) ? null : vm.DiaChiDonVi.Trim();
        s.MaSoThue = string.IsNullOrWhiteSpace(vm.MaSoThue) ? null : vm.MaSoThue.Trim();
        s.ChoPhepTuDangKy = vm.ChoPhepTuDangKy;
        s.NgayThuongGioiThieu = vm.NgayThuongGioiThieu;
        s.CapNhatLuc = DateTime.Now;
        _audit.Add("Sửa cấu hình thu phí", $"{VietBanks.FindByBin(s.NganHangBin)?.ShortName} {s.SoTaiKhoan} · kỳ {s.KyThanhToan} · VAT {s.ThueSuatPhanTram:0.##}%");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã lưu cấu hình thu phí.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> SuaGoi(int id, CancellationToken ct)
    {
        var p = await _db.Plans.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return NotFound();
        return View(new PlanFormViewModel
        {
            Id = p.Id, Ma = p.Ma, LaDungThu = p.LaDungThu, Ten = p.Ten, MoTa = p.MoTa, GiaTramThang = p.GiaTramThang,
            SoNgayDungThu = p.SoNgayDungThu, GioiHanTram = p.GioiHanTram, GioiHanPhieuAiTramThang = p.GioiHanPhieuAiTramThang,
            GioiHanNhanVienTram = p.GioiHanNhanVienTram, DangBan = p.DangBan, LienHe = p.LienHe, ThuTu = p.ThuTu,
            TinhNang = PlanFeatures.All.Where(f => (p.TinhNang & f.Feature) == f.Feature).Select(f => f.Feature).ToList(),
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SuaGoi(int id, PlanFormViewModel vm, CancellationToken ct)
    {
        var p = await _db.Plans.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return NotFound();
        if (!p.LaDungThu && vm.DangBan && vm.GiaTramThang <= 0)
            ModelState.AddModelError(nameof(vm.GiaTramThang), "Gói đang bán phải có giá lớn hơn 0.");
        if (!ModelState.IsValid)
        {
            vm.Ma = p.Ma;
            vm.LaDungThu = p.LaDungThu;
            return View(vm);
        }
        var giaCu = p.GiaTramThang;
        p.Ten = vm.Ten.Trim();
        p.MoTa = string.IsNullOrWhiteSpace(vm.MoTa) ? null : vm.MoTa.Trim();
        p.GiaTramThang = p.LaDungThu ? 0 : vm.GiaTramThang;
        p.SoNgayDungThu = vm.SoNgayDungThu;
        p.GioiHanTram = vm.GioiHanTram;
        p.GioiHanPhieuAiTramThang = vm.GioiHanPhieuAiTramThang;
        p.GioiHanNhanVienTram = vm.GioiHanNhanVienTram;
        p.TinhNang = vm.TinhNang.Aggregate(PlanFeature.None, (a, f) => a | f);
        p.DangBan = !p.LaDungThu && vm.DangBan;
        p.LienHe = !p.LaDungThu && vm.LienHe;
        p.ThuTu = vm.ThuTu;
        _audit.Add("Sửa gói cước", $"{p.Ma}: {p.Ten}{(giaCu != p.GiaTramThang ? $" · giá {giaCu:N0} → {p.GiaTramThang:N0} đ" : "")}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã lưu gói \"{p.Ten}\". Giá mới áp dụng cho hóa đơn tạo từ bây giờ (hóa đơn cũ giữ nguyên).";
        return RedirectToAction(nameof(Index));
    }

    // ---------------- Mã giảm giá ----------------

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoMaGiamGia([Bind(Prefix = "Coupon")] CouponFormViewModel vm, CancellationToken ct)
    {
        var ma = CouponRules.Normalize(vm.Ma);
        if (ma == null) ModelState.AddModelError("Coupon.Ma", "Mã 3–30 ký tự, chỉ gồm chữ không dấu, số, gạch ngang.");
        else if (await _db.Coupons.AnyAsync(c => c.Ma == ma, ct)) ModelState.AddModelError("Coupon.Ma", $"Mã {ma} đã tồn tại.");
        if ((vm.PhanTramGiam > 0) == (vm.SoTienGiam > 0))
            ModelState.AddModelError("Coupon.PhanTramGiam", "Nhập MỘT trong hai: % giảm hoặc số tiền giảm.");
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Distinct());
            return RedirectToAction(nameof(Index), null, "ma-giam-gia");
        }
        var c = new Coupon
        {
            Ma = ma!, MoTa = string.IsNullOrWhiteSpace(vm.MoTa) ? null : vm.MoTa.Trim(),
            PhanTramGiam = vm.PhanTramGiam, SoTienGiam = vm.SoTienGiam, HetHan = vm.HetHan?.Date,
            SoLanToiDa = vm.SoLanToiDa, ChiLanDau = vm.ChiLanDau, NguoiTao = User.Identity?.Name, TaoLuc = DateTime.Now,
        };
        _db.Coupons.Add(c);
        _audit.Add("Tạo mã giảm giá", $"{c.Ma} – {CouponRules.Describe(c)}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã tạo mã {c.Ma} ({CouponRules.Describe(c)}).";
        return RedirectToAction(nameof(Index), null, "ma-giam-gia");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BatTatMaGiamGia(int id, CancellationToken ct)
    {
        var c = await _db.Coupons.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c == null) return NotFound();
        c.DangBat = !c.DangBat;
        _audit.Add(c.DangBat ? "Bật mã giảm giá" : "Tắt mã giảm giá", c.Ma);
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã {(c.DangBat ? "bật" : "tắt")} mã {c.Ma}.";
        return RedirectToAction(nameof(Index), null, "ma-giam-gia");
    }
}
