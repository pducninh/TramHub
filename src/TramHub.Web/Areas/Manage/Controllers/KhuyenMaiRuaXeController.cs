using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.CarWash;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>Quản lý chương trình khuyến mãi rửa xe tự động (Tích lượt 5 tặng 1, Giờ vàng, Lần đầu, Combo Sạc+Rửa).</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.CarWash)]
public class KhuyenMaiRuaXeController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly AuditWriter _audit;

    public KhuyenMaiRuaXeController(AppDbContext db, StationScope scope, AuditWriter audit)
    {
        _db = db;
        _scope = scope;
        _audit = audit;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var list = await _db.CarWashPromotions.AsNoTracking()
            .Include(p => p.Station)
            .Include(p => p.Package)
            .OrderByDescending(p => p.DangBat)
            .ThenByDescending(p => p.UuTien)
            .ThenByDescending(p => p.Id)
            .ToListAsync(ct);
        return View(list);
    }

    [HttpGet, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Create(string? mau = null, CancellationToken ct = default)
    {
        var vm = new CarWashPromotionFormViewModel
        {
            Stations = await _scope.StationsAsync(),
            Packages = await _db.CarWashPackages.AsNoTracking().OrderBy(p => p.ThuTu).ThenBy(p => p.TenGoi).ToListAsync(ct),
        };

        // Mẫu cấu hình nhanh phổ biến (1 chạm)
        switch (mau)
        {
            case "5-tang-1":
                vm.Ten = "Rửa 5 lần tặng 1 lần miễn phí";
                vm.MoTa = "Hoàn thành 5 lượt rửa trong tháng được tặng ngay 1 lượt rửa miễn phí.";
                vm.Loai = CarWashPromoType.TichLuotMienPhi;
                vm.KieuGiam = CarWashDiscountType.MienPhi;
                vm.SoLuotYeuCau = 5;
                vm.ChuKyTichLuot = CarWashPromoCycle.ThangDuongLich;
                break;
            case "gio-vang":
                vm.Ten = "Giờ vàng giảm 20%";
                vm.MoTa = "Ưu đãi rửa xe khung giờ thấp điểm 11:00 – 14:00 hằng ngày.";
                vm.Loai = CarWashPromoType.KhungGioVang;
                vm.KieuGiam = CarWashDiscountType.PhanTram;
                vm.GiaTriGiam = 20;
                vm.TuGio = "11:00";
                vm.DenGio = "14:00";
                break;
            case "lan-dau":
                vm.Ten = "Chào bạn mới — Giảm 50% lần đầu";
                vm.MoTa = "Dành cho khách hàng lần đầu trải nghiệm rửa xe tự động tại trạm.";
                vm.Loai = CarWashPromoType.KhachLanDau;
                vm.KieuGiam = CarWashDiscountType.PhanTram;
                vm.GiaTriGiam = 50;
                break;
            case "combo-sac":
                vm.Ten = "Combo Sạc + Rửa giảm 10.000 đ";
                vm.MoTa = "Khách sạc từ 20 kWh trong 24 giờ gần nhất được giảm ngay 10.000 đ khi rửa xe.";
                vm.Loai = CarWashPromoType.ComboSacRua;
                vm.KieuGiam = CarWashDiscountType.SoTienCoDinh;
                vm.GiaTriGiam = 10000;
                vm.SacToiThieuKwh = 20;
                vm.SacTrongSoGio = 24;
                break;
        }

        return View("Form", vm);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Create(CarWashPromotionFormViewModel vm, CancellationToken ct)
    {
        await PopulateLookupsAsync(vm, ct);
        var (tuGio, denGio) = ValidateAndParse(vm);
        if (!ModelState.IsValid) return View("Form", vm);

        var p = new CarWashPromotion();
        Apply(p, vm, tuGio, denGio);
        _db.CarWashPromotions.Add(p);
        _audit.Add("Thêm khuyến mãi rửa xe", $"{p.Ten} ({CarWashPromoRules.TypeLabel(p.Loai)})");
        await _db.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã tạo chương trình \"{p.Ten}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var p = await _db.CarWashPromotions.FindAsync([id], ct);
        if (p == null) return NotFound();

        var vm = new CarWashPromotionFormViewModel
        {
            Id = p.Id,
            Ten = p.Ten,
            MoTa = p.MoTa,
            Loai = p.Loai,
            KieuGiam = p.KieuGiam,
            GiaTriGiam = p.GiaTriGiam,
            GiamToiDaVnd = p.GiamToiDaVnd,
            SoLuotYeuCau = p.SoLuotYeuCau,
            ChuKyTichLuot = p.ChuKyTichLuot,
            TuGio = p.TuGio?.ToString("HH:mm"),
            DenGio = p.DenGio?.ToString("HH:mm"),
            SacToiThieuKwh = p.SacToiThieuKwh,
            SacTrongSoGio = p.SacTrongSoGio,
            StationId = p.StationId,
            PackageId = p.PackageId,
            TuNgay = p.TuNgay,
            DenNgay = p.DenNgay,
            UuTien = p.UuTien,
            DangBat = p.DangBat,
        };
        await PopulateLookupsAsync(vm, ct);
        return View("Form", vm);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Edit(int id, CarWashPromotionFormViewModel vm, CancellationToken ct)
    {
        var p = await _db.CarWashPromotions.FindAsync([id], ct);
        if (p == null) return NotFound();

        await PopulateLookupsAsync(vm, ct);
        var (tuGio, denGio) = ValidateAndParse(vm);
        if (!ModelState.IsValid) return View("Form", vm);

        Apply(p, vm, tuGio, denGio);
        _audit.Add("Sửa khuyến mãi rửa xe", $"{p.Ten} ({CarWashPromoRules.TypeLabel(p.Loai)})");
        await _db.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã lưu chương trình \"{p.Ten}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Toggle(int id, CancellationToken ct)
    {
        var p = await _db.CarWashPromotions.FindAsync([id], ct);
        if (p == null) return NotFound();

        p.DangBat = !p.DangBat;
        _audit.Add(p.DangBat ? "Bật khuyến mãi rửa xe" : "Tắt khuyến mãi rửa xe", p.Ten);
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Index));
    }

    private async Task PopulateLookupsAsync(CarWashPromotionFormViewModel vm, CancellationToken ct)
    {
        vm.Stations = await _scope.StationsAsync();
        vm.Packages = await _db.CarWashPackages.AsNoTracking().OrderBy(p => p.ThuTu).ThenBy(p => p.TenGoi).ToListAsync(ct);
    }

    private (TimeOnly? TuGio, TimeOnly? DenGio) ValidateAndParse(CarWashPromotionFormViewModel vm)
    {
        if (vm.StationId != null && !vm.Stations.Any(s => s.Id == vm.StationId))
            ModelState.AddModelError(nameof(vm.StationId), "Trạm không hợp lệ.");
        if (vm.PackageId != null && !vm.Packages.Any(p => p.Id == vm.PackageId))
            ModelState.AddModelError(nameof(vm.PackageId), "Gói rửa không hợp lệ.");

        if (vm.KieuGiam == CarWashDiscountType.PhanTram && (vm.GiaTriGiam <= 0 || vm.GiaTriGiam > 100))
            ModelState.AddModelError(nameof(vm.GiaTriGiam), "Phần trăm giảm phải từ 1% đến 100%.");
        if (vm.KieuGiam == CarWashDiscountType.SoTienCoDinh && vm.GiaTriGiam < 1000)
            ModelState.AddModelError(nameof(vm.GiaTriGiam), "Số tiền giảm cố định tối thiểu 1.000 đ.");

        TimeOnly? tuGio = null, denGio = null;
        if (vm.Loai == CarWashPromoType.KhungGioVang)
        {
            if (!TimeOnly.TryParse(vm.TuGio, out var f))
                ModelState.AddModelError(nameof(vm.TuGio), "Vui lòng nhập giờ bắt đầu hợp lệ (VD: 11:00).");
            else tuGio = f;
            if (!TimeOnly.TryParse(vm.DenGio, out var t))
                ModelState.AddModelError(nameof(vm.DenGio), "Vui lòng nhập giờ kết thúc hợp lệ (VD: 14:00).");
            else denGio = t;
        }
        else if (vm.Loai == CarWashPromoType.ComboSacRua)
        {
            if (vm.SacToiThieuKwh is not > 0)
                ModelState.AddModelError(nameof(vm.SacToiThieuKwh), "Vui lòng nhập số kWh sạc tối thiểu (> 0).");
        }

        if (vm.TuNgay.HasValue && vm.DenNgay.HasValue && vm.DenNgay.Value.Date < vm.TuNgay.Value.Date)
            ModelState.AddModelError(nameof(vm.DenNgay), "Ngày kết thúc phải lớn hơn hoặc bằng ngày bắt đầu.");

        return (tuGio, denGio);
    }

    private static void Apply(CarWashPromotion p, CarWashPromotionFormViewModel vm, TimeOnly? tuGio, TimeOnly? denGio)
    {
        p.Ten = vm.Ten.Trim();
        p.MoTa = string.IsNullOrWhiteSpace(vm.MoTa) ? null : vm.MoTa.Trim();
        p.Loai = vm.Loai;
        p.KieuGiam = vm.KieuGiam;
        p.GiaTriGiam = vm.KieuGiam == CarWashDiscountType.MienPhi ? 0m : vm.GiaTriGiam;
        p.GiamToiDaVnd = vm.GiamToiDaVnd is > 0 ? Math.Round(vm.GiamToiDaVnd.Value, 0) : null;
        p.SoLuotYeuCau = vm.Loai == CarWashPromoType.TichLuotMienPhi ? Math.Clamp(vm.SoLuotYeuCau, 1, 100) : 5;
        p.ChuKyTichLuot = vm.ChuKyTichLuot;
        p.TuGio = tuGio;
        p.DenGio = denGio;
        p.SacToiThieuKwh = vm.Loai == CarWashPromoType.ComboSacRua ? vm.SacToiThieuKwh : null;
        p.SacTrongSoGio = vm.Loai == CarWashPromoType.ComboSacRua ? Math.Clamp(vm.SacTrongSoGio, 1, 168) : 24;
        p.StationId = vm.StationId;
        p.PackageId = vm.PackageId;
        p.TuNgay = vm.TuNgay?.Date;
        p.DenNgay = vm.DenNgay?.Date;
        p.UuTien = vm.UuTien;
        p.DangBat = vm.DangBat;
    }
}
