using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Infrastructure.Shared.Media;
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

    [StringLength(PosPhotoRules.MaxMoTa)] public string? MoTa { get; set; }
    public bool NoiBat { get; set; }

    /// <summary>Giá vốn như người dùng gõ; trống = chưa có.</summary>
    [StringLength(30)] public string? GiaVon { get; set; }
    /// <summary>Thuế suất GTGT riêng; null = theo cài đặt hóa đơn điện tử.</summary>
    public int? ThueSuat { get; set; }
    public bool TheoDoiKho { get; set; }
    [Range(0, PosStockRules.MaxSoLuong)] public int MucSapHet { get; set; } = 5;

    /// <summary>Bỏ ảnh hiện có (khi không chọn ảnh mới).</summary>
    public bool XoaAnh { get; set; }

    /// <summary>Ảnh đang gửi kèm là ảnh AI vẽ.</summary>
    public bool AnhAi { get; set; }

    /// <summary>Ảnh hiện có (chỉ để hiển thị khi sửa).</summary>
    public string? AnhUrl { get; set; }

    public static string BanOf(PosProduct p) => p.ShopId is int q ? "q" + q : p.StationId is int t ? "t" + t : "";
}

public class PosOptionInput
{
    public int? Id { get; set; }
    public string? Ten { get; set; }
    public string? Gia { get; set; }
    /// <summary>Tiền vốn thêm.</summary>
    public string? Von { get; set; }
}

public class PosOptionGroupForm
{
    public int? Id { get; set; }
    public int? Quan { get; set; }
    public string? Ten { get; set; }
    public bool ChonNhieu { get; set; }
    public bool BatBuoc { get; set; }
    public int ThuTu { get; set; }
    public List<PosOptionInput> LuaChon { get; set; } = new();
    public List<int> MonIds { get; set; } = new();
}

public class PosOptionsViewModel
{
    public int? Quan { get; set; }
    public List<PosPlace> NoiBan { get; set; } = new();
    public List<PosOptionGroup> Nhom { get; set; } = new();
    public List<PosProduct> Mon { get; set; } = new();
    public PosOptionGroupForm Form { get; set; } = new();
}

public class PosSettingForm
{
    [Range(100, 100_000)] public int GiaTriMotDiemVnd { get; set; } = 1000;
    [Range(0, 10_000_000)] public int TichDiemMoiVnd { get; set; } = 20000;
    public bool ChoGoiMonTaiXe { get; set; } = true;
}

public class PosImportViewModel
{
    public string Ban { get; set; } = "";
    public bool CapNhat { get; set; }
    public string TenFile { get; set; } = "";
    public string NoiBan { get; set; } = "";
    public List<PosImportPlanRow> Plan { get; set; } = new();
    /// <summary>Các dòng sẽ ghi, đã mã hóa + hạn 30 phút (chống sửa tay).</summary>
    public string Data { get; set; } = "";
    public int Count(PosImportAction a) => Plan.Count(p => p.Action == a);
}

public record PosStationQr(Station Tram, string Url, string Qr);

public class MonBanViewModel
{
    public List<PosProduct> Items { get; set; } = new();
    public List<Station> Trams { get; set; } = new();
    /// <summary>Quán người này được sửa thực đơn.</summary>
    public List<PosShop> Shops { get; set; } = new();
    public bool LaChuTram { get; set; }
    /// <summary>Có khóa AI tạo ảnh → hiện nút "Tạo ảnh bằng AI".</summary>
    public bool CoAiTaoAnh { get; set; }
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
    private readonly PosPhotos _photos;
    private readonly PosAiPhotos _aiPhotos;
    private readonly IDataProtectionProvider _protection;

    /// <summary>Ảnh món tối đa gửi lên (trình duyệt đã thu nhỏ còn ~1–2 MB; chặn dự phòng).</summary>
    private const long MaxBody = PosPhotoRules.MaxUploadBytes + 256 * 1024;

    public MonBanController(AppDbContext db, AuditWriter audit, SiteOptions site, ITenantContext tenant, PosAccess access, PosPhotos photos, PosAiPhotos aiPhotos, IDataProtectionProvider protection)
    {
        _db = db;
        _audit = audit;
        _site = site;
        _tenant = tenant;
        _access = access;
        _photos = photos;
        _aiPhotos = aiPhotos;
        _protection = protection;
    }

    public async Task<IActionResult> Index(int? sua, string? ban, CancellationToken ct)
    {
        if (!await _access.CanManageAsync(ct)) return Forbid();
        var vm = await BuildAsync(ct);
        if (sua != null && vm.Items.FirstOrDefault(p => p.Id == sua) is { } p)
            vm.Form = new PosProductForm
            {
                Id = p.Id, Ten = p.Ten, Nhom = p.Nhom, Gia = p.Gia, Ban = PosProductForm.BanOf(p), ThuTu = p.ThuTu,
                MoTa = p.MoTa, NoiBat = p.NoiBat, AnhUrl = PosPhotoRules.UrlOf(p),
                GiaVon = Vnd(p.GiaVon), TheoDoiKho = p.TheoDoiKho, MucSapHet = p.MucSapHet, ThueSuat = p.ThueSuat,
            };
        else vm.Form.Ban = ban ?? (vm.LaChuTram ? "" : vm.Shops.Select(s => "q" + s.Id).FirstOrDefault());
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxBody), RequestFormLimits(MultipartBodyLengthLimit = MaxBody)]
    public async Task<IActionResult> Luu([Bind(Prefix = "Form")] PosProductForm form, IFormFile? anh, CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        if (managed is { Count: 0 }) return Forbid();

        form.Gia = PosRules.ParseVnd(form.GiaNhap) ?? 0;
        if (form.Gia < 1000 || form.Gia > 10_000_000)
            ModelState.AddModelError("Form.GiaNhap", "Giá phải từ 1.000 đ đến 10.000.000 đ — VD: 25000 hoặc 25.000.");

        var giaVon = PosRules.ParseVnd(form.GiaVon);
        if (!string.IsNullOrWhiteSpace(form.GiaVon) && giaVon is null or < 0 or > 10_000_000)
            ModelState.AddModelError("Form.GiaVon", "Giá vốn chưa đúng — VD: 12000 hoặc 12.000. Chưa biết thì để trống.");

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
        form.AnhUrl = p == null ? null : PosPhotoRules.UrlOf(p);
        if (!ModelState.IsValid) return await FormErrorAsync(form, ct);

        var isNew = p == null;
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
        p.MoTa = PosPhotoRules.CleanMoTa(form.MoTa);
        p.NoiBat = form.NoiBat;
        (p.GiaVon, p.TheoDoiKho, p.MucSapHet) = (giaVon, form.TheoDoiKho, form.MucSapHet);
        p.ThueSuat = form.ThueSuat is int thue && PosEInvoiceRules.ThueSuat.Contains(thue) ? thue : null;

        var hasPhoto = anh is { Length: > 0 };
        if (hasPhoto || form.XoaAnh) p.AnhAi = hasPhoto && form.AnhAi;
        _audit.Add(isNew ? "Thêm món bán" : "Sửa món bán", $"{p.Ten} – {PosRules.Money(p.Gia)}" + (shopId != null ? $" (quán #{shopId})" : "")
            + (hasPhoto ? " · đổi ảnh" : form.XoaAnh && p.AnhTep != null ? " · bỏ ảnh" : ""));
        await using (var stream = hasPhoto ? anh!.OpenReadStream() : null)
        {
            var r = await _photos.SaveAsync(p, stream == null ? null : new PhotoUpload(stream, anh!.Length, anh.FileName), form.XoaAnh, ct);
            if (!r.Ok)
            {
                // Ảnh lỗi: chưa lưu gì — bỏ thay đổi đang theo dõi rồi hiện lại form (khách chọn lại ảnh).
                _db.ChangeTracker.Clear();
                ModelState.AddModelError("anh", r.Error + " Món chưa được lưu — chọn lại ảnh hoặc lưu không kèm ảnh.");
                return await FormErrorAsync(form, ct);
            }
        }
        TempData["Success"] = $"Đã lưu món \"{p.Ten}\".";
        return RedirectToAction(nameof(Index), new { ban = form.Ban });
    }

    /// <summary>Đổi ảnh nhanh ngay trên danh sách món (bấm ô ảnh → chọn / chụp → tự gửi).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxBody), RequestFormLimits(MultipartBodyLengthLimit = MaxBody)]
    public async Task<IActionResult> Anh(int id, IFormFile? anh, bool xoa, CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        var p = await _db.PosProducts.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p == null || !CanEdit(p, managed)) return NotFound();
        if (anh is not { Length: > 0 } && !xoa)
        {
            TempData["Error"] = "Bạn chưa chọn ảnh.";
            return Redirect(Url.Action(nameof(Index)) + "#mon-" + id);
        }
        p.AnhAi = false;
        _audit.Add(xoa && anh == null ? "Bỏ ảnh món" : "Đổi ảnh món", p.Ten);
        await using var stream = anh is { Length: > 0 } ? anh.OpenReadStream() : null;
        var r = await _photos.SaveAsync(p, stream == null ? null : new PhotoUpload(stream, anh!.Length, anh.FileName), xoa, ct);
        if (r.Ok) TempData["Success"] = stream == null ? $"Đã bỏ ảnh món \"{p.Ten}\"." : $"Đã cập nhật ảnh món \"{p.Ten}\".";
        else TempData["Error"] = r.Error;
        return Redirect(Url.Action(nameof(Index)) + "#mon-" + id);
    }

    /// <summary>AI vẽ ảnh món theo tên + mô tả, gắn logo quán → trả ảnh để xem trước. Chưa lưu gì vào thực đơn.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoAnh(string? ten, string? nhom, string? moTa, string? ban, bool logo, CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        if (managed is { Count: 0 }) return Forbid();
        var place = await ResolveBanAsync(ban, managed, ct);
        if (place.Error != null) return Json(new { ok = false, error = place.Error });

        string? tep = null;
        if (logo)
        {
            var shop = place.ShopId is int q ? await _db.PosShops.AsNoTracking().FirstAsync(s => s.Id == q, ct) : null;
            tep = PosShopRules.LogoTepOf(shop, await PosService.SettingAsync(_db, _tenant.TenantId ?? 0, ct));
        }
        var r = await _aiPhotos.CreateAsync(ten, nhom, moTa, tep, ct);
        if (!r.Ok) return Json(new { ok = false, error = r.Error });
        return Json(new { ok = true, anh = Convert.ToBase64String(r.Value!.Jpeg), coLogo = tep != null, conLai = r.Value.ConLai });
    }

    private async Task<IActionResult> FormErrorAsync(PosProductForm form, CancellationToken ct)
    {
        var vm = await BuildAsync(ct);
        vm.Form = form;
        return View("Index", vm);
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

    // ───────────────────────── Size, topping ─────────────────────────

    public async Task<IActionResult> TuyChon(int? quan, int? sua, string? mau, CancellationToken ct)
    {
        var noi = await _access.PlacesAsync(ct);
        if (noi.Count == 0) return Forbid();
        if (noi.All(n => n.Quan != quan)) quan = noi[0].Quan;
        var g = sua == null ? PosOptionRules.Template(mau)
            : await _db.PosOptionGroups.AsNoTracking().Include(x => x.Options).Include(x => x.Products).FirstOrDefaultAsync(x => x.Id == sua && x.ShopId == quan, ct);
        return await OptionScreenAsync(quan, noi, g == null ? new() : new PosOptionGroupForm
        {
            Id = g.Id == 0 ? null : g.Id, Ten = g.Ten, ChonNhieu = g.ChonNhieu, BatBuoc = g.BatBuoc, ThuTu = g.ThuTu, MonIds = g.Products.Select(x => x.ProductId).ToList(),
            LuaChon = g.Options.OrderBy(o => o.ThuTu).Select(o => new PosOptionInput { Id = o.Id == 0 ? null : o.Id, Ten = o.Ten, Gia = o.GiaThem > 0 ? Vnd(o.GiaThem) : null, Von = o.GiaVon > 0 ? Vnd(o.GiaVon) : null }).ToList(),
        }, ct);
    }

    private async Task<IActionResult> OptionScreenAsync(int? quan, List<PosPlace> noi, PosOptionGroupForm form, CancellationToken ct) => View(nameof(TuyChon), new PosOptionsViewModel
    {
        Quan = quan, NoiBan = noi, Form = form,
        Nhom = await _db.PosOptionGroups.AsNoTracking().Include(x => x.Options).Include(x => x.Products).Where(x => x.ShopId == quan).OrderBy(x => x.ThuTu).ThenBy(x => x.Id).ToListAsync(ct),
        Mon = await _db.PosProducts.AsNoTracking().Where(p => p.ShopId == quan && p.DangBan).OrderBy(p => p.ThuTu).ThenBy(p => p.Ten).ToListAsync(ct),
    });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> LuuNhom(PosOptionGroupForm f, CancellationToken ct)
    {
        var noi = await _access.PlacesAsync(ct);
        if (noi.All(n => n.Quan != f.Quan)) return Forbid();
        var g = f.Id is int id
            ? await _db.PosOptionGroups.Include(x => x.Options).Include(x => x.Products).FirstOrDefaultAsync(x => x.Id == id && x.ShopId == f.Quan, ct)
            : new PosOptionGroup { ShopId = f.Quan };
        if (g == null) return NotFound();

        string? loi = PosTableRules.Clean(f.Ten, PosOptionRules.MaxTen) == null ? "Nhập tên nhóm." : null;
        var dong = f.LuaChon.Select(x => (x.Id, Ten: PosTableRules.Clean(x.Ten, PosOptionRules.MaxTen), Gia: string.IsNullOrWhiteSpace(x.Gia) ? 0 : PosRules.ParseVnd(x.Gia) ?? -1,
                Von: string.IsNullOrWhiteSpace(x.Von) ? 0 : PosRules.ParseVnd(x.Von) ?? -1))
            .Where(x => x.Ten != null).Take(PosOptionRules.MaxLuaChon).ToList();
        if (dong.Count == 0) loi ??= "Nhập ít nhất một lựa chọn.";
        if (dong.FirstOrDefault(x => x.Gia is < 0 or > PosOptionRules.MaxGiaThem) is { Ten: not null } sai) loi ??= $"Tiền thêm của {sai.Ten} chưa đúng, VD: 5.000.";
        if (dong.FirstOrDefault(x => x.Von is < 0 or > PosOptionRules.MaxGiaThem) is { Ten: not null } saiVon) loi ??= $"Tiền vốn thêm của {saiVon.Ten} chưa đúng, VD: 2.000.";
        if (dong.GroupBy(x => x.Ten!.ToLowerInvariant()).FirstOrDefault(x => x.Count() > 1) is { } trung) loi ??= $"Có hai dòng cùng tên {trung.First().Ten}.";
        if (loi != null)
        {
            TempData["Error"] = loi;
            return await OptionScreenAsync(f.Quan, noi, f, ct);
        }

        g.Ten = PosTableRules.Clean(f.Ten, PosOptionRules.MaxTen)!;
        (g.ChonNhieu, g.BatBuoc, g.ThuTu) = (f.ChonNhieu, f.BatBuoc, f.ThuTu);
        g.Options.RemoveAll(o => dong.All(x => x.Id != o.Id));
        for (var i = 0; i < dong.Count; i++)
        {
            var o = dong[i].Id is int oid ? g.Options.FirstOrDefault(x => x.Id == oid) : null;
            if (o == null) g.Options.Add(o = new PosOption());
            (o.Ten, o.GiaThem, o.GiaVon, o.ThuTu) = (dong[i].Ten!, dong[i].Gia, dong[i].Von, i);
        }
        var mon = await _db.PosProducts.Where(p => p.ShopId == f.Quan && f.MonIds.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct);
        // Món đang ngưng bán không hiện ở form nên giữ nguyên liên kết của chúng.
        var ngung = await _db.PosProducts.Where(p => p.ShopId == f.Quan && !p.DangBan).Select(p => p.Id).ToListAsync(ct);
        g.Products.RemoveAll(x => !mon.Contains(x.ProductId) && !ngung.Contains(x.ProductId));
        g.Products.AddRange(mon.Where(m => g.Products.All(x => x.ProductId != m)).Select(m => new PosProductOption { ProductId = m }));
        if (f.Id == null) _db.PosOptionGroups.Add(g);
        _audit.Add(f.Id == null ? "Thêm nhóm lựa chọn món" : "Sửa nhóm lựa chọn món", $"{g.Ten}: {string.Join(", ", dong.Select(x => x.Ten))} – {mon.Count} món");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã lưu nhóm {g.Ten}." + (mon.Count == 0 ? " Nhóm chưa hiện với khách vì chưa có món nào dùng." : "");
        return RedirectToAction(nameof(TuyChon), new { quan = f.Quan });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> XoaNhom(int id, CancellationToken ct)
    {
        var g = await _db.PosOptionGroups.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (g == null) return NotFound();
        if (!await _access.CanConfigureAsync(g.ShopId, ct)) return Forbid();
        _db.PosOptionGroups.Remove(g);
        _audit.Add("Xóa nhóm lựa chọn món", g.Ten);
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã xóa nhóm {g.Ten}.";
        return RedirectToAction(nameof(TuyChon), new { quan = g.ShopId });
    }

    // ───────────────────────── Nhập thực đơn từ Excel ─────────────────────────

    /// <summary>Tải file Excel mẫu.</summary>
    public async Task<IActionResult> MauExcel(CancellationToken ct)
    {
        if (!await _access.CanManageAsync(ct)) return Forbid();
        return File(PosImport.Template(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "mau-thuc-don.xlsx");
    }

    /// <summary>Bước 1: đọc file → trang xem trước (chưa lưu gì).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(PosImport.MaxFileBytes + 64 * 1024), RequestFormLimits(MultipartBodyLengthLimit = PosImport.MaxFileBytes + 64 * 1024)]
    public async Task<IActionResult> NhapExcel(IFormFile? file, string? ban, bool capNhat, CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        if (managed is { Count: 0 }) return Forbid();
        var place = await ResolveBanAsync(ban, managed, ct);
        if (place.Error != null) return ImportError(place.Error, ban);
        if (file is not { Length: > 0 }) return ImportError("Bạn chưa chọn file Excel.", ban);
        if (file.Length > PosImport.MaxFileBytes) return ImportError("File lớn quá 5 MB — hãy bỏ bớt ảnh / trang thừa trong file.", ban);

        PosImportResult parsed;
        await using (var s = file.OpenReadStream()) parsed = PosImport.Parse(s);
        if (parsed.FatalError != null) return ImportError(parsed.FatalError, ban);

        var vm = new PosImportViewModel
        {
            Ban = ban ?? "", CapNhat = capNhat, TenFile = Path.GetFileName(file.FileName),
            NoiBan = await PlaceNameAsync(place, ct),
            Plan = PosImport.Plan(parsed.Rows, await ExistingAsync(place, ct), capNhat),
        };
        var ghi = vm.Plan.Where(p => p.Action is PosImportAction.Them or PosImportAction.CapNhat).Select(p => p.Row).ToList();
        vm.Data = ghi.Count == 0 ? "" : Protector().Protect(JsonSerializer.Serialize(ghi), TimeSpan.FromMinutes(30));
        return View("NhapExcel", vm);
    }

    /// <summary>Bước 2: người dùng bấm "Nhập" trên trang xem trước — lập lại kế hoạch với dữ liệu MỚI NHẤT rồi lưu.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> NhapExcelLuu(string? ban, bool capNhat, string? data, CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        if (managed is { Count: 0 }) return Forbid();
        var place = await ResolveBanAsync(ban, managed, ct);
        if (place.Error != null) return ImportError(place.Error, ban);

        List<PosImportRow>? rows = null;
        try { rows = JsonSerializer.Deserialize<List<PosImportRow>>(Protector().Unprotect(data ?? "")); }
        catch (Exception) { /* hết hạn / bị sửa */ }
        if (rows is not { Count: > 0 }) return ImportError("Phiên nhập đã hết hạn (quá 30 phút). Hãy chọn lại file.", ban);

        var existing = await _db.PosProducts.Where(p => p.ShopId == place.ShopId && p.StationId == place.StationId).ToListAsync(ct);
        var plan = PosImport.Plan(rows, existing, capNhat);
        int them = 0, sua = 0;
        foreach (var x in plan)
        {
            if (x.Action == PosImportAction.Them)
            {
                var p = new PosProduct { ShopId = place.ShopId, StationId = place.StationId };
                PosImport.Apply(x.Row, p, isNew: true);
                _db.PosProducts.Add(p);
                them++;
            }
            else if (x.Action == PosImportAction.CapNhat && existing.FirstOrDefault(p => p.Id == x.ProductId) is { } p)
            {
                PosImport.Apply(x.Row, p, isNew: false);
                sua++;
            }
        }
        if (them + sua == 0) return ImportError("Không có món nào để nhập.", ban);
        _audit.Add("Nhập thực đơn từ Excel", $"{await PlaceNameAsync(place, ct)}: thêm {them}, cập nhật {sua} món");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã nhập thực đơn: thêm {them} món" + (sua > 0 ? $", cập nhật {sua} món" : "") + ". Bấm vào ô ảnh để thêm ảnh món.";
        return RedirectToAction(nameof(Index), new { ban });
    }

    private record BanPlace(int? ShopId, int? StationId, string? Error);

    /// <summary>Nơi bán: "q{id}" quán (phải được quản lý) · "t{id}" quầy chủ trạm ở 1 trạm · "" mọi trạm (2 loại sau chỉ chủ đầu tư).</summary>
    private async Task<BanPlace> ResolveBanAsync(string? ban, HashSet<int>? managed, CancellationToken ct)
    {
        ban = ban?.Trim() ?? "";
        if (ban.StartsWith('q') && int.TryParse(ban[1..], out var q))
        {
            var shop = await _db.PosShops.AsNoTracking().FirstOrDefaultAsync(s => s.Id == q, ct);
            return shop == null || (managed != null && !managed.Contains(q))
                ? new(null, null, "Quán không hợp lệ.") : new(shop.Id, shop.StationId, null);
        }
        if (managed != null) return new(null, null, "Chọn quán của bạn.");
        if (ban.StartsWith('t') && int.TryParse(ban[1..], out var t))
            return await _db.Stations.AnyAsync(s => s.Id == t, ct) ? new(null, t, null) : new(null, null, "Trạm không hợp lệ.");
        return new(null, null, null);
    }

    private async Task<string> PlaceNameAsync(BanPlace place, CancellationToken ct)
    {
        if (place.ShopId is int q)
            return await _db.PosShops.AsNoTracking().Where(s => s.Id == q).Select(s => s.Ten + " · " + s.Station!.TenTram).FirstAsync(ct);
        if (place.StationId is int t)
            return "Quầy chủ trạm · " + await _db.Stations.AsNoTracking().Where(s => s.Id == t).Select(s => s.TenTram).FirstAsync(ct);
        return "Quầy chủ trạm · mọi trạm";
    }

    private Task<List<PosProduct>> ExistingAsync(BanPlace place, CancellationToken ct) =>
        _db.PosProducts.AsNoTracking().Where(p => p.ShopId == place.ShopId && p.StationId == place.StationId).ToListAsync(ct);

    private IActionResult ImportError(string error, string? ban)
    {
        TempData["Error"] = error;
        return Redirect(Url.Action(nameof(Index), new { ban }) + "#nhap-excel");
    }

    private ITimeLimitedDataProtector Protector() =>
        _protection.CreateProtector("TramHub.Pos.NhapThucDon").ToTimeLimitedDataProtector();

    private static string? Vnd(decimal? v) => v is decimal x ? ((long)x).ToString("N0", System.Globalization.CultureInfo.InvariantCulture).Replace(",", ".") : null;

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
            CoAiTaoAnh = await _aiPhotos.AvailableAsync(ct),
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
