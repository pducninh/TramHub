using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared.Wallet;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>Danh mục quà đổi điểm — chủ đầu tư tự đặt số điểm; nhân viên chỉ xem.</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.Loyalty)]
public class QuaTangController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;

    public QuaTangController(AppDbContext db, AuditWriter audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<IActionResult> Index()
    {
        var stats = await _db.Redemptions.GroupBy(r => r.RewardId)
            .Select(g => new { g.Key, DaDoi = g.Count(r => r.TrangThai != RedemptionStatus.Huy), DaDung = g.Count(r => r.TrangThai == RedemptionStatus.DaDung) })
            .ToDictionaryAsync(x => x.Key);
        ViewBag.UrlTheLe = TheLeViewModel.Link((await TramHub.Infrastructure.Loyalty.ProgramTermsQueries.SlugsAsync(_db, _db.CurrentTenantId)).FirstOrDefault());
        ViewBag.HanDiemThang = await _db.Tenants.Where(x => x.Id == _db.CurrentTenantId).Select(x => x.HanDiemThang).FirstOrDefaultAsync();
        ViewBag.ThuongGioiThieu = await _db.Tenants.Where(x => x.Id == _db.CurrentTenantId).Select(x => x.ThuongGioiThieuDiem).FirstOrDefaultAsync();
        ViewBag.ChaoMung = await _db.Tenants.Where(x => x.Id == _db.CurrentTenantId).Select(x => new int?[] { x.ThuongKichHoatDiem, x.ThuongLienKetZaloDiem }).FirstOrDefaultAsync();
        var list = await _db.Rewards.AsNoTracking().OrderBy(r => r.ThuTu).ThenBy(r => r.SoDiem).ToListAsync();
        return View(list.Select(r => new RewardListItem
        {
            Reward = r,
            DaDoi = stats.TryGetValue(r.Id, out var s) ? s.DaDoi : 0,
            DaDung = s?.DaDung ?? 0,
        }).ToList());
    }

    /// <summary>Chủ đầu tư bật / tắt hết hạn điểm (null = không hết hạn). Áp dụng từ lần chạy hằng ngày kế tiếp.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> HanDiem(int? thang)
    {
        if (thang is not (null or 6 or 12 or 18 or 24 or 36)) return BadRequest();
        var t = await _db.Tenants.FirstAsync(x => x.Id == _db.CurrentTenantId);
        t.HanDiemThang = thang;
        _audit.Add("Đổi hạn điểm", thang == null ? "Không hết hạn" : $"{thang} tháng");
        await _db.SaveChangesAsync();
        TempData["Success"] = thang == null ? "Điểm của khách không hết hạn." : $"Điểm hết hạn sau {thang} tháng kể từ ngày cộng.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Khách giới thiệu khách: điểm thưởng cho mỗi bên (null = tắt).</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> ThuongGioiThieu(int? diem)
    {
        if (diem != null && !TramHub.Core.Shared.ReferralRules.MucThuong.Contains(diem.Value)) return BadRequest();
        var t = await _db.Tenants.FirstAsync(x => x.Id == _db.CurrentTenantId);
        t.ThuongGioiThieuDiem = diem;
        _audit.Add("Đổi thưởng giới thiệu bạn bè", diem == null ? "Tắt" : $"{diem} điểm mỗi bên");
        await _db.SaveChangesAsync();
        TempData["Success"] = diem == null ? "Đã tắt thưởng giới thiệu." : $"Khách giới thiệu bạn sạc lần đầu: mỗi bên được {diem} điểm.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Thưởng chào mừng khách mới: kích hoạt ví / liên kết Zalo OA (null = tắt).</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> ThuongChaoMung(int? kichHoat, int? zalo)
    {
        if (!WelcomeBonusRules.ValidLevel(kichHoat) || !WelcomeBonusRules.ValidLevel(zalo)) return BadRequest();
        var t = await _db.Tenants.FirstAsync(x => x.Id == _db.CurrentTenantId);
        t.ThuongKichHoatDiem = kichHoat;
        t.ThuongLienKetZaloDiem = zalo;
        _audit.Add("Đổi thưởng chào mừng khách mới",
            $"Kích hoạt ví: {(kichHoat == null ? "tắt" : $"{kichHoat} điểm")} · Liên kết Zalo: {(zalo == null ? "tắt" : $"{zalo} điểm")}");
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu thưởng chào mừng khách mới.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Create() => View("Form", await WithShopsAsync(new RewardFormViewModel()));

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Create(RewardFormViewModel vm)
    {
        await CheckShopAsync(vm);
        if (!ModelState.IsValid) return View("Form", await WithShopsAsync(vm));
        var r = new Reward();
        Apply(r, vm);
        _db.Rewards.Add(r);
        _audit.Add("Thêm quà đổi điểm", $"{r.Ten} – {r.SoDiem} điểm");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã thêm quà {r.Ten}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Edit(int id)
    {
        var r = await _db.Rewards.FindAsync(id);
        if (r == null) return NotFound();
        return View("Form", await WithShopsAsync(new RewardFormViewModel
        {
            Id = r.Id, Ten = r.Ten, MoTa = r.MoTa, SoDiem = r.SoDiem, SoLuongCon = r.SoLuongCon,
            SoNgayHieuLuc = r.SoNgayHieuLuc, ThuTu = r.ThuTu, DangMo = r.DangMo, LoaiQua = r.LoaiQua,
            QuanId = r.QuanId, TraQuanVnd = r.TraQuanVnd,
        }));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Edit(int id, RewardFormViewModel vm)
    {
        var r = await _db.Rewards.FindAsync(id);
        if (r == null) return NotFound();
        await CheckShopAsync(vm);
        if (!ModelState.IsValid) return View("Form", await WithShopsAsync(vm));
        Apply(r, vm);
        _audit.Add("Sửa quà đổi điểm", $"{r.Ten} – {r.SoDiem} điểm");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã lưu quà {r.Ten}. Mã khách đã đổi trước đó giữ nguyên.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Toggle(int id)
    {
        var r = await _db.Rewards.FindAsync(id);
        if (r == null) return NotFound();
        r.DangMo = !r.DangMo;
        _audit.Add(r.DangMo ? "Mở đổi quà" : "Ngưng đổi quà", r.Ten);
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    private static void Apply(Reward r, RewardFormViewModel vm)
    {
        r.Ten = vm.Ten.Trim();
        r.MoTa = string.IsNullOrWhiteSpace(vm.MoTa) ? null : vm.MoTa.Trim();
        r.SoDiem = vm.SoDiem;
        r.SoLuongCon = vm.SoLuongCon;
        r.SoNgayHieuLuc = vm.SoNgayHieuLuc;
        r.ThuTu = vm.ThuTu;
        r.DangMo = vm.DangMo;
        r.LoaiQua = vm.LoaiQua is { } loai && Enum.IsDefined(loai) ? loai : RewardCategories.Guess(r.Ten);
        r.QuanId = vm.QuanId;
        r.TraQuanVnd = vm.QuanId == null ? null : vm.TraQuanVnd;
    }

    /// <summary>Quán có thể gắn quà: quán đang hoạt động của chủ đầu tư (module Bán hàng bật mới có quán).</summary>
    private async Task<RewardFormViewModel> WithShopsAsync(RewardFormViewModel vm)
    {
        vm.Shops = await _db.PosShops.AsNoTracking().Include(s => s.Station)
            .Where(s => s.DangHoatDong || s.Id == vm.QuanId).OrderBy(s => s.Station!.TenTram).ThenBy(s => s.Ten).ToListAsync();
        vm.GiaTriMotDiemVnd = await PointValue.CurrentAsync(_db, default);
        return vm;
    }

    private async Task CheckShopAsync(RewardFormViewModel vm)
    {
        if (vm.QuanId is int q && !await _db.PosShops.AnyAsync(s => s.Id == q))
            ModelState.AddModelError(nameof(vm.QuanId), "Quán không tồn tại.");
    }
}
