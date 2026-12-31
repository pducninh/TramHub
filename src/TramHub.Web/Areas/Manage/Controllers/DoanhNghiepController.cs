using TramHub.Core.Shared.Billing;
using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Fleet;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared.Fleet;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>
/// Khách doanh nghiệp (đội xe dịch vụ): chủ trạm nạp biển số xe + SĐT tài xế để thống kê lượt sạc theo doanh nghiệp,
/// gợi ý xe sạc nhiều chưa thuộc doanh nghiệp nào, xuất báo cáo tháng (không có SĐT) gửi doanh nghiệp,
/// và thưởng điểm (hệ số) cho tài xế — CHỈ theo SĐT do chủ trạm nhập.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu), RequireModule(SourceModule.Loyalty), RequireFeature(PlanFeature.DoanhNghiep)]
public class DoanhNghiepController : Controller
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly AuditWriter _audit;
    private readonly ITenantContext _tenant;

    public DoanhNghiepController(AppDbContext db, StationScope scope, AuditWriter audit, ITenantContext tenant)
    {
        _db = db;
        _scope = scope;
        _audit = audit;
        _tenant = tenant;
    }

    // ---------------- Danh sách + số liệu tháng ----------------

    public async Task<IActionResult> Index(string? thang, CancellationToken ct)
    {
        var (from, to) = Month(thang);
        var allowed = await _scope.AllowedStationIdsAsync();
        var (companies, index) = await FleetLookup.LoadAsync(_db, ct);
        var claims = await LoyaltyInsightQueries.ClaimRowsAsync(_db, from, to, allowed, ct);
        var (phien, kwh, tien) = await StationTotalsAsync(from, to, allowed, ct);
        var plates = companies.SelectMany(c => c.Vehicles.Select(v => v.BienSo)).ToList();
        var lastSeen = await LoyaltyInsightQueries.LastSeenByPlateAsync(_db, plates, allowed, ct);

        var report = FleetStats.Build(from, to, Infos(companies), index, claims, phien, kwh, tien, lastSeen);
        return View(new FleetIndexViewModel { Thang = from, Report = report, DoanhNghiep = companies });
    }

    // ---------------- Thêm / sửa ----------------

    [HttpGet]
    public IActionResult Tao() => View("Form", new FleetFormViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Tao(FleetFormViewModel vm, CancellationToken ct)
    {
        Validate(vm);
        if (!ModelState.IsValid) return View("Form", vm);
        if (await _db.FleetCompanies.AnyAsync(c => c.Ten == vm.Ten.Trim(), ct))
        {
            ModelState.AddModelError(nameof(vm.Ten), "Đã có doanh nghiệp tên này.");
            return View("Form", vm);
        }
        var c = new FleetCompany { NgayTao = DateTime.Now };
        Apply(c, vm);
        _db.FleetCompanies.Add(c);
        _audit.Add("Thêm khách doanh nghiệp", $"{c.Ten} – hệ số điểm ×{c.HeSoDiem.ToString("0.##", Vi)}{(c.ChoGuiAnhTru ? ", nhận ảnh màn hình trụ" : "")}");
        await _db.SaveChangesAsync(ct);

        if (!string.IsNullOrWhiteSpace(vm.DanhSach))
        {
            var messages = await MergePasteAsync(c, vm.DanhSach, ct);
            TempData["KetQuaDan"] = string.Join('\n', messages);
        }
        TempData["Success"] = $"Đã thêm doanh nghiệp {c.Ten}.";
        return RedirectToAction(nameof(ChiTiet), new { id = c.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Sua(int id, CancellationToken ct)
    {
        var c = await _db.FleetCompanies.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c == null) return NotFound();
        return View("Form", new FleetFormViewModel
        {
            Id = c.Id, Ten = c.Ten, MaSoThue = c.MaSoThue, NguoiLienHe = c.NguoiLienHe, SoDienThoai = c.SoDienThoai,
            Email = c.Email, NgayKy = c.NgayKy, HeSoDiem = c.HeSoDiem, GhiChu = c.GhiChu, DangHoatDong = c.DangHoatDong,
            ChoGuiAnhTru = c.ChoGuiAnhTru,
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Sua(int id, FleetFormViewModel vm, CancellationToken ct)
    {
        var c = await _db.FleetCompanies.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c == null) return NotFound();
        vm.Id = id;
        Validate(vm);
        if (!ModelState.IsValid) return View("Form", vm);
        if (await _db.FleetCompanies.AnyAsync(x => x.Id != id && x.Ten == vm.Ten.Trim(), ct))
        {
            ModelState.AddModelError(nameof(vm.Ten), "Đã có doanh nghiệp khác tên này.");
            return View("Form", vm);
        }
        var heSoCu = c.HeSoDiem;
        var anhTruCu = c.ChoGuiAnhTru;
        Apply(c, vm);
        if (anhTruCu != c.ChoGuiAnhTru)
            _audit.Add("Sửa khách doanh nghiệp", $"{c.Ten} – {(c.ChoGuiAnhTru ? "bật" : "tắt")} tích điểm bằng ảnh màn hình trụ");
        _audit.Add("Sửa khách doanh nghiệp", heSoCu == c.HeSoDiem
            ? c.Ten
            : $"{c.Ten} – hệ số điểm ×{heSoCu.ToString("0.##", Vi)} → ×{c.HeSoDiem.ToString("0.##", Vi)}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã lưu {c.Ten}.";
        return RedirectToAction(nameof(ChiTiet), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Xoa(int id, CancellationToken ct)
    {
        var c = await _db.FleetCompanies.Include(x => x.Vehicles).Include(x => x.Drivers).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c == null) return NotFound();
        _db.FleetCompanies.Remove(c);
        _audit.Add("Xóa khách doanh nghiệp", $"{c.Ten} – {c.Vehicles.Count} xe, {c.Drivers.Count} tài xế");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã xóa {c.Ten}. Lịch sử sạc của các xe vẫn giữ nguyên.";
        return RedirectToAction(nameof(Index));
    }

    // ---------------- Chi tiết một doanh nghiệp ----------------

    public async Task<IActionResult> ChiTiet(int id, string? thang, CancellationToken ct)
    {
        var (companies, _) = await FleetLookup.LoadAsync(_db, ct);
        var c = companies.FirstOrDefault(x => x.Id == id);
        if (c == null) return NotFound();
        var (from, to) = Month(thang);
        var allowed = await _scope.AllowedStationIdsAsync();
        var rows = await CompanyRowsAsync(companies, c, from, to, allowed, ct);
        var plates = c.Vehicles.Select(v => v.BienSo).ToList();
        var lastSeen = await LoyaltyInsightQueries.LastSeenByPlateAsync(_db, plates, allowed, ct);

        var theoXe = rows.GroupBy(r => r.BienSo)
            .Select(g => new FleetVehicleMonthRow(
                c.Vehicles.FirstOrDefault(v => v.BienSo == g.Key)?.Id, g.Key, g.Count(), g.Sum(r => r.Kwh), g.Sum(r => r.TongTien),
                g.Max(r => r.Ngay), null))
            .ToList();
        foreach (var v in c.Vehicles.Where(v => theoXe.All(x => x.BienSo != v.BienSo)))
        {
            DateTime? last = lastSeen.TryGetValue(v.BienSo, out var d) ? d : null;
            theoXe.Add(new FleetVehicleMonthRow(v.Id, v.BienSo, 0, 0, 0, last, last == null ? null : (int)(DateTime.Today - last.Value).TotalDays));
        }
        theoXe = theoXe.OrderByDescending(x => x.Phien).ThenByDescending(x => x.Kwh).ThenBy(x => x.LanCuoi == null).ThenByDescending(x => x.LanCuoi).ToList();

        var phones = c.Drivers.Select(d => d.SoDienThoai).ToList();
        var verified = _db.PointClaims.AsNoTracking().Where(p => p.TrangThai == ClaimStatus.DaXacNhan && p.SessionId != null);
        if (allowed != null) verified = verified.Where(p => allowed.Contains(p.StationId));
        var lanCuoiTaiXe = phones.Count == 0
            ? new Dictionary<string, DateTime>()
            : (await verified.Where(p => phones.Contains(p.Customer!.SoDienThoai))
                .GroupBy(p => p.Customer!.SoDienThoai)
                .Select(g => new { g.Key, Last = g.Max(p => p.Session!.KetThuc ?? p.Session.Dung ?? p.Session.BatDau) })
                .ToListAsync(ct))
              .ToDictionary(x => x.Key, x => x.Last.Date);

        var vm = new FleetDetailViewModel
        {
            Company = c,
            Thang = from,
            Phien = rows.Count,
            Kwh = rows.Sum(r => r.Kwh),
            TongTien = rows.Sum(r => r.TongTien),
            XeHoatDong = rows.Select(r => r.BienSo ?? $"kh:{r.CustomerId}").Distinct().Count(),
            GioHaySac = FleetStats.PeakHours(rows.Select(r => r.BatDau.Hour)),
            TheoXe = theoXe,
            LanCuoiTaiXe = lanCuoiTaiXe,
            KetQuaDan = (TempData["KetQuaDan"] as string)?.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList() ?? new(),
        };
        return View(vm);
    }

    /// <summary>Dán danh sách biển số / SĐT tài xế (từ Excel, Zalo…): mỗi dòng một xe hoặc một tài xế.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ThemDanhSach(int id, string? danhSach, CancellationToken ct)
    {
        var c = await _db.FleetCompanies.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c == null) return NotFound();
        if (string.IsNullOrWhiteSpace(danhSach))
        {
            TempData["Error"] = "Bạn chưa dán biển số hay SĐT nào.";
            return Redirect(Url.Action(nameof(ChiTiet), new { id })! + "#xe");
        }
        var messages = await MergePasteAsync(c, danhSach, ct);
        TempData["KetQuaDan"] = string.Join('\n', messages);
        return Redirect(Url.Action(nameof(ChiTiet), new { id })! + "#xe");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> XoaXe(int id, int vehicleId, CancellationToken ct)
    {
        var v = await _db.FleetVehicles.FirstOrDefaultAsync(x => x.Id == vehicleId && x.FleetCompanyId == id, ct);
        if (v == null) return NotFound();
        _db.FleetVehicles.Remove(v);
        _audit.Add("Bỏ xe khỏi doanh nghiệp", VehiclePlate.Format(v.BienSo));
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã bỏ xe {VehiclePlate.Format(v.BienSo)}.";
        return Redirect(Url.Action(nameof(ChiTiet), new { id })! + "#xe");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> XoaTaiXe(int id, int driverId, CancellationToken ct)
    {
        var d = await _db.FleetDrivers.FirstOrDefaultAsync(x => x.Id == driverId && x.FleetCompanyId == id, ct);
        if (d == null) return NotFound();
        _db.FleetDrivers.Remove(d);
        _audit.Add("Bỏ tài xế khỏi doanh nghiệp", Masking.Phone(d.SoDienThoai));
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã bỏ tài xế. Từ phiếu sau, tài xế này không còn được thưởng điểm doanh nghiệp.";
        return Redirect(Url.Action(nameof(ChiTiet), new { id })! + "#taixe");
    }

    /// <summary>Thêm nhanh một xe gợi ý (sạc nhiều) vào doanh nghiệp: biển số + (tùy chọn) SĐT tài xế đã gửi phiếu.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ThemGoiY(int companyId, string? bienSo, int customerId, bool kemTaiXe, string? thang, CancellationToken ct)
    {
        var c = await _db.FleetCompanies.FirstOrDefaultAsync(x => x.Id == companyId, ct);
        if (c == null)
        {
            TempData["Error"] = "Vui lòng chọn doanh nghiệp.";
            return RedirectToAction(nameof(Index), new { thang });
        }
        var lines = new List<string>();
        if (VehiclePlate.Normalize(bienSo) is { } plate) lines.Add(plate);
        if (kemTaiXe || lines.Count == 0)
        {
            // Chỉ khách thật sự từng gửi phiếu tại chủ đầu tư này.
            var phone = await _db.PointClaims.AsNoTracking().Where(p => p.CustomerId == customerId)
                .Select(p => p.Customer!.SoDienThoai).FirstOrDefaultAsync(ct);
            if (phone != null) lines.Add(phone);
        }
        if (lines.Count == 0)
        {
            TempData["Error"] = "Không tìm thấy xe / khách này.";
            return RedirectToAction(nameof(Index), new { thang });
        }
        var messages = await MergePasteAsync(c, string.Join('\n', lines), ct);
        TempData["Success"] = string.Join(" ", messages);
        return Redirect(Url.Action(nameof(Index), new { thang })! + "#goi-y");
    }

    [HttpGet]
    public async Task<IActionResult> XuatBaoCao(int id, string? thang, CancellationToken ct)
    {
        var (companies, _) = await FleetLookup.LoadAsync(_db, ct);
        var c = companies.FirstOrDefault(x => x.Id == id);
        if (c == null) return NotFound();
        var (from, to) = Month(thang);
        var allowed = await _scope.AllowedStationIdsAsync();
        var rows = await CompanyRowsAsync(companies, c, from, to, allowed, ct);
        var stations = await _scope.StationsAsync();
        var tenChuDauTu = await _db.Tenants.AsNoTracking().Where(t => t.Id == _tenant.TenantId).Select(t => t.Ten).FirstOrDefaultAsync(ct);
        var bytes = FleetStats.ExportCompanyReport(c.Ten, tenChuDauTu, from, to, rows,
            c.Vehicles.Select(v => v.BienSo).ToList(), stations.ToDictionary(s => s.Id, s => s.TenTram));
        _audit.Add("Xuất báo cáo doanh nghiệp", $"{c.Ten} – tháng {from:MM/yyyy}");
        await _db.SaveChangesAsync(ct);
        var slug = TextNormalizer.Slug(c.Ten);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"bao-cao-sac-{(string.IsNullOrEmpty(slug) ? "doanh-nghiep" : slug)}-{from:yyyy-MM}.xlsx");
    }

    // ---------------------------------------------------------------

    private static (DateTime From, DateTime To) Month(string? thang)
    {
        var first = DateTime.TryParseExact(thang, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m)
            ? new DateTime(m.Year, m.Month, 1)
            : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        if (first > DateTime.Today) first = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        return (first, last > DateTime.Today ? DateTime.Today : last);
    }

    private static List<FleetCompanyInfo> Infos(IEnumerable<FleetCompany> companies) =>
        companies.Select(c => new FleetCompanyInfo(c.Id, c.Ten, c.HeSoDiem, c.DangHoatDong,
            c.Vehicles.Select(v => v.BienSo).ToList(), c.Drivers.Count)).ToList();

    /// <summary>Lượt sạc của MỘT doanh nghiệp (kể cả đang tạm ngưng) — biển số trước, SĐT tài xế sau.</summary>
    private async Task<List<LoyaltyClaimRow>> CompanyRowsAsync(List<FleetCompany> companies, FleetCompany c, DateTime from, DateTime to,
        IReadOnlyCollection<int>? allowed, CancellationToken ct)
    {
        // Chỉ mục gồm mọi doanh nghiệp để biển số của doanh nghiệp khác không bị tính nhầm qua SĐT tài xế.
        var index = new FleetIndex(
            companies.SelectMany(x => x.Vehicles.Select(v => (v.BienSo, x.Id))),
            companies.SelectMany(x => x.Drivers.Select(d => (d.SoDienThoai, x.Id))));
        var claims = await LoyaltyInsightQueries.ClaimRowsAsync(_db, from, to, allowed, ct);
        return claims.Where(r => index.Resolve(r.BienSo, r.SoDienThoai) == c.Id).ToList();
    }

    private async Task<(int Phien, decimal Kwh, decimal Tien)> StationTotalsAsync(DateTime from, DateTime to, IReadOnlyCollection<int>? allowed, CancellationToken ct)
    {
        var fromDate = from.Date;
        var toExclusive = to.Date.AddDays(1);
        var batDauTu = fromDate - SessionDay.LuiLocBatDau;
        var q = _db.ChargingSessions.AsNoTracking()
            .Where(s => s.BatDau >= batDauTu && s.BatDau < toExclusive)
            .Where(s => (s.KetThuc ?? s.Dung ?? s.BatDau) >= fromDate && (s.KetThuc ?? s.Dung ?? s.BatDau) < toExclusive);
        if (allowed != null) q = q.Where(s => allowed.Contains(s.StationId));
        var t = await q.GroupBy(_ => 1)
            .Select(g => new { Phien = g.Count(), Kwh = g.Sum(s => s.Kwh), Tien = g.Sum(s => (s.TongTien ?? 0m) + s.TienPhatQuaGio) })
            .FirstOrDefaultAsync(ct);
        return t == null ? (0, 0m, 0m) : (t.Phien, t.Kwh, t.Tien);
    }

    private void Validate(FleetFormViewModel vm)
    {
        if (!string.IsNullOrWhiteSpace(vm.SoDienThoai) && TextNormalizer.Phone(vm.SoDienThoai) == null)
            ModelState.AddModelError(nameof(vm.SoDienThoai), "Số điện thoại chưa đúng.");
    }

    private static void Apply(FleetCompany c, FleetFormViewModel vm)
    {
        static string? T(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        c.Ten = vm.Ten.Trim();
        c.MaSoThue = T(vm.MaSoThue);
        c.NguoiLienHe = T(vm.NguoiLienHe);
        c.SoDienThoai = TextNormalizer.Phone(vm.SoDienThoai);
        c.Email = T(vm.Email);
        c.NgayKy = vm.NgayKy?.Date;
        c.GhiChu = T(vm.GhiChu);
        c.HeSoDiem = FleetRules.ClampHeSo(vm.HeSoDiem);
        c.DangHoatDong = vm.DangHoatDong;
        c.ChoGuiAnhTru = vm.ChoGuiAnhTru;
    }

    /// <summary>Thêm biển số / tài xế từ danh sách dán vào; trả các dòng báo kết quả thân thiện.</summary>
    private async Task<List<string>> MergePasteAsync(FleetCompany c, string text, CancellationToken ct)
    {
        var parsed = FleetRules.ParsePaste(text);
        var plates = parsed.Entries.Where(e => e.BienSo != null).Select(e => e.BienSo!).Distinct().ToList();
        var phones = parsed.Entries.Where(e => e.SoDienThoai != null).Select(e => e.SoDienThoai!).Distinct().ToList();

        var existingVehicles = await _db.FleetVehicles.Include(v => v.FleetCompany)
            .Where(v => plates.Contains(v.BienSo)).ToListAsync(ct);
        var existingDrivers = await _db.FleetDrivers.Include(d => d.FleetCompany)
            .Where(d => phones.Contains(d.SoDienThoai)).ToListAsync(ct);

        int xeMoi = 0, taiXeMoi = 0, daCo = 0;
        var conflicts = new List<string>();
        var seenPlates = new HashSet<string>();
        var seenPhones = new HashSet<string>();
        foreach (var e in parsed.Entries)
        {
            if (e.BienSo is { } plate && seenPlates.Add(plate))
            {
                var ex = existingVehicles.FirstOrDefault(v => v.BienSo == plate);
                if (ex == null)
                {
                    _db.FleetVehicles.Add(new FleetVehicle { FleetCompanyId = c.Id, BienSo = plate, GhiChu = e.SoDienThoai == null ? e.Ten : null, NgayThem = DateTime.Now });
                    xeMoi++;
                }
                else if (ex.FleetCompanyId == c.Id) daCo++;
                else conflicts.Add($"Xe {VehiclePlate.Format(plate)} đang thuộc {ex.FleetCompany?.Ten} — bỏ ở đó trước nếu muốn chuyển.");
            }
            if (e.SoDienThoai is { } phone && seenPhones.Add(phone))
            {
                var ex = existingDrivers.FirstOrDefault(d => d.SoDienThoai == phone);
                if (ex == null)
                {
                    _db.FleetDrivers.Add(new FleetDriver { FleetCompanyId = c.Id, SoDienThoai = phone, HoTen = e.Ten, NgayThem = DateTime.Now });
                    taiXeMoi++;
                }
                else if (ex.FleetCompanyId == c.Id)
                {
                    if (ex.HoTen == null && e.Ten != null) ex.HoTen = e.Ten;
                    daCo++;
                }
                else conflicts.Add($"Tài xế {Masking.Phone(phone)} đang thuộc {ex.FleetCompany?.Ten}.");
            }
        }

        if (xeMoi + taiXeMoi > 0)
        {
            _audit.Add("Thêm xe / tài xế doanh nghiệp", $"{c.Ten}: +{xeMoi} xe, +{taiXeMoi} tài xế");
            await _db.SaveChangesAsync(ct);
        }

        var messages = new List<string>();
        if (xeMoi + taiXeMoi > 0 || daCo > 0)
            messages.Add($"Đã thêm {xeMoi} xe, {taiXeMoi} tài xế{(daCo > 0 ? $" ({daCo} đã có sẵn)" : "")}.");
        messages.AddRange(conflicts.Take(20));
        if (conflicts.Count > 20) messages.Add($"…và {conflicts.Count - 20} dòng trùng khác.");
        foreach (var (dong, noiDung) in parsed.Loi.Take(10))
            messages.Add($"Dòng {dong} không có biển số hay SĐT hợp lệ: \"{noiDung}\"");
        if (parsed.Loi.Count > 10) messages.Add($"…và {parsed.Loi.Count - 10} dòng không đọc được khác.");
        if (messages.Count == 0) messages.Add("Không tìm thấy biển số hay SĐT nào trong danh sách.");
        return messages;
    }
}
