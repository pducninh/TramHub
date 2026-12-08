using System.ComponentModel.DataAnnotations;
using EVStation.Core.Shared;
using EVStation.Infrastructure.Shared.Ai;
using EVStation.Infrastructure.Data;
using EVStation.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Web.Areas.Platform.Controllers;

public class AiKeyFormViewModel
{
    public int? Id { get; set; }

    [Display(Name = "Nhà cung cấp")]
    public AiProvider NhaCungCap { get; set; } = AiProvider.Gemini;

    [Required(ErrorMessage = "Vui lòng đặt tên gợi nhớ."), StringLength(100), Display(Name = "Tên gợi nhớ")]
    public string Ten { get; set; } = string.Empty;

    [StringLength(100), Display(Name = "Model (để trống = mặc định)")]
    public string? Model { get; set; }

    [StringLength(1000), Display(Name = "Khóa API")]
    public string? Khoa { get; set; }

    public string? DuoiKhoa { get; set; }

    [Range(1, 99, ErrorMessage = "Độ ưu tiên từ 1 đến 99."), Display(Name = "Độ ưu tiên (số nhỏ dùng trước)")]
    public int UuTien { get; set; } = 1;

    [Display(Name = "Đang bật")]
    public bool DangBat { get; set; } = true;
}

/// <summary>Kho khóa AI của nền tảng (đọc ảnh phiếu sạc) — chỉ Super Admin. Khóa lưu mã hóa, không hiện lại.</summary>
[Area("Platform"), Authorize(Policy = Policies.SuperAdmin)]
public class AiKeyController : Controller
{
    private readonly AppDbContext _db;
    private readonly AiKeyProtector _protector;
    private readonly IEnumerable<IAiVisionProvider> _providers;
    private readonly AuditWriter _audit;

    public AiKeyController(AppDbContext db, AiKeyProtector protector, IEnumerable<IAiVisionProvider> providers, AuditWriter audit)
    {
        _db = db;
        _protector = protector;
        _providers = providers;
        _audit = audit;
    }

    public async Task<IActionResult> Index() =>
        View(await _db.AiKeys.AsNoTracking().OrderBy(k => k.UuTien).ThenBy(k => k.Id).ToListAsync());

    [HttpGet]
    public IActionResult Create() => View("Form", new AiKeyFormViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AiKeyFormViewModel vm)
    {
        if (string.IsNullOrWhiteSpace(vm.Khoa)) ModelState.AddModelError(nameof(vm.Khoa), "Vui lòng nhập khóa API.");
        if (!ModelState.IsValid) return View("Form", vm);
        var k = new AiKey();
        Apply(k, vm);
        _db.AiKeys.Add(k);
        _audit.Add("Thêm khóa AI", $"{AiDefaults.Label(k.NhaCungCap)} – {k.Ten} (…{k.DuoiKhoa})");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã thêm khóa {k.Ten}. Bấm \"Kiểm tra\" để thử kết nối.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var k = await _db.AiKeys.FindAsync(id);
        if (k == null) return NotFound();
        return View("Form", new AiKeyFormViewModel
        {
            Id = k.Id, NhaCungCap = k.NhaCungCap, Ten = k.Ten, Model = k.Model, DuoiKhoa = k.DuoiKhoa, UuTien = k.UuTien, DangBat = k.DangBat,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, AiKeyFormViewModel vm)
    {
        var k = await _db.AiKeys.FindAsync(id);
        if (k == null) return NotFound();
        if (!ModelState.IsValid)
        {
            vm.DuoiKhoa = k.DuoiKhoa;
            return View("Form", vm);
        }
        Apply(k, vm);
        _audit.Add("Sửa khóa AI", $"{AiDefaults.Label(k.NhaCungCap)} – {k.Ten}");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã lưu khóa {k.Ten}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        var k = await _db.AiKeys.FindAsync(id);
        if (k == null) return NotFound();
        k.DangBat = !k.DangBat;
        _audit.Add(k.DangBat ? "Bật khóa AI" : "Tắt khóa AI", k.Ten);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var k = await _db.AiKeys.FindAsync(id);
        if (k == null) return NotFound();
        _db.AiKeys.Remove(k);
        _audit.Add("Xóa khóa AI", k.Ten);
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã xóa khóa {k.Ten}.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Gửi một câu hỏi ngắn để kiểm tra khóa còn dùng được.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Test(int id, CancellationToken ct)
    {
        var k = await _db.AiKeys.FindAsync(id);
        if (k == null) return NotFound();
        var provider = _providers.FirstOrDefault(p => p.Provider == k.NhaCungCap);
        if (provider == null)
        {
            TempData["Error"] = "Chưa hỗ trợ nhà cung cấp này.";
            return RedirectToAction(nameof(Index));
        }
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(45));
            var reply = await provider.PingAsync(_protector.Unprotect(k.KhoaMaHoa), k.Model, cts.Token);
            TempData["Success"] = $"Khóa {k.Ten} hoạt động. Trả lời: \"{Short(reply, 60)}\"";
        }
        catch (Exception ex)
        {
            k.SoLanLoi++;
            k.LanLoiCuoi = DateTime.Now;
            k.LoiCuoi = Short(ex.Message, 500);
            await _db.SaveChangesAsync(CancellationToken.None);
            TempData["Error"] = $"Khóa {k.Ten} lỗi: {Short(ex.Message, 300)}";
        }
        return RedirectToAction(nameof(Index));
    }

    private void Apply(AiKey k, AiKeyFormViewModel vm)
    {
        k.NhaCungCap = vm.NhaCungCap;
        k.Ten = vm.Ten.Trim();
        k.Model = string.IsNullOrWhiteSpace(vm.Model) ? AiDefaults.Model(vm.NhaCungCap) : vm.Model.Trim();
        k.UuTien = vm.UuTien;
        k.DangBat = vm.DangBat;
        if (!string.IsNullOrWhiteSpace(vm.Khoa))
        {
            var raw = vm.Khoa.Trim();
            k.KhoaMaHoa = _protector.Protect(raw);
            k.DuoiKhoa = raw.Length > 4 ? raw[^4..] : raw;
            k.LoiCuoi = null;
        }
    }

    private static string Short(string s, int n) => s.Length > n ? s[..n] + "…" : s;
}
