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

    public GoiCuocController(AppDbContext db, AuditWriter audit)
    {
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
            },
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
}
