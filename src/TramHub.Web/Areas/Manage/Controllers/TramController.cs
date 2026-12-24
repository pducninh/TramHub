using TramHub.Core.Shared;
using TramHub.Core.Shared.Discovery;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Media;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Infrastructure.Shared.Media;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Manage.Controllers;

[Area("Manage"), Authorize(Policy = Policies.NhanVienTram)]
public class TramController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly AuditWriter _audit;
    private readonly StationPhotoService _photos;

    public TramController(AppDbContext db, StationScope scope, AuditWriter audit, StationPhotoService photos)
    {
        _db = db;
        _scope = scope;
        _audit = audit;
        _photos = photos;
    }

    public async Task<IActionResult> Index()
    {
        var stations = await _scope.StationsAsync();
        var ids = stations.Select(s => s.Id).ToList();
        var stats = await _db.ChargingSessions.AsNoTracking()
            .Where(s => ids.Contains(s.StationId))
            .GroupBy(s => s.StationId)
            .Select(g => new { g.Key, SoPhien = g.Count(), Kwh = g.Sum(x => x.Kwh), Cuoi = g.Max(x => x.BatDau) })
            .ToDictionaryAsync(x => x.Key);
        var models = (await _db.Chargers.AsNoTracking().Where(c => ids.Contains(c.StationId)).ToListAsync())
            .GroupBy(c => c.StationId).ToDictionary(g => g.Key, g => g.Select(c => c.Model).OrderBy(m => m).ToList());

        var photos = (await _db.StationPhotos.AsNoTracking().Where(p => ids.Contains(p.StationId)).ToListAsync())
            .GroupBy(p => p.StationId).ToDictionary(g => g.Key, g => g.ToList());

        var items = stations.Select(s => new StationListItem
        {
            SoAnh = photos.GetValueOrDefault(s.Id)?.Count ?? 0,
            AnhBia = photos.TryGetValue(s.Id, out var ps)
                ? StationPhotoRules.Cover(ps, p => p.LaAnhBia, p => p.ThuTu) is { } c ? StationPhotoRules.Url(s.Id, c.TenTep, thumb: true) : null
                : null,
            Station = s,
            SoPhien = stats.TryGetValue(s.Id, out var st) ? st.SoPhien : 0,
            TongKwh = st?.Kwh ?? 0,
            PhienCuoi = st?.Cuoi,
            Models = models.GetValueOrDefault(s.Id) ?? new(),
        }).ToList();
        return View(items);
    }

    [HttpGet, Authorize(Policy = Policies.ChuDauTu)]
    public IActionResult Create(string? maTram = null, string? tenTram = null) =>
        View("Form", new StationFormViewModel { MaTram = maTram ?? "", TenTram = tenTram ?? "" });

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Create(StationFormViewModel vm)
    {
        var code = vm.MaTram.Trim();
        if (await _db.Stations.IgnoreQueryFilters().AnyAsync(s => s.MaTram == code))
            ModelState.AddModelError(nameof(vm.MaTram), "Mã trạm này đã được đăng ký trên hệ thống. Nếu đây là trạm của bạn, vui lòng liên hệ nhà cung cấp dịch vụ.");
        ValidatePublic(vm);
        if (vm.DangHoatDong && _db.CurrentTenantId is int tid && await PlanLimits.CanAddStationAsync(_db, tid) is { } gioiHan)
            ModelState.AddModelError(string.Empty, gioiHan);
        if (!ModelState.IsValid) return View("Form", vm);

        var st = new Station();
        Apply(st, vm);
        _db.Stations.Add(st);
        _audit.Add("Thêm trạm", $"{st.MaTram} – {st.TenTram}");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã thêm trạm {st.TenTram}. Thêm vài ảnh giới thiệu để khách dễ nhận ra trạm.";
        return Redirect(Url.Action(nameof(Edit), new { id = st.Id }) + "#anh");
    }

    [HttpGet, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Edit(int id)
    {
        var s = await _db.Stations.Include(x => x.Tenant).FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        return View("Form", new StationFormViewModel
        {
            Anh = await _photos.ListAsync(id),
            Id = s.Id, MaTram = s.MaTram, TenTram = s.TenTram, DiaChi = s.DiaChi,
            TenNhanDien = s.TenNhanDien, DonGiaKwh = s.DonGiaKwh, DangHoatDong = s.DangHoatDong,
            HienThiCongKhai = s.HienThiCongKhai, TinhThanh = s.TinhThanh, ViTri = s.ViTri?.ToString(),
            GioMoCua = s.GioMoCua, SoDienThoai = s.SoDienThoai,
            ZaloOaUrl = s.ZaloOaUrl, ZaloOaUrlChuDauTu = s.Tenant?.ZaloOaUrl,
            MoTa = s.MoTa,
            SoCongSac = s.SoCongSac, CongSuatToiDaKw = s.CongSuatToiDaKw, TongCongSuatKw = s.TongCongSuatKw,
            TienIch = StationAmenities.All.Select(a => a.Value).Where(a => s.TienIch.HasFlag(a)).ToList(),
            TenWifi = s.TenWifi, MatKhauWifi = s.MatKhauWifi,
        });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Edit(int id, StationFormViewModel vm)
    {
        var s = await _db.Stations.FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        var code = vm.MaTram.Trim();
        if (code != s.MaTram)
        {
            if (await _db.ChargingSessions.AnyAsync(x => x.StationId == id))
                ModelState.AddModelError(nameof(vm.MaTram), "Trạm đã có phiên sạc nên không đổi được mã trạm.");
            else if (await _db.Stations.IgnoreQueryFilters().AnyAsync(x => x.MaTram == code))
                ModelState.AddModelError(nameof(vm.MaTram), "Mã trạm này đã được đăng ký trên hệ thống.");
        }
        ValidatePublic(vm);
        if (!s.DangHoatDong && vm.DangHoatDong && await PlanLimits.CanAddStationAsync(_db, s.TenantId) is { } gioiHan)
            ModelState.AddModelError(string.Empty, gioiHan);
        if (!ModelState.IsValid)
        {
            vm.Anh = await _photos.ListAsync(id);
            return View("Form", vm);
        }

        Apply(s, vm);
        _audit.Add("Sửa trạm", $"{s.MaTram} – {s.TenTram}");
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu thông tin trạm.";
        return RedirectToAction(nameof(Index));
    }

    // ---------------- Ảnh giới thiệu trạm ----------------

    /// <summary>Tải ảnh (trình duyệt đã thu nhỏ trước). Gọi bằng fetch → trả JSON; form thường → quay lại trang sửa.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    [RequestSizeLimit(130 * 1024 * 1024), RequestFormLimits(MultipartBodyLengthLimit = 130 * 1024 * 1024)]
    public async Task<IActionResult> TaiAnh(int id, List<IFormFile>? anh, CancellationToken ct)
    {
        var files = (anh ?? new()).Where(f => f.Length > 0).ToList();
        var uploads = files.Select(f => new PhotoUpload(f.OpenReadStream(), f.Length, f.FileName)).ToList();
        string message;
        bool ok;
        try
        {
            _audit.Add("Thêm ảnh trạm", $"Trạm #{id}: {files.Count} tệp");
            var r = await _photos.AddAsync(id, uploads, ct);
            ok = r.Ok;
            message = r.Ok
                ? $"Đã thêm {r.Value!.DaThem} ảnh." + (r.Value.Loi.Count > 0 ? " Chưa thêm: " + string.Join(" ", r.Value.Loi) : "")
                : r.Error!;
        }
        finally
        {
            foreach (var u in uploads) u.Content.Dispose();
        }
        if (Request.Headers.ContainsKey("X-Fetch")) return Json(new { ok, message });
        TempData[ok ? "Success" : "Error"] = message;
        return Redirect(Url.Action(nameof(Edit), new { id }) + "#anh");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> XoaAnh(int id, int photoId, CancellationToken ct)
    {
        _audit.Add("Xóa ảnh trạm", $"Trạm #{id}, ảnh #{photoId}");
        if (await _photos.DeleteAsync(photoId, ct)) TempData["Success"] = "Đã xóa ảnh.";
        else TempData["Error"] = "Không tìm thấy ảnh (có thể đã được xóa).";
        return BackToPhotos(id);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> AnhBia(int id, int photoId, CancellationToken ct)
    {
        await _photos.SetCoverAsync(photoId, ct);
        TempData["Success"] = "Đã đặt ảnh bìa.";
        return BackToPhotos(id);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> DoiThuTuAnh(int id, int photoId, int huong, CancellationToken ct)
    {
        await _photos.MoveAsync(photoId, huong, ct);
        return BackToPhotos(id);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> ChuThichAnh(int id, int photoId, string? chuThich, CancellationToken ct)
    {
        await _photos.SetCaptionAsync(photoId, chuThich, ct);
        TempData["Success"] = "Đã lưu chú thích ảnh.";
        return BackToPhotos(id);
    }

    /// <summary>Kéo thả đổi thứ tự (fetch).</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> SapXepAnh(int id, int[] ids, CancellationToken ct) =>
        Json(new { ok = await _photos.ReorderAsync(id, ids, ct) });

    private IActionResult BackToPhotos(int id) => Redirect(Url.Action(nameof(Edit), new { id }) + "#anh");

    private static void Apply(Station s, StationFormViewModel vm)
    {
        s.MaTram = vm.MaTram.Trim();
        s.TenTram = vm.TenTram.Trim();
        s.DiaChi = vm.DiaChi?.Trim();
        s.TenNhanDien = string.IsNullOrWhiteSpace(vm.TenNhanDien)
            ? null
            : string.Join('\n', vm.TenNhanDien.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
        s.DonGiaKwh = vm.DonGiaKwh;
        s.DangHoatDong = vm.DangHoatDong;

        s.HienThiCongKhai = vm.HienThiCongKhai;
        s.TinhThanh = Provinces.Normalize(vm.TinhThanh);
        GeoPoint? p = GeoPoint.TryParse(vm.ViTri, out var g) ? g : null;
        s.ViDo = p?.Lat;
        s.KinhDo = p?.Lng;
        s.GioMoCua = Clean(vm.GioMoCua);
        s.SoDienThoai = TextNormalizer.Phone(vm.SoDienThoai) ?? Clean(vm.SoDienThoai);
        s.ZaloOaUrl = TextNormalizer.ZaloOaUrl(vm.ZaloOaUrl);
        s.MoTa = Clean(vm.MoTa);
        s.SoCongSac = vm.SoCongSac;
        s.CongSuatToiDaKw = vm.CongSuatToiDaKw;
        s.TongCongSuatKw = vm.TongCongSuatKw;
        s.TienIch = StationAmenities.Combine(vm.TienIch);
        s.TenWifi = Clean(vm.TenWifi);
        s.MatKhauWifi = s.TenWifi == null || string.IsNullOrEmpty(vm.MatKhauWifi) ? null : vm.MatKhauWifi;
        if (s.TenWifi != null) s.TienIch |= StationAmenity.Wifi;
    }

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    /// <summary>Thông tin hiện trên trang tìm trạm công khai.</summary>
    private void ValidatePublic(StationFormViewModel vm)
    {
        if (!string.IsNullOrWhiteSpace(vm.TinhThanh) && Provinces.Normalize(vm.TinhThanh) == null)
            ModelState.AddModelError(nameof(vm.TinhThanh), "Vui lòng chọn tỉnh/thành trong danh sách.");
        if (!string.IsNullOrWhiteSpace(vm.ViTri) && !GeoPoint.TryParse(vm.ViTri, out _))
            ModelState.AddModelError(nameof(vm.ViTri), vm.ViTri.Contains("goo.gl", StringComparison.OrdinalIgnoreCase)
                ? "Link rút gọn chưa có tọa độ. Hãy mở link trên trình duyệt rồi chép link đầy đủ, hoặc bấm chọn trên bản đồ."
                : "Không đọc được vị trí. Nhập dạng \"10.7769, 106.7009\", dán link Google Maps hoặc bấm chọn trên bản đồ.");
        if (!string.IsNullOrWhiteSpace(vm.ZaloOaUrl) && TextNormalizer.ZaloOaUrl(vm.ZaloOaUrl) == null)
            ModelState.AddModelError(nameof(vm.ZaloOaUrl), "Vui lòng nhập OA ID (chỉ gồm chữ số) hoặc link Zalo hợp lệ (VD: https://zalo.me/...).");
        if (StationWifi.Validate(vm.TenWifi, vm.MatKhauWifi) is { } wifiLoi)
            ModelState.AddModelError(wifiLoi.Contains("Mật khẩu") ? nameof(vm.MatKhauWifi) : nameof(vm.TenWifi), wifiLoi);
        if (vm.HienThiCongKhai && vm.DangHoatDong && string.IsNullOrWhiteSpace(vm.ViTri) && string.IsNullOrWhiteSpace(vm.TinhThanh))
            ModelState.AddModelError(nameof(vm.TinhThanh), "Trạm hiện công khai cần ít nhất tỉnh/thành để khách tìm thấy.");
    }
}
