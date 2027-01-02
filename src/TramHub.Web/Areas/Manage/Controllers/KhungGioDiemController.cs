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

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "Số điểm mỗi kWh từ 0,1 đến 100.")]
    [Display(Name = "Số điểm / 1 kWh")]
    public decimal DiemMoiKwh { get; set; } = 1.5m;

    [Range(1, 99, ErrorMessage = "Độ ưu tiên từ 1 đến 99.")]
    [Display(Name = "Ưu tiên (số nhỏ xét trước nếu trùng giờ)")]
    public int UuTien { get; set; } = 1;

    [Display(Name = "Loại trụ")]
    public decimal? CongSuatKw { get; set; }

    [Display(Name = "Áp dụng từ ngày"), DataType(DataType.Date)]
    public DateTime? TuNgay { get; set; }

    [Display(Name = "Đến hết ngày (để trống = đến khi thay đổi)"), DataType(DataType.Date)]
    public DateTime? DenNgay { get; set; }

    /// <summary>Sửa lỗi nhập: sửa thẳng mức cũ, phiếu đang chờ tính theo mức đã sửa. Tắt = mức mới từ <see cref="TuNgay"/>.</summary>
    public bool SuaLoi { get; set; }

    /// <summary>Mức đã bắt đầu áp dụng → phải chọn đổi từ ngày nào hay sửa lỗi nhập (chỉ để hiện form).</summary>
    public bool DaApDung { get; set; }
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
            .OrderBy(r => r.StationId != null)
            .ThenBy(r => r.CongSuatKw)
            .ThenBy(r => r.UuTien)
            .ThenBy(r => r.TuGio)
            .ToListAsync();
        ViewBag.UrlTheLe = TramHub.Web.Models.TheLeViewModel.Link((await TramHub.Infrastructure.Loyalty.ProgramTermsQueries.SlugsAsync(_db, _db.CurrentTenantId)).FirstOrDefault());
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
        var vm = new PointRateRuleFormViewModel { TuNgay = DateTime.Today };
        await LoadFormAsync(vm);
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
        vm.Id = null;
        vm.DaApDung = false;
        await ValidateAsync(vm, null);
        if (!ModelState.IsValid)
        {
            await LoadFormAsync(vm);
            return View("Form", vm);
        }
        var rule = new PointRateRule { TuNgay = vm.TuNgay };
        Apply(rule, vm);
        _db.PointRateRules.Add(rule);
        _audit.Add("Thêm khung giờ tính điểm", Describe(rule));
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã thêm khung giờ \"{rule.Ten}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var r = await _db.PointRateRules.FindAsync(id);
        if (r == null) return NotFound();
        var vm = new PointRateRuleFormViewModel
        {
            Id = r.Id,
            Ten = r.Ten,
            StationId = r.StationId,
            CongSuatKw = r.CongSuatKw,
            TuGio = r.TuGio,
            DenGio = r.DenGio,
            DiemMoiKwh = r.DiemMoiKwh,
            UuTien = r.UuTien,
            DaApDung = DaApDung(r),
            // Mặc định đổi từ ngày mai để kịp báo khách; mức kết thúc hôm nay hoặc trước đó thì bỏ ngày cuối cũ.
            TuNgay = DaApDung(r) ? DateTime.Today.AddDays(1) : r.TuNgay,
            DenNgay = DaApDung(r) && r.DenNgay <= DateTime.Today ? null : r.DenNgay,
        };
        await LoadFormAsync(vm);
        return View("Form", vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, PointRateRuleFormViewModel vm)
    {
        var r = await _db.PointRateRules.FindAsync(id);
        if (r == null) return NotFound();
        vm.Id = id;
        vm.DaApDung = DaApDung(r);
        await ValidateAsync(vm, r);
        if (!ModelState.IsValid)
        {
            await LoadFormAsync(vm);
            return View("Form", vm);
        }

        var moi = r.Copy();
        moi.Station = null;
        Apply(moi, vm);
        var ketThucRoi = r.DenNgay <= DateTime.Today;   // dùng lại = luôn tạo mức mới, không kéo dài mức cũ
        if (vm.DaApDung && !vm.SuaLoi && (ketThucRoi || PointRates.KhacCachTinh(r, moi))
            && (r.TuNgay == null || r.TuNgay < vm.TuNgay))
        {
            var cu = Describe(r);
            _db.PointRateRules.Add(PointRates.DoiTuNgay(r, moi, vm.TuNgay!.Value));
            _audit.Add("Đổi mức điểm theo ngày", $"{cu} → {Describe(moi)}");
            TempData["Success"] = $"Đã lưu mức mới, áp dụng từ {moi.TuNgay:dd/MM/yyyy}. Phiên sạc trước ngày đó vẫn tính theo mức cũ.";
        }
        else
        {
            if (!vm.DaApDung) r.TuNgay = vm.TuNgay;
            Apply(r, vm);
            _audit.Add(vm.SuaLoi ? "Sửa lỗi nhập khung giờ tính điểm" : "Sửa khung giờ tính điểm", Describe(r));
            TempData["Success"] = $"Đã lưu khung giờ \"{r.Ten}\".";
        }
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Ngừng sau hôm nay. Không tắt ngay: phiên đã sạc mà chưa đối soát vẫn phải tính theo mức này.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Ngung(int id)
    {
        var r = await _db.PointRateRules.FindAsync(id);
        if (r == null) return NotFound();
        if (!DaApDung(r) || PointRates.DaKetThuc(r, DateTime.Today)) return RedirectToAction(nameof(Index));
        r.DenNgay = DateTime.Today;
        _audit.Add("Ngừng khung giờ tính điểm", Describe(r));
        await _db.SaveChangesAsync();
        TempData["Success"] = $"\"{r.Ten}\" áp dụng hết hôm nay rồi ngừng.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Bật lại khung giờ đã tắt từ trước: tính từ hôm nay, không áp ngược cho phiên cũ.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Bat(int id)
    {
        var r = await _db.PointRateRules.FindAsync(id);
        if (r == null) return NotFound();
        if (r.DangBat) return RedirectToAction(nameof(Index));
        r.DangBat = true;
        if (r.TuNgay == null || r.TuNgay < DateTime.Today) r.TuNgay = DateTime.Today;
        if (r.DenNgay < r.TuNgay) r.DenNgay = null;
        _audit.Add("Bật khung giờ tính điểm", Describe(r));
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã bật \"{r.Ten}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var r = await _db.PointRateRules.FindAsync(id);
        if (r == null) return NotFound();
        _db.PointRateRules.Remove(r);
        _audit.Add("Xóa khung giờ tính điểm", Describe(r));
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
        rule.TuNgay = DateTime.Today;
        _db.PointRateRules.Add(rule);
        _audit.Add("Thêm khung giờ mẫu", Describe(rule));
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã thêm nhanh \"{rule.Ten}\" ({PointRates.Gio(rule)} · {rule.DiemMoiKwh:0.##} điểm/kWh). Bạn có thể bấm Sửa để chỉnh lại hệ số.";
        return RedirectToAction(nameof(Index));
    }

    private static bool DaApDung(PointRateRule r) => r.DangBat && !PointRates.SapApDung(r, DateTime.Today);

    private async Task LoadFormAsync(PointRateRuleFormViewModel vm)
    {
        ViewBag.Stations = await _db.Stations.AsNoTracking().OrderBy(s => s.TenTram).ToListAsync();
        ViewBag.LoaiTru = await ChargerPowersAsync(vm.CongSuatKw);
    }

    /// <summary>Công suất các loại trụ đã thấy trong Excel (kèm giá trị đang lưu để sửa không bị mất).</summary>
    private async Task<List<decimal>> ChargerPowersAsync(decimal? dangLuu)
    {
        var models = await _db.Chargers.AsNoTracking().Select(c => c.Model).Distinct().ToListAsync();
        return models.Select(ChargingStats.ParseRatedPowerKw).Append(dangLuu).OfType<decimal>().Distinct().Order().ToList();
    }

    private async Task ValidateAsync(PointRateRuleFormViewModel vm, PointRateRule? cu)
    {
        if (vm.StationId is int sid && !await _db.Stations.AnyAsync(s => s.Id == sid))
            ModelState.AddModelError(nameof(vm.StationId), "Trạm không hợp lệ.");
        if (vm.CongSuatKw is decimal kw && !(await ChargerPowersAsync(cu?.CongSuatKw)).Contains(kw))
            ModelState.AddModelError(nameof(vm.CongSuatKw), "Loại trụ không có trong dữ liệu Excel của trạm.");

        var tu = vm.TuNgay;
        if (vm.DaApDung && !vm.SuaLoi)
        {
            if (tu == null) ModelState.AddModelError(nameof(vm.TuNgay), "Vui lòng chọn ngày bắt đầu mức mới.");
            else if (tu < DateTime.Today) ModelState.AddModelError(nameof(vm.TuNgay), "Mức mới chỉ áp dụng từ hôm nay trở đi. Nếu trước đây nhập nhầm, chọn \"Sửa lỗi nhập\".");
        }
        else if (vm.DaApDung) tu = cu?.TuNgay;
        if (vm.DenNgay < tu)
            ModelState.AddModelError(nameof(vm.DenNgay), "Ngày kết thúc phải từ ngày bắt đầu trở đi.");
    }

    private static void Apply(PointRateRule r, PointRateRuleFormViewModel vm)
    {
        r.Ten = vm.Ten.Trim();
        r.StationId = vm.StationId;
        r.CongSuatKw = vm.CongSuatKw;
        r.TuGio = vm.TuGio;
        r.DenGio = vm.DenGio;
        r.DiemMoiKwh = vm.DiemMoiKwh;
        r.UuTien = vm.UuTien;
        r.DenNgay = vm.DenNgay?.Date;
    }

    private static string Describe(PointRateRule r) => $"{r.Ten} ({PointRates.PhamVi(r, DateTime.Today)}): {r.DiemMoiKwh:0.##} điểm/kWh";
}
