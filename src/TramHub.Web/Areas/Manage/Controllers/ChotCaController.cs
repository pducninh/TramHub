using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Data.Reports;
using TramHub.Infrastructure.Pos;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class ChotCaViewModel
{
    public bool LaChuTram { get; set; }

    /// <summary>Khác null: chốt ca riêng của quán đối tác, người nhận tiền là quản lý quán (trang /Manage/ChotCaQuan).</summary>
    public PosSeller? Quan { get; set; }
    public List<PosSeller> CacQuan { get; set; } = [];
    /// <summary>Nhân viên: các khoản mình chi từ tiền đang giữ, chưa chốt ca.</summary>
    public List<PosShopExpense> DaChi { get; set; } = [];
    public bool LaNguoiNhan { get; set; }
    public string NguoiNhan => Quan == null ? "chủ trạm" : "quản lý quán";

    /// <summary>Chủ trạm: mọi nhân viên đang giữ tiền. Nhân viên: chỉ chính mình (0 hoặc 1 dòng).</summary>
    public List<CashHolder> DangGiu { get; set; } = [];
    public List<CashHandover> ChoNhan { get; set; } = [];
    public List<CashHandover> LichSu { get; set; } = [];
}

/// <summary>
/// Chốt ca tiền mặt: nhân viên nộp tiền đã thu (rửa xe + bán hàng của chủ trạm), chủ trạm đếm và xác nhận.
/// Vẫn mở khi gói quá hạn ở chế độ chỉ xem — tiền đã thu thì phải nộp lại được.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), AllowWhenReadOnly]
public class ChotCaController : Controller
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly AuditWriter _audit;

    public ChotCaController(AppDbContext db, ITenantContext tenant, AuditWriter audit)
    {
        _db = db;
        _tenant = tenant;
        _audit = audit;
    }

    private bool LaChuTram => User.IsInRole(Roles.ChuDauTu);
    private string TenToi => User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Nhân viên";

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var uid = _tenant.UserId!;
        var vm = new ChotCaViewModel { LaChuTram = LaChuTram, LaNguoiNhan = LaChuTram };
        IQueryable<CashHandover> ls = _db.CashHandovers.AsNoTracking().Where(h => h.QuanId == null);
        if (LaChuTram)
        {
            // Tiền chủ trạm tự thu thì không phải nộp cho ai.
            var owners = await ZaloReports.OwnerUserIdsAsync(_db, _tenant.TenantId!.Value, ct);
            vm.DangGiu = (await CashShifts.HoldersAsync(_db, null, ct)).Where(h => !owners.Contains(h.UserId)).ToList();
        }
        else
        {
            vm.DangGiu = await CashShifts.HoldersAsync(_db, uid, ct);
            ls = ls.Where(h => h.UserId == uid);
        }
        vm.ChoNhan = await ls.Where(h => h.TrangThai == CashHandoverStatus.ChoNhan).OrderBy(h => h.TaoLuc).ToListAsync(ct);
        vm.LichSu = await ls.Where(h => h.TrangThai == CashHandoverStatus.DaNhan).OrderByDescending(h => h.Id).Take(30).ToListAsync(ct);
        return View(vm);
    }

    /// <summary>Nhân viên nộp toàn bộ tiền mặt đang giữ.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Nop(decimal tienHeThong, string? tienNop, string? ghiChu, CancellationToken ct)
    {
        if (PosRules.ParseVnd(tienNop) is not { } tien) return Loi("Số tiền nộp chưa đúng.");
        var r = await CashShifts.SubmitAsync(_db, _tenant.UserId!, TenToi, tienHeThong, tien, ghiChu, null, DateTime.Now, ct);
        if (!r.Ok) return Loi(r.Error);
        var h = r.Value!;
        ZaloNotify.Owners(_db, h.TenantId, ZaloKinds.ChotCa,
            $"💵 {h.HoTen} chốt ca, nộp {PosRules.Money(h.TienNop)}" + (h.ChenhLech == 0 ? " (khớp)." : $" ({CashHandoverRules.DiffLabel(h.ChenhLech)}: {h.GhiChu}).")
            + "\nĐếm tiền rồi xác nhận ở mục Trạm & tài chính → Tiền mặt nhân viên giữ.");
        _audit.Add("Chốt ca tiền mặt", $"Nộp {PosRules.Money(h.TienNop)} / hệ thống {PosRules.Money(h.TienHeThong)}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã chốt ca, nộp {PosRules.Money(h.TienNop)}. Chờ chủ trạm xác nhận.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Chủ trạm xác nhận lần nộp của nhân viên.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Nhan(long id, string? tienNhan, string? ghiChu, CancellationToken ct)
    {
        if (PosRules.ParseVnd(tienNhan) is not { } tien) return Loi("Số tiền nhận chưa đúng.");
        var r = await CashShifts.ConfirmAsync(_db, id, tien, ghiChu, TenToi, DateTime.Now, ct);
        if (!r.Ok) return Loi(r.Error);
        return await DaNhanAsync(r.Value!, ct);
    }

    /// <summary>Chủ trạm nhận tiền trực tiếp khi nhân viên (cả nhân viên quán của chủ trạm) chưa tự chốt.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> ThuTrucTiep(string userId, decimal tienHeThong, string? tienNhan, string? ghiChu, CancellationToken ct)
    {
        if (PosRules.ParseVnd(tienNhan) is not { } tien) return Loi("Số tiền nhận chưa đúng.");
        var giu = (await CashShifts.HoldersAsync(_db, userId, ct)).FirstOrDefault();
        if (giu == null) return Loi("Không có khoản tiền mặt nào cần nộp.");
        var r = await CashShifts.SubmitAsync(_db, userId, giu.HoTen, tienHeThong, tien, ghiChu, TenToi, DateTime.Now, ct);
        if (!r.Ok) return Loi(r.Error);
        return await DaNhanAsync(r.Value!, ct);
    }

    private async Task<IActionResult> DaNhanAsync(CashHandover h, CancellationToken ct)
    {
        _audit.Add("Nhận tiền chốt ca", $"{h.HoTen}: nhận {PosRules.Money(h.TienNhan ?? 0)} / hệ thống {PosRules.Money(h.TienHeThong)}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã nhận {PosRules.Money(h.TienNhan ?? 0)} từ {h.HoTen}. {CashHandoverRules.DiffLabel(h.ChenhLech)}.";
        return RedirectToAction(nameof(Index));
    }

    private IActionResult Loi(string? loi)
    {
        TempData["Error"] = loi ?? "Không thực hiện được. Vui lòng thử lại.";
        return RedirectToAction(nameof(Index));
    }
}
