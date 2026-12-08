using EVStation.Core.Shared;
using EVStation.Core.Channels.Zalo;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Channels.Zalo;
using EVStation.Web.Infrastructure;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Web.Areas.Manage.Controllers;

/// <summary>
/// Zalo OA riêng của chủ đầu tư. Chưa kết nối thì dùng OA chung của nền tảng (nếu có).
/// Bảng ZaloOas không lọc theo chủ đầu tư → MỌI truy vấn ở đây phải lọc TenantId của người đăng nhập.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu)]
public class ZaloOaController : Controller
{
    private const string FormView = "~/Views/Shared/ZaloOa/Form.cshtml";
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ZaloSecretProtector _secrets;
    private readonly ZaloTokenService _tokens;
    private readonly IZaloApi _api;
    private readonly ZaloOptions _options;
    private readonly AuditWriter _audit;

    public ZaloOaController(AppDbContext db, ITenantContext tenant, ZaloSecretProtector secrets, ZaloTokenService tokens,
        IZaloApi api, ZaloOptions options, AuditWriter audit)
    {
        _db = db;
        _tenant = tenant;
        _secrets = secrets;
        _tokens = tokens;
        _api = api;
        _options = options;
        _audit = audit;
    }

    private int Me => _tenant.TenantId!.Value;

    private Task<ZaloOa?> MineAsync() => _db.ZaloOas.FirstOrDefaultAsync(o => o.TenantId == Me);

    public async Task<IActionResult> Index()
    {
        var oa = await MineAsync();
        var vm = new ZaloOaStatusViewModel { Oa = oa, WebhookUrl = ZaloOaAdmin.WebhookUrl(_options) };
        if (oa == null)
            vm.TenOaChung = await _db.ZaloOas.Where(o => o.TenantId == null && o.DangBat).Select(o => o.Ten).FirstOrDefaultAsync();
        var shown = oa ?? await _db.ZaloOas.FirstOrDefaultAsync(o => o.TenantId == null && o.DangBat);
        if (oa != null) await ZaloOaAdmin.FillStatusAsync(_db, vm, oa.Id);
        if (shown != null)
        {
            // OA chung: chỉ đếm khách / quản trị của chủ đầu tư này, không hiện nhật ký của chủ đầu tư khác.
            if (oa == null)
            {
                var myUsers = _db.Users.Where(u => u.TenantId == Me).Select(u => u.Id);
                vm.SoQuanTriLienKet = await _db.ZaloFollowers.CountAsync(f => f.ZaloOaId == shown.Id && f.UserId != null && myUsers.Contains(f.UserId));
            }
        }
        vm.SoThongBaoCho = await _db.ZaloOutbounds.CountAsync(o => o.TenantId == Me && o.TrangThai == ZaloOutboundStatus.ChoGui);
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        if (await MineAsync() != null) return RedirectToAction(nameof(Edit));
        return View(FormView, new ZaloOaFormViewModel { WebhookUrl = ZaloOaAdmin.WebhookUrl(_options) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ZaloOaFormViewModel vm)
    {
        vm.Id = null;
        vm.WebhookUrl = ZaloOaAdmin.WebhookUrl(_options);
        if (await MineAsync() != null) return RedirectToAction(nameof(Edit));
        if (!ModelState.IsValid) return View(FormView, vm);
        if (await ZaloOaAdmin.ValidateAsync(_db, vm) is { } err)
        {
            ModelState.AddModelError(string.Empty, err);
            return View(FormView, vm);
        }
        var oa = new ZaloOa { TenantId = Me };
        ZaloOaAdmin.Apply(vm, oa, _secrets);
        _db.ZaloOas.Add(oa);
        _audit.Add("Kết nối Zalo OA", $"{oa.Ten} (OA {oa.OaId})");
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu kết nối Zalo OA. Bấm \"Kiểm tra kết nối\" để thử.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit()
    {
        var oa = await MineAsync();
        if (oa == null) return RedirectToAction(nameof(Create));
        return View(FormView, ZaloOaAdmin.ToForm(oa, _options));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(ZaloOaFormViewModel vm)
    {
        var oa = await MineAsync();
        if (oa == null) return RedirectToAction(nameof(Create));
        vm.Id = oa.Id;
        vm.WebhookUrl = ZaloOaAdmin.WebhookUrl(_options);
        vm.CoAppSecret = oa.AppSecretMaHoa != null;
        vm.CoOaSecret = oa.OaSecretMaHoa != null;
        vm.CoAccessToken = oa.AccessTokenMaHoa != null;
        vm.CoRefreshToken = oa.RefreshTokenMaHoa != null;
        if (!ModelState.IsValid) return View(FormView, vm);
        if (await ZaloOaAdmin.ValidateAsync(_db, vm) is { } err)
        {
            ModelState.AddModelError(string.Empty, err);
            return View(FormView, vm);
        }
        ZaloOaAdmin.Apply(vm, oa, _secrets);
        _audit.Add("Sửa kết nối Zalo OA", $"{oa.Ten} (OA {oa.OaId})");
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu kết nối Zalo OA.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Test()
    {
        var oa = await MineAsync();
        if (oa == null) return RedirectToAction(nameof(Index));
        var r = await ZaloOaAdmin.TestAsync(_db, oa, _tokens, _api);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? $"Kết nối thành công: {r.Message}." : $"Zalo báo lỗi: {r.Message} (mã {r.Error}).";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle()
    {
        var oa = await MineAsync();
        if (oa == null) return RedirectToAction(nameof(Index));
        oa.DangBat = !oa.DangBat;
        _audit.Add(oa.DangBat ? "Bật Zalo OA" : "Tắt Zalo OA", oa.Ten);
        await _db.SaveChangesAsync();
        TempData["Success"] = oa.DangBat ? "Đã bật Zalo OA." : "Đã tắt Zalo OA — hệ thống không nhắn tin cho khách của bạn nữa.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Gỡ kết nối OA riêng (xóa cả danh sách người quan tâm & liên kết) — quay về OA chung của nền tảng.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete()
    {
        var oa = await MineAsync();
        if (oa == null) return RedirectToAction(nameof(Index));
        _db.ZaloOas.Remove(oa);
        _audit.Add("Gỡ kết nối Zalo OA", $"{oa.Ten} (OA {oa.OaId})");
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã gỡ kết nối Zalo OA.";
        return RedirectToAction(nameof(Index));
    }
}
