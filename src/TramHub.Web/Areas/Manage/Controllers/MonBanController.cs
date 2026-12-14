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
    public int? StationId { get; set; }
    public int ThuTu { get; set; }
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
    public PosProductForm Form { get; set; } = new();
    public PosSettingForm Setting { get; set; } = new();
    public List<PosStationQr> Qrs { get; set; } = new();
}

/// <summary>Thực đơn bán hàng, cấu hình điểm và mã QR gọi món tại xe. Chỉ chủ đầu tư.</summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu), RequireModule(SourceModule.Pos)]
public class MonBanController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly SiteOptions _site;
    private readonly ITenantContext _tenant;

    public MonBanController(AppDbContext db, AuditWriter audit, SiteOptions site, ITenantContext tenant)
    {
        _db = db;
        _audit = audit;
        _site = site;
        _tenant = tenant;
    }

    public async Task<IActionResult> Index(int? sua, CancellationToken ct)
    {
        var vm = await BuildAsync(ct);
        if (sua != null && vm.Items.FirstOrDefault(p => p.Id == sua) is { } p)
            vm.Form = new PosProductForm { Id = p.Id, Ten = p.Ten, Nhom = p.Nhom, Gia = p.Gia, StationId = p.StationId, ThuTu = p.ThuTu };
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Luu([Bind(Prefix = "Form")] PosProductForm form, CancellationToken ct)
    {
        var trams = await _db.Stations.AsNoTracking().Select(s => s.Id).ToListAsync(ct);
        form.Gia = PosRules.ParseVnd(form.GiaNhap) ?? 0;
        if (form.Gia < 1000 || form.Gia > 10_000_000)
            ModelState.AddModelError("Form.GiaNhap", "Giá phải từ 1.000 đ đến 10.000.000 đ — VD: 25000 hoặc 25.000.");
        if (form.StationId != null && !trams.Contains(form.StationId.Value))
            ModelState.AddModelError("Form.StationId", "Trạm không hợp lệ.");
        if (!ModelState.IsValid)
        {
            var vm = await BuildAsync(ct);
            vm.Form = form;
            return View("Index", vm);
        }

        PosProduct? p;
        if (form.Id is int id)
        {
            p = await _db.PosProducts.FindAsync([id], ct);
            if (p == null) return NotFound();
        }
        else
        {
            p = new PosProduct();
            _db.PosProducts.Add(p);
        }
        p.Ten = form.Ten.Trim();
        p.Nhom = string.IsNullOrWhiteSpace(form.Nhom) ? null : form.Nhom.Trim();
        p.Gia = Math.Round(form.Gia, 0);
        p.StationId = form.StationId;
        p.ThuTu = form.ThuTu;
        _audit.Add(form.Id == null ? "Thêm món bán" : "Sửa món bán", $"{p.Ten} – {PosRules.Money(p.Gia)}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã lưu món \"{p.Ten}\".";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BatTat(int id, CancellationToken ct)
    {
        var p = await _db.PosProducts.FindAsync([id], ct);
        if (p == null) return NotFound();
        p.DangBan = !p.DangBan;
        _audit.Add(p.DangBan ? "Mở bán món" : "Ngưng bán món", p.Ten);
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CaiDat([Bind(Prefix = "Setting")] PosSettingForm form, CancellationToken ct)
    {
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

    private async Task<MonBanViewModel> BuildAsync(CancellationToken ct)
    {
        var trams = await _db.Stations.AsNoTracking().Where(s => s.DangHoatDong).OrderBy(s => s.TenTram).ToListAsync(ct);
        var s = await PosService.SettingAsync(_db, _tenant.TenantId ?? 0, ct);
        return new MonBanViewModel
        {
            Items = await _db.PosProducts.AsNoTracking().Include(p => p.Station)
                .OrderBy(p => p.Nhom).ThenBy(p => p.ThuTu).ThenBy(p => p.Ten).ToListAsync(ct),
            Trams = trams,
            Setting = new PosSettingForm { GiaTriMotDiemVnd = await PointValue.CurrentAsync(_db, ct), TichDiemMoiVnd = s.TichDiemMoiVnd, ChoGoiMonTaiXe = s.ChoGoiMonTaiXe },
            Qrs = trams.Select(t =>
            {
                var url = _site.Url("/goi-mon/" + Uri.EscapeDataString(t.MaTram));
                return new PosStationQr(t, url, QrImage.DataUri(url, 6));
            }).ToList(),
        };
    }
}
