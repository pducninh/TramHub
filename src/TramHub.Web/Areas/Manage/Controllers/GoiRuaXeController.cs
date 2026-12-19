using TramHub.Core.Shared.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.CarWash;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>Cấu hình gói rửa xe tự động (giá tiền VNĐ và/hoặc số điểm) và cấu hình thanh toán VietQR / quy đổi điểm.</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.CarWash)]
public class GoiRuaXeController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly AuditWriter _audit;

    public GoiRuaXeController(AppDbContext db, StationScope scope, AuditWriter audit)
    {
        _db = db;
        _scope = scope;
        _audit = audit;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var list = await _db.CarWashPackages.AsNoTracking()
            .Include(p => p.Station)
            .OrderBy(p => p.ThuTu)
            .ThenBy(p => p.GiaTien ?? decimal.MaxValue)
            .ThenBy(p => p.SoDiem ?? int.MaxValue)
            .ToListAsync(ct);

        var setting = await _db.CarWashSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        var vm = new CarWashPackageIndexViewModel
        {
            Packages = list,
            Setting = new CarWashSettingFormViewModel
            {
                BankBin = setting?.BankBin,
                BankAccountNo = setting?.BankAccountNo,
                BankAccountName = setting?.BankAccountName,
                ChoPhepThanhToanHonHop = setting?.ChoPhepThanhToanHonHop ?? true,
                GiaTriMotDiemVnd = await PointValue.CurrentAsync(_db, ct),
                DonGiaDienVnd = setting?.DonGiaDienVnd ?? 3858m,
            },
        };
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> SaveSetting(CarWashSettingFormViewModel vm, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(vm.BankAccountNo) && string.IsNullOrWhiteSpace(vm.BankBin))
            TempData["Error"] = "Vui lòng chọn ngân hàng tương ứng với số tài khoản.";
        else if (!string.IsNullOrWhiteSpace(vm.BankBin) && string.IsNullOrWhiteSpace(vm.BankAccountNo))
            TempData["Error"] = "Vui lòng nhập số tài khoản ngân hàng.";
        else if (vm.GiaTriMotDiemVnd < 100 || vm.GiaTriMotDiemVnd > 100000)
            TempData["Error"] = "Giá trị quy đổi 1 điểm phải từ 100 đ đến 100.000 đ.";
        else if (vm.DonGiaDienVnd < 0 || vm.DonGiaDienVnd > 100000)
            TempData["Error"] = "Đơn giá điện phải từ 0 đến 100.000 đ/kWh.";
        else
        {
            // Giá trị điểm dùng chung bán hàng + rửa xe (một ví).
            await PointValue.SetAsync(_db, vm.GiaTriMotDiemVnd, ct);
            var setting = _db.CarWashSettings.Local.First();

            var bank = VietBanks.FindByBin(vm.BankBin);
            setting.BankBin = bank?.Bin;
            setting.BankName = bank?.ShortName;
            setting.BankAccountNo = string.IsNullOrWhiteSpace(vm.BankAccountNo) ? null : vm.BankAccountNo.Trim().Replace(" ", "");
            setting.BankAccountName = string.IsNullOrWhiteSpace(vm.BankAccountName) ? null : vm.BankAccountName.Trim().ToUpperInvariant();
            setting.ChoPhepThanhToanHonHop = vm.ChoPhepThanhToanHonHop;
            setting.GiaTriMotDiemVnd = vm.GiaTriMotDiemVnd;
            setting.DonGiaDienVnd = Math.Round(vm.DonGiaDienVnd, 0);
            setting.CapNhatLuc = DateTime.Now;

            _audit.Add("Cập nhật cấu hình thanh toán & chi phí rửa xe",
                $"{(setting.CoVietQr ? $"{setting.BankName} {setting.BankAccountNo}" : "Chưa đặt VietQR")} · 1 điểm = {setting.GiaTriMotDiemVnd:N0}đ · Điện: {setting.DonGiaDienVnd:N0}đ/kWh");
            await _db.SaveChangesAsync(ct);
            TempData["Success"] = "Đã lưu cấu hình VietQR, quy đổi điểm và đơn giá điện rửa xe.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpGet, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        var donGiaDien = await _db.CarWashSettings.AsNoTracking().Select(s => (decimal?)s.DonGiaDienVnd).FirstOrDefaultAsync(ct) ?? 3858m;
        return View("Form", new CarWashPackageFormViewModel
        {
            Stations = await _scope.StationsAsync(),
            ThietBi = [CarWashMachines.MayRua],
            GiaTien = 30000,
            SoDiem = 30,
            DienDuKienKwh = 0.35m,
            ChiPhiVatTuVnd = 4000m,
            DonGiaDienHienHanh = donGiaDien,
        });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Create(CarWashPackageFormViewModel vm, CancellationToken ct)
    {
        vm.Stations = await _scope.StationsAsync();
        vm.DonGiaDienHienHanh = await _db.CarWashSettings.AsNoTracking().Select(s => (decimal?)s.DonGiaDienVnd).FirstOrDefaultAsync(ct) ?? 3858m;
        ValidatePricing(vm);
        if (vm.StationId != null && !vm.Stations.Any(s => s.Id == vm.StationId))
            ModelState.AddModelError(nameof(vm.StationId), "Trạm không hợp lệ.");
        if (!ModelState.IsValid) return View("Form", vm);

        var pkg = new CarWashPackage();
        Apply(pkg, vm);
        _db.CarWashPackages.Add(pkg);
        _audit.Add("Thêm gói rửa xe", DescribePackage(pkg));
        await _db.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã thêm gói \"{pkg.TenGoi}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var pkg = await _db.CarWashPackages.FindAsync([id], ct);
        if (pkg == null) return NotFound();
        var donGiaDien = await _db.CarWashSettings.AsNoTracking().Select(s => (decimal?)s.DonGiaDienVnd).FirstOrDefaultAsync(ct) ?? 3858m;

        return View("Form", new CarWashPackageFormViewModel
        {
            Id = pkg.Id,
            StationId = pkg.StationId,
            TenGoi = pkg.TenGoi,
            MoTa = pkg.MoTa,
            ThietBi = CarWashMachineRules.Split(pkg.ThietBi).ToList(),
            ThoiLuongGiay = pkg.ThoiLuongGiay,
            TheoTungMay = pkg.TheoTungMay,
            PhutXitNuoc = pkg.GiayXitNuoc / 60,
            PhutBotTuyet = pkg.GiayBotTuyet / 60,
            PhutHutBui = pkg.GiayHutBui / 60,
            GiaTien = pkg.GiaTien,
            SoDiem = pkg.SoDiem,
            DienDuKienKwh = pkg.DienDuKienKwh,
            ChiPhiVatTuVnd = pkg.ChiPhiVatTuVnd,
            DonGiaDienHienHanh = donGiaDien,
            ThuTu = pkg.ThuTu,
            DangMo = pkg.DangMo,
            Stations = await _scope.StationsAsync(),
        });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Edit(int id, CarWashPackageFormViewModel vm, CancellationToken ct)
    {
        var pkg = await _db.CarWashPackages.FindAsync([id], ct);
        if (pkg == null) return NotFound();

        vm.Stations = await _scope.StationsAsync();
        vm.DonGiaDienHienHanh = await _db.CarWashSettings.AsNoTracking().Select(s => (decimal?)s.DonGiaDienVnd).FirstOrDefaultAsync(ct) ?? 3858m;
        ValidatePricing(vm);
        if (vm.StationId != null && !vm.Stations.Any(s => s.Id == vm.StationId))
            ModelState.AddModelError(nameof(vm.StationId), "Trạm không hợp lệ.");
        if (!ModelState.IsValid) return View("Form", vm);

        Apply(pkg, vm);
        _audit.Add("Sửa gói rửa xe", DescribePackage(pkg));
        await _db.SaveChangesAsync(ct);

        TempData["Success"] = $"Đã lưu gói \"{pkg.TenGoi}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Toggle(int id, CancellationToken ct)
    {
        var pkg = await _db.CarWashPackages.FindAsync([id], ct);
        if (pkg == null) return NotFound();

        pkg.DangMo = !pkg.DangMo;
        _audit.Add(pkg.DangMo ? "Mở gói rửa xe" : "Ngưng gói rửa xe", pkg.TenGoi);
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Index));
    }

    private void ValidatePricing(CarWashPackageFormViewModel vm)
    {
        if (CarWashMachineRules.Combine(vm.ThietBi, CarWashMachineRules.KhachChon) == 0)
            ModelState.AddModelError(nameof(vm.ThietBi), "Chọn ít nhất một máy cho gói này.");
        if (vm.GiaTien is not > 0 && vm.SoDiem is not > 0)
            ModelState.AddModelError(nameof(vm.GiaTien), "Vui lòng nhập ít nhất Giá tiền (VNĐ) hoặc Số điểm cho gói rửa.");
        if (vm.TheoTungMay && CarWashTimeRules.Validate(TimesOf(vm), CarWashMachineRules.Combine(vm.ThietBi, CarWashMachineRules.KhachChon)) is string loiGio)
            ModelState.AddModelError(nameof(vm.TheoTungMay), loiGio);
        if (vm.TheoTungMay) ModelState.Remove(nameof(vm.ThoiLuongGiay));
    }

    private static void Apply(CarWashPackage pkg, CarWashPackageFormViewModel vm)
    {
        pkg.StationId = vm.StationId;
        pkg.TenGoi = vm.TenGoi.Trim();
        pkg.MoTa = string.IsNullOrWhiteSpace(vm.MoTa) ? null : vm.MoTa.Trim();
        pkg.ThietBi = CarWashMachineRules.Combine(vm.ThietBi, CarWashMachineRules.KhachChon);
        pkg.TheoTungMay = vm.TheoTungMay;
        var may = pkg.ThietBi;
        pkg.GiayXitNuoc = vm.TheoTungMay && may.HasFlag(CarWashMachines.MayRua) ? vm.PhutXitNuoc * 60 : null;
        pkg.GiayBotTuyet = vm.TheoTungMay && may.HasFlag(CarWashMachines.BotTuyet) ? vm.PhutBotTuyet * 60 : null;
        pkg.GiayHutBui = vm.TheoTungMay && may.HasFlag(CarWashMachines.HutBui) ? vm.PhutHutBui * 60 : null;
        pkg.ThoiLuongGiay = vm.TheoTungMay ? CarWashTimeRules.Tong(pkg, may) : vm.ThoiLuongGiay;
        pkg.GiaTien = vm.GiaTien is > 0 ? Math.Round(vm.GiaTien.Value, 0) : null;
        pkg.SoDiem = vm.SoDiem is > 0 ? vm.SoDiem : null;
        pkg.DienDuKienKwh = Math.Max(0m, Math.Round(vm.DienDuKienKwh, 3));
        pkg.ChiPhiVatTuVnd = Math.Max(0m, Math.Round(vm.ChiPhiVatTuVnd, 0));
        pkg.ThuTu = vm.ThuTu;
        pkg.DangMo = vm.DangMo;
    }

    private static string DescribePackage(CarWashPackage pkg)
    {
        var parts = new List<string>();
        if (pkg.GiaTien is > 0) parts.Add(CarWashRules.FormatMoney(pkg.GiaTien.Value));
        if (pkg.SoDiem is > 0) parts.Add($"{pkg.SoDiem.Value:N0} điểm");
        return $"{pkg.TenGoi} – {string.Join(" / ", parts)} ({pkg.ThoiLuongGiay}s) · {CarWashTimeRules.Describe(pkg, pkg.ThietBi, pkg.ThoiLuongGiay)}";
    }

    private static CarWashPackage TimesOf(CarWashPackageFormViewModel vm) => new()
    {
        TheoTungMay = vm.TheoTungMay,
        GiayXitNuoc = vm.PhutXitNuoc * 60,
        GiayBotTuyet = vm.PhutBotTuyet * 60,
        GiayHutBui = vm.PhutHutBui * 60,
    };
}
