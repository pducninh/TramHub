using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Loyalty;
using EVStation.Web.Infrastructure;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using EVStation.Core.Shared.Wallet;

namespace EVStation.Web.Areas.Manage.Controllers;

[Area("Manage"), Authorize(Policy = Policies.ChuDauTu), RequireModule(SourceModule.Loyalty)]
public class NhapExcelController : Controller
{
    private const long MaxBytes = 20 * 1024 * 1024;
    private readonly AppDbContext _db;
    private readonly SessionImportService _import;
    private readonly ILogger<NhapExcelController> _log;

    public NhapExcelController(AppDbContext db, SessionImportService import, ILogger<NhapExcelController> log)
    {
        _db = db;
        _import = import;
        _log = log;
    }

    public async Task<IActionResult> Index() => View(new ImportPageViewModel
    {
        LichSu = await _db.ImportBatches.AsNoTracking().OrderByDescending(b => b.ThoiGian).Take(30).ToListAsync(),
        SoTram = await _db.Stations.CountAsync(),
    });

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(MaxBytes)]
    public async Task<IActionResult> Upload(IFormFile? file, CancellationToken ct)
    {
        if (file == null || file.Length == 0)
        {
            TempData["Error"] = "Vui lòng chọn file Excel.";
            return RedirectToAction(nameof(Index));
        }
        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            TempData["Error"] = "Chỉ nhận file .xlsx. Nếu file là .xls hoặc .csv, hãy mở bằng Excel rồi lưu lại dạng .xlsx.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await using var s = file.OpenReadStream();
            var outcome = await _import.ImportExcelAsync(s, file.FileName, ct);
            if (outcome.FatalError != null)
            {
                TempData["Error"] = outcome.FatalError;
                return RedirectToAction(nameof(Index));
            }
            return View("KetQua", new ImportResultViewModel { Outcome = outcome, TenFile = file.FileName });
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Nhập Excel thất bại: {File}", file.FileName);
            TempData["Error"] = "Không nhập được file. Vui lòng kiểm tra lại file và thử lại; nếu vẫn lỗi, liên hệ nhà cung cấp dịch vụ.";
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpGet]
    public async Task<IActionResult> ChiTiet(int id)
    {
        var b = await _db.ImportBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (b == null) return NotFound();
        return View(b);
    }
}
