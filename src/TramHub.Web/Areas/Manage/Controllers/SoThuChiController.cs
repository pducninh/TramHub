using System.ComponentModel.DataAnnotations;
using System.Globalization;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Manage.Controllers;

public class CashFormViewModel
{
    [Required] public DateTime Ngay { get; set; } = DateTime.Today;
    [Required] public CashCategory DanhMuc { get; set; } = CashCategory.TienDien;
    public int? StationId { get; set; }

    [Range(1, 10_000_000_000, ErrorMessage = "Số tiền phải lớn hơn 0.")]
    public decimal SoTien { get; set; }

    [StringLength(300)] public string? GhiChu { get; set; }
}

public class SoThuChiViewModel
{
    public DateTime Thang { get; set; }
    public List<ProfitLine> LaiLo { get; set; } = new();
    public List<CashEntry> Items { get; set; } = new();
    public List<Station> Trams { get; set; } = new();
    public Dictionary<CashCategory, decimal> ChiTheoMuc { get; set; } = new();
    public CashFormViewModel Form { get; set; } = new();
}

/// <summary>Sổ thu – chi và lãi lỗ thật theo tháng (doanh thu sạc từ Excel + thu khác − chi nhập tay). Chỉ chủ đầu tư.</summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu)]
public class SoThuChiController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;

    public SoThuChiController(AppDbContext db, AuditWriter audit)
    {
        _db = db;
        _audit = audit;
    }

    public static DateTime ParseMonth(string? thang) =>
        DateTime.TryParseExact(thang, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m)
            ? m : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);

    public async Task<IActionResult> Index(string? thang, CancellationToken ct)
    {
        var from = ParseMonth(thang);
        var to = from.AddMonths(1);
        var trams = await _db.Stations.AsNoTracking().OrderBy(s => s.TenTram).ToListAsync(ct);

        // Doanh thu sạc theo ngày kết thúc phiên (SessionDay) — giống thống kê sạc.
        var sessions = (await _db.ChargingSessions.AsNoTracking()
                .Where(s => s.BatDau >= from - SessionDay.LuiLocBatDau && s.BatDau < to)
                .Select(s => new { s.StationId, s.BatDau, s.Dung, s.KetThuc, s.TongTien, s.TienPhatQuaGio })
                .ToListAsync(ct))
            .Where(s => SessionDay.Of(s.BatDau, s.Dung, s.KetThuc) is var d && d >= from && d < to)
            .GroupBy(s => s.StationId)
            .ToDictionary(g => g.Key, g => g.Sum(x => (x.TongTien ?? 0) + x.TienPhatQuaGio));

        // Doanh thu dịch vụ = bán hàng (POS): chỉ phần trả bằng tiền (điểm là chi phí khuyến mãi, không phải tiền vào).
        var banHang = await _db.PosOrders.AsNoTracking()
            .Where(o => o.TrangThai == TramHub.Core.Pos.PosOrderStatus.DaThanhToan && o.ThanhToanLuc >= from && o.ThanhToanLuc < to
                        && (o.ShopId == null || o.Shop!.LaCuaChuTram)) // quán của chủ khác không tính vào doanh thu chủ trạm (xem Đối soát quán)
            .GroupBy(o => o.StationId)
            .Select(g => new { g.Key, Tien = g.Sum(o => o.TienMat + o.ChuyenKhoan) })
            .ToDictionaryAsync(x => x.Key, x => x.Tien, ct);
        // Doanh thu rửa xe: lượt chạy thật (đang rửa / xong), trừ bật thử; chỉ phần tiền.
        var ruaXe = await _db.CarWashSessions.AsNoTracking()
            .Where(s => (s.TrangThai == TramHub.Core.CarWash.CarWashSessionStatus.HoanThanh || s.TrangThai == TramHub.Core.CarWash.CarWashSessionStatus.DangRua)
                        && s.HinhThucThanhToan != TramHub.Core.CarWash.CarWashPaymentMethod.BatThu && s.TaoLuc >= from && s.TaoLuc < to)
            .GroupBy(s => s.StationId)
            .Select(g => new { g.Key, Tien = g.Sum(s => s.SoTien) })
            .ToDictionaryAsync(x => x.Key, x => x.Tien, ct);
        foreach (var (k, v) in ruaXe) banHang[k] = banHang.GetValueOrDefault(k) + v;

        var items = await _db.CashEntries.AsNoTracking().Include(x => x.Station)
            .Where(x => x.Ngay >= from && x.Ngay < to)
            .OrderByDescending(x => x.Ngay).ThenByDescending(x => x.Id).ToListAsync(ct);

        return View(new SoThuChiViewModel
        {
            Thang = from,
            Trams = trams,
            Items = items,
            LaiLo = ProfitRules.ByStation(trams.ToDictionary(s => s.Id, s => s.TenTram), sessions, items, banHang),
            ChiTheoMuc = items.Where(x => x.Loai == CashKind.Chi).GroupBy(x => x.DanhMuc)
                .OrderByDescending(g => g.Sum(x => x.SoTien)).ToDictionary(g => g.Key, g => g.Sum(x => x.SoTien)),
            Form = new CashFormViewModel { Ngay = DateTime.Today >= from && DateTime.Today < to ? DateTime.Today : to.AddDays(-1) },
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Them([Bind(Prefix = "Form")] CashFormViewModel vm, CancellationToken ct)
    {
        var thang = vm.Ngay.ToString("yyyy-MM");
        if (vm.StationId is int sid && !await _db.Stations.AnyAsync(s => s.Id == sid, ct))
            ModelState.AddModelError("Form.StationId", "Trạm không hợp lệ.");
        if (!Enum.IsDefined(vm.DanhMuc)) ModelState.AddModelError("Form.DanhMuc", "Danh mục không hợp lệ.");
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Distinct());
            return RedirectToAction(nameof(Index), new { thang });
        }
        var e = new CashEntry
        {
            Ngay = vm.Ngay.Date,
            DanhMuc = vm.DanhMuc,
            Loai = CashCategories.KindOf(vm.DanhMuc),
            StationId = vm.StationId,
            SoTien = Math.Round(vm.SoTien, 0),
            GhiChu = string.IsNullOrWhiteSpace(vm.GhiChu) ? null : vm.GhiChu.Trim(),
            NguoiTao = User.Identity?.Name,
        };
        _db.CashEntries.Add(e);
        _audit.Add(e.Loai == CashKind.Chi ? "Thêm khoản chi" : "Thêm khoản thu", $"{CashCategories.Label(e.DanhMuc)} {e.SoTien:N0} đ ngày {e.Ngay:dd/MM/yyyy}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã ghi {CashCategories.Label(e.DanhMuc).ToLowerInvariant()} {e.SoTien:N0} đ.";
        return RedirectToAction(nameof(Index), new { thang });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Xoa(long id, CancellationToken ct)
    {
        var e = await _db.CashEntries.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e == null) return NotFound();
        _db.CashEntries.Remove(e);
        _audit.Add("Xóa khoản thu/chi", $"{CashCategories.Label(e.DanhMuc)} {e.SoTien:N0} đ ngày {e.Ngay:dd/MM/yyyy}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã xóa khoản.";
        return RedirectToAction(nameof(Index), new { thang = e.Ngay.ToString("yyyy-MM") });
    }
}
