using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public sealed class PointRateRuleFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên khung giờ."), StringLength(120)]
    [Display(Name = "Tên khung giờ")]
    public string Ten { get; set; } = string.Empty;

    [Display(Name = "Áp dụng cho trạm (để trống = tất cả trạm)")]
    public int? StationId { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn giờ bắt đầu.")]
    [Display(Name = "Từ giờ")]
    public TimeSpan TuGio { get; set; } = new(9, 0, 0);

    [Required(ErrorMessage = "Vui lòng chọn giờ kết thúc.")]
    [Display(Name = "Đến giờ")]
    public TimeSpan DenGio { get; set; } = new(16, 0, 0);

    [Range(typeof(decimal), "0.1", "100", ErrorMessage = "Số điểm mỗi kWh từ 0,1 đến 100.")]
    [Display(Name = "Số điểm / 1 kWh")]
    public decimal DiemMoiKwh { get; set; } = 1.5m;

    [Range(1, 99, ErrorMessage = "Độ ưu tiên từ 1 đến 99.")]
    [Display(Name = "Ưu tiên (số nhỏ xét trước nếu trùng giờ)")]
    public int UuTien { get; set; } = 1;

    [Display(Name = "Đang bật")]
    public bool DangBat { get; set; } = true;
}

/// <summary>Cấu hình khung giờ quy đổi điểm / kWh của chủ đầu tư (VD giờ điện mặt trời, giờ thấp điểm).</summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu), RequireModule(SourceModule.Loyalty)]
public class KhungGioDiemController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;

    public KhungGioDiemController(AppDbContext db, AuditWriter audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<IActionResult> Index()
    {
        var list = await _db.PointRateRules.AsNoTracking()
            .Include(r => r.Station)
            .OrderByDescending(r => r.DangBat)
            .ThenBy(r => r.StationId != null)
            .ThenBy(r => r.UuTien)
            .ThenBy(r => r.TuGio)
            .ToListAsync();
        return View(list);
    }

    [HttpGet]
    public async Task<IActionResult> Create(
        string? ten = null,
        string? tuGio = null,
        string? denGio = null,
        decimal? diemMoiKwh = null,
        int? stationId = null)
    {
        await LoadStationsAsync();
        var vm = new PointRateRuleFormViewModel();
        if (!string.IsNullOrWhiteSpace(ten)) vm.Ten = ten.Trim();
        if (TimeSpan.TryParse(tuGio, out var fromTs)) vm.TuGio = fromTs;
        if (TimeSpan.TryParse(denGio, out var toTs)) vm.DenGio = toTs;
        if (diemMoiKwh is >= 0.1m and <= 100m) vm.DiemMoiKwh = diemMoiKwh.Value;
        if (stationId != null) vm.StationId = stationId;
        return View("Form", vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PointRateRuleFormViewModel vm)
    {
        await ValidateStationAsync(vm);
        if (!ModelState.IsValid)
        {
            await LoadStationsAsync();
            return View("Form", vm);
        }
        var rule = new PointRateRule();
        Apply(rule, vm);
        _db.PointRateRules.Add(rule);
        _audit.Add("Thêm khung giờ tính điểm", $"{rule.Ten} ({FormatRange(rule)}): {rule.DiemMoiKwh:0.##} điểm/kWh");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã thêm khung giờ \"{rule.Ten}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var r = await _db.PointRateRules.FindAsync(id);
        if (r == null) return NotFound();
        await LoadStationsAsync();
        return View("Form", new PointRateRuleFormViewModel
        {
            Id = r.Id,
            Ten = r.Ten,
            StationId = r.StationId,
            TuGio = r.TuGio,
            DenGio = r.DenGio,
            DiemMoiKwh = r.DiemMoiKwh,
            UuTien = r.UuTien,
            DangBat = r.DangBat,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, PointRateRuleFormViewModel vm)
    {
        var r = await _db.PointRateRules.FindAsync(id);
        if (r == null) return NotFound();
        await ValidateStationAsync(vm);
        if (!ModelState.IsValid)
        {
            await LoadStationsAsync();
            return View("Form", vm);
        }
        Apply(r, vm);
        _audit.Add("Sửa khung giờ tính điểm", $"{r.Ten} ({FormatRange(r)}): {r.DiemMoiKwh:0.##} điểm/kWh");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã lưu khung giờ \"{r.Ten}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        var r = await _db.PointRateRules.FindAsync(id);
        if (r == null) return NotFound();
        r.DangBat = !r.DangBat;
        _audit.Add(r.DangBat ? "Bật khung giờ tính điểm" : "Tắt khung giờ tính điểm", r.Ten);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var r = await _db.PointRateRules.FindAsync(id);
        if (r == null) return NotFound();
        _db.PointRateRules.Remove(r);
        _audit.Add("Xóa khung giờ tính điểm", r.Ten);
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã xóa khung giờ \"{r.Ten}\".";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Tạo nhanh 1 khung giờ mẫu (Giờ điện mặt trời / Giờ thấp điểm đêm).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddPreset(string loai)
    {
        var rule = loai switch
        {
            "mat-troi" => new PointRateRule { Ten = "Giờ điện mặt trời", TuGio = new TimeSpan(9, 0, 0), DenGio = new TimeSpan(16, 0, 0), DiemMoiKwh = 1.5m, UuTien = 1, DangBat = true },
            "dem" => new PointRateRule { Ten = "Giờ thấp điểm đêm", TuGio = new TimeSpan(22, 0, 0), DenGio = new TimeSpan(6, 0, 0), DiemMoiKwh = 1.5m, UuTien = 2, DangBat = true },
            _ => null,
        };
        if (rule == null) return RedirectToAction(nameof(Index));
        _db.PointRateRules.Add(rule);
        _audit.Add("Thêm khung giờ mẫu", $"{rule.Ten} ({FormatRange(rule)}): {rule.DiemMoiKwh:0.##} điểm/kWh");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã thêm nhanh \"{rule.Ten}\" ({FormatRange(rule)} · {rule.DiemMoiKwh:0.##} điểm/kWh). Bạn có thể bấm Sửa để chỉnh lại hệ số.";
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadStationsAsync() =>
        ViewBag.Stations = await _db.Stations.AsNoTracking().OrderBy(s => s.TenTram).ToListAsync();

    private async Task ValidateStationAsync(PointRateRuleFormViewModel vm)
    {
        if (vm.StationId is int sid && !await _db.Stations.AnyAsync(s => s.Id == sid))
            ModelState.AddModelError(nameof(vm.StationId), "Trạm không hợp lệ.");
    }

    private static void Apply(PointRateRule r, PointRateRuleFormViewModel vm)
    {
        r.Ten = vm.Ten.Trim();
        r.StationId = vm.StationId;
        r.TuGio = vm.TuGio;
        r.DenGio = vm.DenGio;
        r.DiemMoiKwh = vm.DiemMoiKwh;
        r.UuTien = vm.UuTien;
        r.DangBat = vm.DangBat;
    }

    private static string FormatRange(PointRateRule r) => $"{r.TuGio:hh\\:mm}–{r.DenGio:hh\\:mm}";
}
