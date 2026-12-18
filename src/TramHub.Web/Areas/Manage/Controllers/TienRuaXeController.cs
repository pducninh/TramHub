using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.CarWash;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public sealed class TienRuaXeViewModel
{
    public CarWashSetting? Setting { get; init; }
    public string WebhookUrl { get; init; } = "";

    /// <summary>Khóa vừa tạo — chỉ hiện một lần.</summary>
    public string? KhoaMoi { get; init; }
    public bool TatCa { get; init; }
    public List<CarWashPayment> Items { get; init; } = new();
    public DateTime Now { get; init; }
}

/// <summary>Tự nhận tiền chuyển khoản rửa xe qua SePay: kết nối, hướng dẫn và danh sách tiền về (chỉ chủ đầu tư).</summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu), RequireModule(SourceModule.CarWash)]
public class TienRuaXeController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly SiteOptions _site;

    public TienRuaXeController(AppDbContext db, AuditWriter audit, SiteOptions site)
    {
        _db = db;
        _audit = audit;
        _site = site;
    }

    public async Task<IActionResult> Index(bool tatCa = false, CancellationToken ct = default)
    {
        var setting = await _db.CarWashSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        var q = _db.CarWashPayments.AsNoTracking().Include(p => p.Session).ThenInclude(s => s!.Bay).AsQueryable();
        if (!tatCa) q = q.Where(p => p.KetQua != CarWashPaymentResult.KhongCoMa && p.KetQua != CarWashPaymentResult.KhacTaiKhoan);
        return View(new TienRuaXeViewModel
        {
            Setting = setting,
            WebhookUrl = _site.Url($"/webhook/rua-xe/{User.FindFirst(AppClaims.TenantId)?.Value}"),
            KhoaMoi = TempData["SePayKhoa"] as string,
            TatCa = tatCa,
            Items = await q.OrderByDescending(p => p.Id).Take(100).ToListAsync(ct),
            Now = DateTime.Now,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoKhoa(CancellationToken ct)
    {
        var s = await _db.CarWashSettings.FirstOrDefaultAsync(ct);
        if (s is not { CoVietQr: true })
        {
            TempData["Error"] = "Hãy lưu tài khoản nhận tiền (VietQR) trước khi kết nối SePay.";
            return RedirectToAction(nameof(Index));
        }
        var key = CarWashPaymentRules.NewKey();
        s.SePayKhoaHash = CarWashRules.HashDeviceSecret(key);
        s.SePayKhoaLuc = DateTime.Now;
        s.SePayTinCuoiLuc = null;
        _audit.Add("Tạo khóa SePay rửa xe", $"{s.BankName} {s.BankAccountNo}");
        await _db.SaveChangesAsync(ct);
        TempData["SePayKhoa"] = key;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> NgatKetNoi(CancellationToken ct)
    {
        var s = await _db.CarWashSettings.FirstOrDefaultAsync(ct);
        if (s != null)
        {
            s.SePayKhoaHash = null;
            s.SePayKhoaLuc = null;
            s.SePayTinCuoiLuc = null;
            _audit.Add("Ngắt kết nối SePay rửa xe", $"{s.BankName} {s.BankAccountNo}");
            await _db.SaveChangesAsync(ct);
        }
        TempData["Success"] = "Đã ngắt SePay. Nhân viên cần duyệt tiền chuyển khoản như trước.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DaXuLy(long id, CancellationToken ct)
    {
        var p = await _db.CarWashPayments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null) return NotFound();
        p.XuLyLuc ??= DateTime.Now;
        var ten = User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Chủ trạm";
        p.NguoiXuLy ??= ten.Length > 100 ? ten[..100] : ten;
        _audit.Add("Đã xử lý tiền rửa xe", $"{p.MaGiaoDich} · {CarWashRules.FormatMoney(p.SoTien)}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã đánh dấu xử lý xong.";
        return RedirectToAction(nameof(Index));
    }
}
