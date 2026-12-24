using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Shared.Media;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>Thông tin quán chủ quán được tự sửa (điều khoản điểm / trạm / ngừng hoạt động vẫn do chủ đầu tư ở trang Quán tại trạm).</summary>
public class ShopProfileForm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Nhập tên quán."), StringLength(120)] public string Ten { get; set; } = "";
    [StringLength(20)] public string? SoDienThoai { get; set; }
    [StringLength(PosPhotoRules.MaxGioMoCua)] public string? GioMoCua { get; set; }
    [StringLength(PosPhotoRules.MaxMoTa)] public string? MoTa { get; set; }
    public bool NhanGoiMonTaiXe { get; set; } = true;
    public bool XoaLogo { get; set; }
}

public class TrangQuanViewModel
{
    /// <summary>Quán người này được quản lý (chủ đầu tư: mọi quán đang hoạt động).</summary>
    public List<PosShop> Shops { get; set; } = new();
    public PosShop Shop { get; set; } = null!;
    public ShopProfileForm Form { get; set; } = new();
    public PosShopDashboard Stats { get; set; } = null!;
    public Dictionary<int, PosProduct> Mon { get; set; } = new();
    public int ChoThuTien { get; set; }
    public int SoMon { get; set; }
    public int SoMonChuaAnh { get; set; }
    public string? LogoUrl { get; set; }
    public string GoiMonUrl { get; set; } = "";
    public bool LaChuTram { get; set; }
}

/// <summary>
/// "Trang quán" — màn hình quản lý riêng của chủ quán (quản lý quán) và chủ đầu tư: tổng quan doanh thu, món bán chạy,
/// lối tắt bán hàng / thực đơn / in / đối soát, tự sửa thông tin & logo quán. Nhân viên quán thường không vào được.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos)]
public class QuanCuaToiController : Controller
{
    private readonly AppDbContext _db;
    private readonly PosAccess _access;
    private readonly PosPhotos _photos;
    private readonly AuditWriter _audit;
    private readonly SiteOptions _site;

    private const long MaxBody = PosPhotoRules.MaxUploadBytes + 256 * 1024;

    public QuanCuaToiController(AppDbContext db, PosAccess access, PosPhotos photos, AuditWriter audit, SiteOptions site)
    {
        _db = db;
        _access = access;
        _photos = photos;
        _audit = audit;
        _site = site;
    }

    public async Task<IActionResult> Index(int? quan, CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        if (managed is { Count: 0 }) return RedirectToAction("Index", "BanHang");
        var shops = await ShopsAsync(managed, ct);
        if (shops.Count == 0)
        {
            if (managed != null) return RedirectToAction("Index", "BanHang");
            TempData["Error"] = "Chưa có quán nào tại trạm. Thêm quán trước, rồi mở Trang quán để xem doanh thu và thông tin quán.";
            return RedirectToAction("Index", "Quan");
        }
        var shop = shops.FirstOrDefault(s => s.Id == quan) ?? shops[0];
        return View(await BuildAsync(shops, shop, managed == null, ct));
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxBody), RequestFormLimits(MultipartBodyLengthLimit = MaxBody)]
    public async Task<IActionResult> Luu([Bind(Prefix = "Form")] ShopProfileForm f, IFormFile? logo, CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        if (managed is { Count: 0 } || (managed != null && !managed.Contains(f.Id))) return Forbid();
        var shop = await _db.PosShops.FirstOrDefaultAsync(s => s.Id == f.Id && s.DangHoatDong, ct);
        if (shop == null) return NotFound();

        var phone = string.IsNullOrWhiteSpace(f.SoDienThoai) ? null : TextNormalizer.Phone(f.SoDienThoai);
        if (!string.IsNullOrWhiteSpace(f.SoDienThoai) && phone == null)
            ModelState.AddModelError("Form.SoDienThoai", "Số điện thoại chưa đúng (10 chữ số, bắt đầu bằng 0).");
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Distinct());
            return RedirectToAction(nameof(Index), new { quan = f.Id });
        }

        shop.Ten = f.Ten.Trim();
        shop.SoDienThoai = phone;
        shop.GioMoCua = PosPhotoRules.CleanText(f.GioMoCua, PosPhotoRules.MaxGioMoCua);
        shop.MoTa = PosPhotoRules.CleanMoTa(f.MoTa);
        shop.NhanGoiMonTaiXe = f.NhanGoiMonTaiXe;
        var hasLogo = logo is { Length: > 0 };
        _audit.Add("Sửa thông tin quán", $"{shop.Ten}{(hasLogo ? " · đổi logo" : f.XoaLogo && shop.LogoTep != null ? " · bỏ logo" : "")} · gọi món tại xe: {(shop.NhanGoiMonTaiXe ? "nhận" : "tạm ngưng")}");

        await using var stream = hasLogo ? logo!.OpenReadStream() : null;
        var r = await _photos.SaveLogoAsync(shop, stream == null ? null : new PhotoUpload(stream, logo!.Length, logo.FileName), f.XoaLogo, ct);
        if (!r.Ok)
        {
            _db.ChangeTracker.Clear();
            TempData["Error"] = $"Logo: {r.Error} Thông tin quán chưa được lưu — chọn lại logo hoặc lưu không kèm logo.";
        }
        else TempData["Success"] = $"Đã lưu thông tin quán \"{shop.Ten}\".";
        return RedirectToAction(nameof(Index), new { quan = f.Id });
    }

    private Task<List<PosShop>> ShopsAsync(HashSet<int>? managed, CancellationToken ct) =>
        _db.PosShops.AsNoTracking().Include(s => s.Station)
            .Where(s => s.DangHoatDong && (managed == null || managed.Contains(s.Id)))
            .OrderBy(s => s.Station!.TenTram).ThenBy(s => s.Ten).ToListAsync(ct);

    private async Task<TrangQuanViewModel> BuildAsync(List<PosShop> shops, PosShop shop, bool laChuTram, CancellationToken ct)
    {
        var today = DateTime.Today;
        var from = PosShopStats.LoadFrom(today);
        var orders = await _db.PosOrders.AsNoTracking().Include(o => o.Lines)
            .Where(o => o.ShopId == shop.Id && o.TrangThai == PosOrderStatus.DaThanhToan && o.ThanhToanLuc >= from)
            .ToListAsync(ct);
        var stats = PosShopStats.Build(orders, today);
        var topIds = stats.BanChay.Where(t => t.ProductId != null).Select(t => t.ProductId!.Value).ToList();
        var menu = await _db.PosProducts.AsNoTracking().Where(p => p.ShopId == shop.Id && p.DangBan)
            .Select(p => new { p.AnhTep }).ToListAsync(ct);
        var setting = await PosService.SettingAsync(_db, shop.TenantId, ct);
        return new TrangQuanViewModel
        {
            Shops = shops,
            Shop = shop,
            LaChuTram = laChuTram,
            Stats = stats,
            Mon = await _db.PosProducts.AsNoTracking().Where(p => topIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct),
            ChoThuTien = await _db.PosOrders.CountAsync(o => o.ShopId == shop.Id && o.TrangThai == PosOrderStatus.ChoThanhToan
                                                          && o.TaoLuc >= today.AddDays(-1), ct),
            SoMon = menu.Count,
            SoMonChuaAnh = menu.Count(m => m.AnhTep == null),
            LogoUrl = PosShopRules.LogoOf(shop, setting, thumb: false),
            GoiMonUrl = _site.Url($"/goi-mon/{Uri.EscapeDataString(shop.Station?.MaTram ?? "")}?quan={shop.Id}"),
            Form = new ShopProfileForm
            {
                Id = shop.Id, Ten = shop.Ten, SoDienThoai = shop.SoDienThoai, GioMoCua = shop.GioMoCua, MoTa = shop.MoTa,
                NhanGoiMonTaiXe = shop.NhanGoiMonTaiXe,
            },
        };
    }
}
