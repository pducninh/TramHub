using EVStation.Core.Channels.Zalo;
using EVStation.Infrastructure.Data;
using EVStation.Infrastructure.Channels.Zalo;
using EVStation.Web.Infrastructure;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Web.Areas.Platform.Controllers;

/// <summary>Super Admin: OA chung của nền tảng (cho chủ đầu tư chưa có OA riêng) + theo dõi mọi OA.</summary>
[Area("Platform"), Authorize(Policy = Policies.SuperAdmin)]
public class ZaloOaController : Controller
{
    private const string FormView = "~/Views/Shared/ZaloOa/Form.cshtml";
    private readonly AppDbContext _db;
    private readonly ZaloSecretProtector _secrets;
    private readonly ZaloTokenService _tokens;
    private readonly IZaloApi _api;
    private readonly ZaloOptions _options;
    private readonly AuditWriter _audit;

    public ZaloOaController(AppDbContext db, ZaloSecretProtector secrets, ZaloTokenService tokens, IZaloApi api, ZaloOptions options, AuditWriter audit)
    {
        _db = db;
        _secrets = secrets;
        _tokens = tokens;
        _api = api;
        _options = options;
        _audit = audit;
    }

    public async Task<IActionResult> Index()
    {
        var oas = await _db.ZaloOas.AsNoTracking().Include(o => o.Tenant).OrderBy(o => o.TenantId != null).ThenBy(o => o.Ten).ToListAsync();
        var followers = await _db.ZaloFollowers.GroupBy(f => f.ZaloOaId)
            .Select(g => new { g.Key, QuanTam = g.Count(f => f.DangQuanTam), Khach = g.Count(f => f.CustomerId != null) })
            .ToDictionaryAsync(x => x.Key);
        ViewBag.WebhookUrl = ZaloOaAdmin.WebhookUrl(_options);
        return View(oas.Select(o => new ZaloOaListItem
        {
            Oa = o,
            TenChuDauTu = o.Tenant?.Ten,
            SoNguoiQuanTam = followers.TryGetValue(o.Id, out var f) ? f.QuanTam : 0,
            SoKhachLienKet = f?.Khach ?? 0,
        }).ToList());
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        if (await _db.ZaloOas.AnyAsync(o => o.TenantId == null))
        {
            TempData["Error"] = "Nền tảng đã có OA chung. Bấm Sửa để thay đổi.";
            return RedirectToAction(nameof(Index));
        }
        return View(FormView, new ZaloOaFormViewModel { LaOaChung = true, WebhookUrl = ZaloOaAdmin.WebhookUrl(_options) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ZaloOaFormViewModel vm)
    {
        vm.Id = null;
        vm.LaOaChung = true;
        vm.WebhookUrl = ZaloOaAdmin.WebhookUrl(_options);
        if (await _db.ZaloOas.AnyAsync(o => o.TenantId == null)) return RedirectToAction(nameof(Index));
        if (!ModelState.IsValid) return View(FormView, vm);
        if (await ZaloOaAdmin.ValidateAsync(_db, vm) is { } err)
        {
            ModelState.AddModelError(string.Empty, err);
            return View(FormView, vm);
        }
        var oa = new ZaloOa();
        ZaloOaAdmin.Apply(vm, oa, _secrets);
        _db.ZaloOas.Add(oa);
        _audit.Add("Kết nối Zalo OA chung", $"{oa.Ten} (OA {oa.OaId})");
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu OA chung của nền tảng.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var oa = await _db.ZaloOas.Include(o => o.Tenant).FirstOrDefaultAsync(o => o.Id == id);
        if (oa == null) return NotFound();
        var vm = ZaloOaAdmin.ToForm(oa, _options);
        vm.TenChuDauTu = oa.Tenant?.Ten;
        return View(FormView, vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, ZaloOaFormViewModel vm)
    {
        var oa = await _db.ZaloOas.Include(o => o.Tenant).FirstOrDefaultAsync(o => o.Id == id);
        if (oa == null) return NotFound();
        vm.Id = oa.Id;
        vm.LaOaChung = oa.TenantId == null;
        vm.TenChuDauTu = oa.Tenant?.Ten;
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
        _audit.Add("Sửa kết nối Zalo OA", $"{oa.Ten} (OA {oa.OaId})", oa.TenantId);
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Test(int id)
    {
        var oa = await _db.ZaloOas.FirstOrDefaultAsync(o => o.Id == id);
        if (oa == null) return NotFound();
        var r = await ZaloOaAdmin.TestAsync(_db, oa, _tokens, _api);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? $"Kết nối thành công: {r.Message}." : $"Zalo báo lỗi: {r.Message} (mã {r.Error}).";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int id)
    {
        var oa = await _db.ZaloOas.FirstOrDefaultAsync(o => o.Id == id);
        if (oa == null) return NotFound();
        oa.DangBat = !oa.DangBat;
        _audit.Add(oa.DangBat ? "Bật Zalo OA" : "Tắt Zalo OA", oa.Ten, oa.TenantId);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> NhatKy(int id)
    {
        var oa = await _db.ZaloOas.AsNoTracking().Include(o => o.Tenant).FirstOrDefaultAsync(o => o.Id == id);
        if (oa == null) return NotFound();
        var vm = new ZaloOaStatusViewModel { Oa = oa, WebhookUrl = ZaloOaAdmin.WebhookUrl(_options) };
        await ZaloOaAdmin.FillStatusAsync(_db, vm, id);
        return View(vm);
    }
}
