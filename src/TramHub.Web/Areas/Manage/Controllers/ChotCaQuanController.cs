using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Data.Reports;
using TramHub.Infrastructure.Pos;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>
/// Chốt ca tiền mặt của quán đối tác: nhân viên quán nộp cho QUẢN LÝ QUÁN (tiền không phải của chủ trạm). Chủ trạm chỉ thấy khoản
/// chính mình thu hộ quán và nộp như nhân viên. Dùng chung giao diện với <see cref="ChotCaController"/>.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos), AllowWhenReadOnly]
public class ChotCaQuanController : Controller
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly PosAccess _access;

    public ChotCaQuanController(AppDbContext db, ITenantContext tenant, PosAccess access)
    {
        _db = db;
        _tenant = tenant;
        _access = access;
    }

    private string TenToi => User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Nhân viên";
    private PosActor Toi => new(TenToi, _tenant.UserId);

    private async Task<List<PosSeller>> CacQuanAsync(CancellationToken ct) =>
        (await _access.SellersAsync(ct)).Where(s => s.ShopId != null && !s.CuaChuTram).ToList();

    /// <summary>Quán đối tác người này được bán; <c>QuanLy</c> = là người nhận tiền của quán.</summary>
    private async Task<(PosSeller? Quan, bool QuanLy)> QuanAsync(int quan, CancellationToken ct)
    {
        var se = (await CacQuanAsync(ct)).FirstOrDefault(s => s.ShopId == quan);
        return (se, se != null && await _access.ManagedShopIdsAsync(ct) is { } m && m.Contains(quan));
    }

    public async Task<IActionResult> Index(int? quan, CancellationToken ct)
    {
        var ds = await CacQuanAsync(ct);
        if (ds.Count == 0)
        {
            TempData["Error"] = "Chốt ca này chỉ dành cho quán đối tác.";
            return RedirectToAction("Index", "BanHang");
        }
        var id = (ds.FirstOrDefault(s => s.ShopId == quan) ?? ds[0]).ShopId!.Value;
        var (se, quanLy) = await QuanAsync(id, ct);
        var uid = _tenant.UserId!;
        var vm = new ChotCaViewModel { Quan = se, CacQuan = ds, LaNguoiNhan = quanLy };
        var ls = _db.CashHandovers.AsNoTracking().Where(h => h.QuanId == id);
        if (quanLy)
        {
            // Tiền quản lý quán tự thu thì không phải nộp cho ai.
            var quanLys = await _db.PosShopStaffs.Where(x => x.ShopId == id && x.LaQuanLy).Select(x => x.UserId).ToListAsync(ct);
            vm.DangGiu = (await CashShifts.HoldersAsync(_db, null, ct, id)).Where(h => !quanLys.Contains(h.UserId)).ToList();
        }
        else
        {
            vm.DangGiu = await CashShifts.HoldersAsync(_db, uid, ct, id);
            vm.DaChi = await _db.PosShopExpenses.AsNoTracking().Where(x => x.ShopId == id && x.NguoiTaoId == uid && x.TuTienBan && x.ChotCaId == null && x.XoaLuc == null)
                .OrderByDescending(x => x.Id).ToListAsync(ct);
            ls = ls.Where(h => h.UserId == uid);
        }
        vm.ChoNhan = await ls.Where(h => h.TrangThai == CashHandoverStatus.ChoNhan).OrderBy(h => h.TaoLuc).ToListAsync(ct);
        vm.LichSu = await ls.Where(h => h.TrangThai == CashHandoverStatus.DaNhan).OrderByDescending(h => h.Id).Take(30).ToListAsync(ct);
        return View("~/Areas/Manage/Views/ChotCa/Index.cshtml", vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Nop(int quan, decimal tienHeThong, string? tienNop, string? ghiChu, CancellationToken ct)
    {
        var (se, quanLy) = await QuanAsync(quan, ct);
        if (se == null || quanLy) return Forbid();
        if (PosRules.ParseVnd(tienNop) is not { } tien) return Ve(quan, "Số tiền nộp chưa đúng.");
        var r = await CashShifts.SubmitAsync(_db, _tenant.UserId!, TenToi, tienHeThong, tien, ghiChu, null, DateTime.Now, ct, quan);
        return r.Ok ? Ve(quan, null, $"Đã chốt ca, nộp {PosRules.Money(r.Value!.TienNop)}. Chờ quản lý quán xác nhận.") : Ve(quan, r.Error);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Nhan(int quan, long id, string? tienNhan, string? ghiChu, CancellationToken ct)
    {
        if (!(await QuanAsync(quan, ct)).QuanLy) return Forbid();
        if (PosRules.ParseVnd(tienNhan) is not { } tien) return Ve(quan, "Số tiền nhận chưa đúng.");
        return DaNhan(quan, await CashShifts.ConfirmAsync(_db, id, tien, ghiChu, TenToi, DateTime.Now, ct, quan));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ThuTrucTiep(int quan, string userId, decimal tienHeThong, string? tienNhan, string? ghiChu, CancellationToken ct)
    {
        if (!(await QuanAsync(quan, ct)).QuanLy) return Forbid();
        if (PosRules.ParseVnd(tienNhan) is not { } tien) return Ve(quan, "Số tiền nhận chưa đúng.");
        var giu = string.IsNullOrEmpty(userId) ? null : (await CashShifts.HoldersAsync(_db, userId, ct, quan)).FirstOrDefault();
        if (giu == null) return Ve(quan, "Không có khoản tiền mặt nào cần nộp.");
        return DaNhan(quan, await CashShifts.SubmitAsync(_db, userId, giu.HoTen, tienHeThong, tien, ghiChu, TenToi, DateTime.Now, ct, quan));
    }

    /// <summary>Nhân viên lấy tiền bán hàng đang giữ để mua đồ cho quán.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Chi(int quan, PosExpenseKind loai, string? soTien, string? ghiChu, CancellationToken ct)
    {
        var (se, quanLy) = await QuanAsync(quan, ct);
        if (se == null || quanLy) return Forbid();
        var r = await CashShifts.SpendAsync(_db, quan, loai, PosRules.ParseVnd(soTien), ghiChu, Toi, DateTime.Now, ct);
        return r.Ok ? Ve(quan, null, $"Đã ghi chi {PosRules.Money(r.Value!.SoTien)}, trừ vào tiền phải nộp.") : Ve(quan, r.Error);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> XoaChi(int quan, long id, CancellationToken ct)
    {
        if ((await QuanAsync(quan, ct)).Quan == null) return Forbid();
        var r = await PosShopBooks.DeleteAsync(_db, quan, id, chiCuaToi: true, Toi, DateTime.Now, ct);
        return r.Ok ? Ve(quan, null, "Đã xóa khoản chi.") : Ve(quan, r.Error);
    }

    private IActionResult DaNhan(int quan, ServiceResult<CashHandover> r) => r.Ok
        ? Ve(quan, null, $"Đã nhận {PosRules.Money(r.Value!.TienNhan ?? 0)} từ {r.Value.HoTen}. {CashHandoverRules.DiffLabel(r.Value.ChenhLech)}.")
        : Ve(quan, r.Error);

    private IActionResult Ve(int quan, string? loi, string? tin = null)
    {
        if (tin != null) TempData["Success"] = tin;
        else TempData["Error"] = loi ?? "Không thực hiện được. Vui lòng thử lại.";
        return RedirectToAction(nameof(Index), new { quan });
    }
}
