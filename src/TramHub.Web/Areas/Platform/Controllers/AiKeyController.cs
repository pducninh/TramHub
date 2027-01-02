using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared.Ai;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Platform.Controllers;

public class AiKeyFormViewModel
{
    public int? Id { get; set; }

    [Display(Name = "Nhà cung cấp")]
    public AiProvider NhaCungCap { get; set; } = AiProvider.Gemini;

    [Required(ErrorMessage = "Vui lòng đặt tên gợi nhớ."), StringLength(100), Display(Name = "Tên gợi nhớ")]
    public string Ten { get; set; } = string.Empty;

    [StringLength(100), Display(Name = "Model (để trống = mặc định)")]
    public string? Model { get; set; }

    [StringLength(100), Display(Name = "Model tạo ảnh món (để trống = không dùng khóa này để tạo ảnh)")]
    public string? ModelTaoAnh { get; set; }

    [StringLength(300), Display(Name = "Địa chỉ API (Base URL — để trống = mặc định)")]
    public string? BaseUrl { get; set; }

    [StringLength(1000), Display(Name = "Khóa API")]
    public string? Khoa { get; set; }

    public string? DuoiKhoa { get; set; }

    [Range(1, 99, ErrorMessage = "Độ ưu tiên từ 1 đến 99."), Display(Name = "Độ ưu tiên (số nhỏ dùng trước)")]
    public int UuTien { get; set; } = 1;

    [Display(Name = "Đang bật")]
    public bool DangBat { get; set; } = true;
}

public sealed class AiReceiptTestViewModel
{
    public bool Ok { get; set; }
    public bool NoKey { get; set; }
    public string? Provider { get; set; }
    public string? Model { get; set; }
    public string? Error { get; set; }
    public ReceiptData? Data { get; set; }
    public string? RawJson { get; set; }
}

/// <summary>Kho khóa AI của nền tảng (đọc ảnh phiếu sạc) — chỉ Super Admin. Khóa lưu mã hóa, không hiện lại.</summary>
[Area("Platform"), Authorize(Policy = Policies.SuperAdmin)]
public class AiKeyController : Controller
{
    private readonly AppDbContext _db;
    private readonly AiKeyProtector _protector;
    private readonly IEnumerable<IAiVisionProvider> _providers;
    private readonly IReceiptReader _reader;
    private readonly AuditWriter _audit;

    public AiKeyController(AppDbContext db, AiKeyProtector protector, IEnumerable<IAiVisionProvider> providers,
        IReceiptReader reader, AuditWriter audit)
    {
        _db = db;
        _protector = protector;
        _providers = providers;
        _reader = reader;
        _audit = audit;
    }

    public async Task<IActionResult> Index()
    {
        if (TempData["ReceiptTest"] is string json)
            ViewBag.ReceiptTest = JsonSerializer.Deserialize<AiReceiptTestViewModel>(json);
        return View(await _db.AiKeys.AsNoTracking().OrderBy(k => k.UuTien).ThenBy(k => k.Id).ToListAsync());
    }

    [HttpGet]
    public IActionResult Create() => View("Form", new AiKeyFormViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AiKeyFormViewModel vm)
    {
        if (string.IsNullOrWhiteSpace(vm.Khoa) && vm.NhaCungCap != AiProvider.CustomOpenAi)
            ModelState.AddModelError(nameof(vm.Khoa), "Vui lòng nhập khóa API.");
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
            Id = k.Id,
            NhaCungCap = k.NhaCungCap,
            Ten = k.Ten,
            Model = k.Model,
            ModelTaoAnh = k.ModelTaoAnh,
            BaseUrl = k.BaseUrl,
            DuoiKhoa = k.DuoiKhoa,
            UuTien = k.UuTien,
            DangBat = k.DangBat,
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
        if (k.DangBat) k.TamNghiDen = null;
        _audit.Add(k.DangBat ? "Bật khóa AI" : "Tắt khóa AI", k.Ten);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetCooldown(int id)
    {
        var k = await _db.AiKeys.FindAsync(id);
        if (k == null) return NotFound();
        k.TamNghiDen = null;
        k.LoiCuoi = null;
        _audit.Add("Đặt lại trạng thái khóa AI", k.Ten);
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã mở lại khóa {k.Ten} để sử dụng ngay.";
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

    /// <summary>Kiểm tra nhanh khóa API ngay trên form trước khi bấm Lưu.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Probe(AiProvider nhaCungCap, string? model, string? baseUrl, string? khoa, int? id, CancellationToken ct)
    {
        var provider = _providers.FirstOrDefault(p => p.CanHandle(nhaCungCap));
        if (provider == null) return Json(new { ok = false, message = "Chưa hỗ trợ nhà cung cấp này." });

        var rawKey = khoa?.Trim();
        if (string.IsNullOrEmpty(rawKey) && id is int existingId)
        {
            var existing = await _db.AiKeys.AsNoTracking().FirstOrDefaultAsync(x => x.Id == existingId, ct);
            if (existing != null && !string.IsNullOrEmpty(existing.KhoaMaHoa))
                rawKey = _protector.Unprotect(existing.KhoaMaHoa);
        }
        if (string.IsNullOrEmpty(rawKey) && nhaCungCap != AiProvider.CustomOpenAi)
            return Json(new { ok = false, message = "Vui lòng nhập khóa API trước khi kiểm tra." });

        var resolvedModel = string.IsNullOrWhiteSpace(model) ? AiDefaults.Model(nhaCungCap) : model.Trim();
        var resolvedBase = AiDefaults.UsesBaseUrl(nhaCungCap) && !string.IsNullOrWhiteSpace(baseUrl) ? baseUrl.Trim() : null;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(30));
            var reply = await provider.PingAsync(rawKey ?? string.Empty, resolvedModel, nhaCungCap, resolvedBase, cts.Token);
            return Json(new { ok = true, message = $"Kết nối thành công ({resolvedModel}). Trả lời: \"{Short(reply, 60)}\"" });
        }
        catch (Exception ex)
        {
            return Json(new { ok = false, message = $"Lỗi kết nối: {Short(ex.Message, 260)}" });
        }
    }

    /// <summary>Gửi một câu hỏi ngắn để kiểm tra khóa còn dùng được.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Test(int id, CancellationToken ct)
    {
        var k = await _db.AiKeys.FindAsync(id);
        if (k == null) return NotFound();
        var provider = _providers.FirstOrDefault(p => p.CanHandle(k.NhaCungCap));
        if (provider == null)
        {
            TempData["Error"] = "Chưa hỗ trợ nhà cung cấp này.";
            return RedirectToAction(nameof(Index));
        }
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(45));
            var raw = string.IsNullOrEmpty(k.KhoaMaHoa) ? string.Empty : _protector.Unprotect(k.KhoaMaHoa);
            var reply = await provider.PingAsync(raw, k.Model, k.NhaCungCap, k.BaseUrl, cts.Token);
            k.TamNghiDen = null;
            k.LoiCuoi = null;
            await _db.SaveChangesAsync(CancellationToken.None);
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

    /// <summary>Thử đọc 1 ảnh chụp màn hình phiên sạc thật qua RotatingAiVisionGateway + ReceiptReader.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(8 * 1024 * 1024 + 64 * 1024)]
    public async Task<IActionResult> TestReceipt(IFormFile? anh, CancellationToken ct)
    {
        if (anh == null || anh.Length == 0)
        {
            TempData["Error"] = "Vui lòng chọn 1 ảnh chụp màn hình phiên sạc để thử.";
            return RedirectToAction(nameof(Index));
        }
        byte[] bytes;
        using (var ms = new MemoryStream())
        {
            await anh.CopyToAsync(ms, ct);
            bytes = ms.ToArray();
        }
        var kind = ImageKinds.Detect(bytes);
        if (kind == null)
        {
            TempData["Error"] = "Tệp không phải ảnh JPG, PNG hoặc WEBP.";
            return RedirectToAction(nameof(Index));
        }

        var r = await _reader.ReadAsync(bytes, kind.Value.Mime, ct);
        var vm = new AiReceiptTestViewModel
        {
            Ok = r.Success,
            NoKey = r.NoKey,
            Provider = r.Provider,
            Model = r.Model,
            Data = r.Data,
            RawJson = r.Json,
            Error = r.NoKey
                ? "Chưa có khóa AI nào đang bật."
                : !r.Success ? "Tất cả khóa AI đang bật đều lỗi hoặc không đọc được ảnh (xem cột Lỗi gần nhất ở bảng trên)." : null,
        };
        TempData["ReceiptTest"] = JsonSerializer.Serialize(vm);
        return RedirectToAction(nameof(Index));
    }

    private void Apply(AiKey k, AiKeyFormViewModel vm)
    {
        k.NhaCungCap = vm.NhaCungCap;
        k.Ten = vm.Ten.Trim();
        k.Model = string.IsNullOrWhiteSpace(vm.Model) ? AiDefaults.Model(vm.NhaCungCap) : vm.Model.Trim();
        k.ModelTaoAnh = AiImageModels.Supports(vm.NhaCungCap) && !string.IsNullOrWhiteSpace(vm.ModelTaoAnh) ? vm.ModelTaoAnh.Trim() : null;
        k.BaseUrl = AiDefaults.UsesBaseUrl(vm.NhaCungCap) && !string.IsNullOrWhiteSpace(vm.BaseUrl) ? vm.BaseUrl.Trim() : null;
        k.UuTien = vm.UuTien;
        k.DangBat = vm.DangBat;
        if (vm.DangBat) k.TamNghiDen = null;
        if (!string.IsNullOrWhiteSpace(vm.Khoa))
        {
            var raw = vm.Khoa.Trim();
            k.KhoaMaHoa = _protector.Protect(raw);
            k.DuoiKhoa = raw.Length > 4 ? raw[^4..] : raw;
            k.LoiCuoi = null;
            k.TamNghiDen = null;
        }
        else if (vm.Id == null && vm.NhaCungCap == AiProvider.CustomOpenAi)
        {
            k.KhoaMaHoa = _protector.Protect("no-key");
            k.DuoiKhoa = "none";
        }
    }

    private static string Short(string s, int n) => s.Length > n ? s[..n] + "…" : s;
}
