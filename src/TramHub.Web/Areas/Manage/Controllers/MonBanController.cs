using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class PosProductForm
{
    public int? Id { get; set; }
    [Required(ErrorMessage = "Nhập tên món."), StringLength(120)] public string Ten { get; set; } = "";
    [StringLength(50)] public string? Nhom { get; set; }
    public decimal Gia { get; set; }

    /// <summary>Giá như người dùng gõ ("25000", "25.000", "25.000 đ") — đọc bằng <see cref="PosRules.ParseVnd"/>.</summary>
    [StringLength(30)] public string? GiaNhap { get; set; }

    /// <summary>Nơi bán: "" = quầy chủ trạm ở mọi trạm · "t{id}" = quầy chủ trạm ở trạm · "q{id}" = quán.</summary>
    [StringLength(20)] public string? Ban { get; set; }
    public int ThuTu { get; set; }

    public static string BanOf(PosProduct p) => p.ShopId is int q ? "q" + q : p.StationId is int t ? "t" + t : "";
}

public class PosSettingForm
{
    [Range(100, 100_000)] public int GiaTriMotDiemVnd { get; set; } = 1000;
    [Range(0, 10_000_000)] public int TichDiemMoiVnd { get; set; } = 20000;
    public bool ChoGoiMonTaiXe { get; set; } = true;
}

public record PosStationQr(Station Tram, string Url, string Qr);

public class MonBanViewModel
{
    public List<PosProduct> Items { get; set; } = new();
    public List<Station> Trams { get; set; } = new();
    /// <summary>Quán người này được sửa thực đơn.</summary>
    public List<PosShop> Shops { get; set; } = new();
    public bool LaChuTram { get; set; }
    public PosProductForm Form { get; set; } = new();
    public PosSettingForm Setting { get; set; } = new();
    public List<PosStationQr> Qrs { get; set; } = new();
}

/// <summary>
/// Thực đơn bán hàng: chủ đầu tư — mọi quầy / quán, cấu hình điểm, QR gọi món; quản lý quán — CHỈ thực đơn quán mình.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos)]
public class MonBanController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly SiteOptions _site;
    private readonly ITenantContext _tenant;
    private readonly PosAccess _access;

    public MonBanController(AppDbContext db, AuditWriter audit, SiteOptions site, ITenantContext tenant, PosAccess access)
    {
        _db = db;
        _audit = audit;
        _site = site;
        _tenant = tenant;
        _access = access;
    }

    public async Task<IActionResult> Index(int? sua, string? ban, CancellationToken ct)
    {
        if (!await _access.CanManageAsync(ct)) return Forbid();
        var vm = await BuildAsync(ct);
        if (sua != null && vm.Items.FirstOrDefault(p => p.Id == sua) is { } p)
            vm.Form = new PosProductForm { Id = p.Id, Ten = p.Ten, Nhom = p.Nhom, Gia = p.Gia, Ban = PosProductForm.BanOf(p), ThuTu = p.ThuTu };
        else vm.Form.Ban = ban ?? (vm.LaChuTram ? "" : vm.Shops.Select(s => "q" + s.Id).FirstOrDefault());
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Luu([Bind(Prefix = "Form")] PosProductForm form, CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        if (managed is { Count: 0 }) return Forbid();

        form.Gia = PosRules.ParseVnd(form.GiaNhap) ?? 0;
        if (form.Gia < 1000 || form.Gia > 10_000_000)
            ModelState.AddModelError("Form.GiaNhap", "Giá phải từ 1.000 đ đến 10.000.000 đ — VD: 25000 hoặc 25.000.");

        // Nơi bán: quán (kiểm quyền quản lý) hoặc quầy chủ trạm (chỉ chủ đầu tư).
        int? shopId = null, stationId = null;
        var ban = form.Ban?.Trim() ?? "";
        if (ban.StartsWith('q') && int.TryParse(ban[1..], out var q))
        {
            var shop = await _db.PosShops.AsNoTracking().FirstOrDefaultAsync(s => s.Id == q, ct);
            if (shop == null || (managed != null && !managed.Contains(q))) ModelState.AddModelError("Form.Ban", "Quán không hợp lệ.");
            else (shopId, stationId) = (shop.Id, shop.StationId);
        }
        else if (managed != null) ModelState.AddModelError("Form.Ban", "Chọn quán của bạn.");
        else if (ban.StartsWith('t') && int.TryParse(ban[1..], out var t))
        {
            if (!await _db.Stations.AnyAsync(s => s.Id == t, ct)) ModelState.AddModelError("Form.Ban", "Trạm không hợp lệ.");
            else stationId = t;
        }

        PosProduct? p = null;
        if (form.Id is int id)
        {
            p = await _db.PosProducts.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (p == null || !CanEdit(p, managed)) return NotFound();
        }
        if (!ModelState.IsValid)
        {
            var vm = await BuildAsync(ct);
            vm.Form = form;
            return View("Index", vm);
        }

        if (p == null)
        {
            p = new PosProduct();
            _db.PosProducts.Add(p);
        }
        p.Ten = form.Ten.Trim();
        p.Nhom = string.IsNullOrWhiteSpace(form.Nhom) ? null : form.Nhom.Trim();
        p.Gia = Math.Round(form.Gia, 0);
        p.ShopId = shopId;
        p.StationId = stationId;
        p.ThuTu = form.ThuTu;
        _audit.Add(form.Id == null ? "Thêm món bán" : "Sửa món bán", $"{p.Ten} – {PosRules.Money(p.Gia)}" + (shopId != null ? $" (quán #{shopId})" : ""));
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã lưu món \"{p.Ten}\".";
        return RedirectToAction(nameof(Index), new { ban = form.Ban });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BatTat(int id, CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        var p = await _db.PosProducts.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null || !CanEdit(p, managed)) return NotFound();
        p.DangBan = !p.DangBan;
        _audit.Add(p.DangBan ? "Mở bán món" : "Ngưng bán món", p.Ten);
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CaiDat([Bind(Prefix = "Setting")] PosSettingForm form, CancellationToken ct)
    {
        if (!_access.LaChuTram) return Forbid();
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Giá trị 1 điểm từ 100 đ đến 100.000 đ; mức tích điểm từ 0 (không cộng điểm).";
            return RedirectToAction(nameof(Index));
        }
        // Giá trị điểm dùng chung bán hàng + rửa xe (một ví).
        await PointValue.SetAsync(_db, form.GiaTriMotDiemVnd, ct);
        var s = _db.PosSettings.Local.First();
        s.TichDiemMoiVnd = form.TichDiemMoiVnd;
        s.ChoGoiMonTaiXe = form.ChoGoiMonTaiXe;
        _audit.Add("Cấu hình bán hàng", $"1 điểm = {s.GiaTriMotDiemVnd:N0} đ · tích 1 điểm / {s.TichDiemMoiVnd:N0} đ · gọi món tại xe: {(s.ChoGoiMonTaiXe ? "bật" : "tắt")}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = await _db.PosProducts.AnyAsync(ct)
            ? "Đã lưu cấu hình điểm & gọi món."
            : "Đã lưu cấu hình điểm & gọi món. Thực đơn chưa có món nào — thêm món ở khung \"Thêm món\" rồi bấm \"Lưu món\".";
        return RedirectToAction(nameof(Index));
    }

    private static bool CanEdit(PosProduct p, HashSet<int>? managed) =>
        managed == null || (p.ShopId is int q && managed.Contains(q));

    private async Task<MonBanViewModel> BuildAsync(CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        var trams = await _db.Stations.AsNoTracking().Where(s => s.DangHoatDong).OrderBy(s => s.TenTram).ToListAsync(ct);
        var shops = await _db.PosShops.AsNoTracking().Include(s => s.Station)
            .Where(s => s.DangHoatDong).OrderBy(s => s.Station!.TenTram).ThenBy(s => s.Ten).ToListAsync(ct);
        var items = _db.PosProducts.AsNoTracking().Include(p => p.Station).Include(p => p.Shop).AsQueryable();
        if (managed != null)
        {
            shops = shops.Where(s => managed.Contains(s.Id)).ToList();
            items = items.Where(p => p.ShopId != null && managed.Contains(p.ShopId.Value));
        }
        var s = await PosService.SettingAsync(_db, _tenant.TenantId ?? 0, ct);
        return new MonBanViewModel
        {
            LaChuTram = managed == null,
            Items = await items.OrderBy(p => p.ShopId).ThenBy(p => p.Nhom).ThenBy(p => p.ThuTu).ThenBy(p => p.Ten).ToListAsync(ct),
            Trams = trams,
            Shops = shops,
            Setting = new PosSettingForm { GiaTriMotDiemVnd = await PointValue.CurrentAsync(_db, ct), TichDiemMoiVnd = s.TichDiemMoiVnd, ChoGoiMonTaiXe = s.ChoGoiMonTaiXe },
            Qrs = managed != null ? [] : trams.Select(t =>
            {
                var url = _site.Url("/goi-mon/" + Uri.EscapeDataString(t.MaTram));
                return new PosStationQr(t, url, QrImage.DataUri(url, 6));
            }).ToList(),
        };
    }
}
