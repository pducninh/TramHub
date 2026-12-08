using EVStation.Core.Shared;
using EVStation.Core.Shared.Directory;
using EVStation.Core.Shared.Text;
using EVStation.Infrastructure.Data;
using EVStation.Web.Infrastructure;
using EVStation.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Web.Areas.Manage.Controllers;

[Area("Manage"), Authorize(Policy = Policies.NhanVienTram)]
public class TramController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly AuditWriter _audit;

    public TramController(AppDbContext db, StationScope scope, AuditWriter audit)
    {
        _db = db;
        _scope = scope;
        _audit = audit;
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

        var items = stations.Select(s => new StationListItem
        {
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
        if (!ModelState.IsValid) return View("Form", vm);

        var st = new Station();
        Apply(st, vm);
        _db.Stations.Add(st);
        _audit.Add("Thêm trạm", $"{st.MaTram} – {st.TenTram}");
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Đã thêm trạm {st.TenTram}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> Edit(int id)
    {
        var s = await _db.Stations.FindAsync(id);
        if (s == null) return NotFound();
        return View("Form", new StationFormViewModel
        {
            Id = s.Id, MaTram = s.MaTram, TenTram = s.TenTram, DiaChi = s.DiaChi,
            TenNhanDien = s.TenNhanDien, DonGiaKwh = s.DonGiaKwh, DangHoatDong = s.DangHoatDong,
            HienThiCongKhai = s.HienThiCongKhai, TinhThanh = s.TinhThanh, ViTri = s.ViTri?.ToString(),
            GioMoCua = s.GioMoCua, SoDienThoai = s.SoDienThoai, MoTa = s.MoTa,
            SoCongSac = s.SoCongSac, CongSuatToiDaKw = s.CongSuatToiDaKw,
            TienIch = StationAmenities.All.Select(a => a.Value).Where(a => s.TienIch.HasFlag(a)).ToList(),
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
        if (!ModelState.IsValid) return View("Form", vm);

        Apply(s, vm);
        _audit.Add("Sửa trạm", $"{s.MaTram} – {s.TenTram}");
        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu thông tin trạm.";
        return RedirectToAction(nameof(Index));
    }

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
        s.MoTa = Clean(vm.MoTa);
        s.SoCongSac = vm.SoCongSac;
        s.CongSuatToiDaKw = vm.CongSuatToiDaKw;
        s.TienIch = StationAmenities.Combine(vm.TienIch);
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
        if (vm.HienThiCongKhai && vm.DangHoatDong && string.IsNullOrWhiteSpace(vm.ViTri) && string.IsNullOrWhiteSpace(vm.TinhThanh))
            ModelState.AddModelError(nameof(vm.TinhThanh), "Trạm hiện công khai cần ít nhất tỉnh/thành để khách tìm thấy.");
    }
}
