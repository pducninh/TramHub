using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class CartItemInput
{
    public int ProductId { get; set; }
    public int Qty { get; set; }
}

public class PosScreenViewModel
{
    public List<Station> Trams { get; set; } = new();
    public Station? Tram { get; set; }
    public List<PosProduct> Menu { get; set; } = new();
    public List<PosOrder> ChoThanhToan { get; set; } = new();
    public int SoDonHomNay { get; set; }
    public decimal DoanhThuHomNay { get; set; }
}

public class PosPayForm
{
    public int SoDiem { get; set; }
    public string? SoDienThoai { get; set; }
    public string? Otp { get; set; }
    public PosMoneyMethod HinhThuc { get; set; } = PosMoneyMethod.TienMat;
}

public class PosPayViewModel
{
    public PosOrder Order { get; set; } = null!;
    public PosSetting Setting { get; set; } = null!;
    public PosPayForm Form { get; set; } = new();
}

public class PosOrdersViewModel
{
    public DateTime Ngay { get; set; }
    public List<PosOrder> Orders { get; set; } = new();
    public List<Station> Trams { get; set; } = new();
    public int? StationId { get; set; }
}

/// <summary>Màn hình bán hàng tại quầy (nhân viên trạm, theo trạm được gán) + đơn khách gọi tại xe.</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.Pos)]
public class BanHangController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly PosService _pos;
    private readonly OtpService _otp;
    private readonly AuditWriter _audit;

    public BanHangController(AppDbContext db, StationScope scope, PosService pos, OtpService otp, AuditWriter audit)
    {
        _db = db;
        _scope = scope;
        _pos = pos;
        _otp = otp;
        _audit = audit;
    }

    private string NguoiThu => User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Nhân viên";

    public async Task<IActionResult> Index(int? tram, CancellationToken ct)
    {
        var trams = await _scope.StationsAsync();
        var st = trams.FirstOrDefault(s => s.Id == tram) ?? trams.FirstOrDefault();
        var vm = new PosScreenViewModel { Trams = trams, Tram = st };
        if (st != null)
        {
            vm.Menu = await PosService.MenuAsync(_db, st.TenantId, st.Id, ct);
            vm.ChoThanhToan = await _db.PosOrders.AsNoTracking().Include(o => o.Lines)
                .Where(o => o.StationId == st.Id && o.TrangThai == PosOrderStatus.ChoThanhToan && o.TaoLuc >= DateTime.Today.AddDays(-1))
                .OrderBy(o => o.TaoLuc).ToListAsync(ct);
            var homNay = _db.PosOrders.Where(o => o.StationId == st.Id && o.TrangThai == PosOrderStatus.DaThanhToan && o.ThanhToanLuc >= DateTime.Today);
            vm.SoDonHomNay = await homNay.CountAsync(ct);
            vm.DoanhThuHomNay = await homNay.SumAsync(o => (decimal?)o.TongTien, ct) ?? 0;
        }
        return View(vm);
    }

    /// <summary>Danh sách đơn chờ (trang tự tải lại để nhân viên thấy đơn khách gọi tại xe).</summary>
    [HttpGet]
    public async Task<IActionResult> ChoCount(int tram, CancellationToken ct)
    {
        if (!await AllowedAsync(tram)) return Forbid();
        var n = await _db.PosOrders.CountAsync(o => o.StationId == tram && o.TrangThai == PosOrderStatus.ChoThanhToan
                                                  && o.TaoLuc >= DateTime.Today.AddDays(-1), ct);
        return Json(new { n });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Tao(int tram, List<CartItemInput>? items, string? ghiChu, CancellationToken ct)
    {
        var st = (await _scope.StationsAsync()).FirstOrDefault(s => s.Id == tram);
        if (st == null) return Forbid();
        var cart = PosRules.NormalizeCart((items ?? []).Select(i => (i.ProductId, i.Qty)));
        var r = await _pos.CreateAsync(_db, st, cart, PosOrderSource.TaiQuay, null, null, ghiChu, ct);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction(nameof(Index), new { tram });
        }
        return RedirectToAction(nameof(ThanhToan), new { id = r.Value!.Id });
    }

    [HttpGet]
    public async Task<IActionResult> ThanhToan(long id, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();
        return View(new PosPayViewModel
        {
            Order = order,
            Setting = await PosService.SettingAsync(_db, order.TenantId, ct),
            Form = new PosPayForm { SoDienThoai = order.SoDienThoai },
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ThanhToan(long id, PosPayForm form, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();

        int? verified = null;
        string? error = null;
        if (form.SoDiem > 0)
        {
            var phone = TextNormalizer.Phone(form.SoDienThoai);
            if (phone == null) error = "Nhập số điện thoại của khách để trừ điểm.";
            else
            {
                var v = await _otp.VerifyAsync(phone, form.Otp);
                if (v.Ok) verified = v.Value!.Id;
                else error = v.Error;
            }
        }
        else if (!string.IsNullOrWhiteSpace(form.SoDienThoai) && TextNormalizer.Phone(form.SoDienThoai) == null)
            error = "Số điện thoại chưa đúng (10 chữ số).";

        if (error == null)
        {
            var r = await _pos.PayAsync(_db, id, Math.Max(0, form.SoDiem), verified, form.SoDienThoai, form.HinhThuc, NguoiThu, ct);
            if (r.Ok)
            {
                var o = r.Value!;
                TempData["Success"] = $"Đã thu {PosRules.Money(o.TienMat + o.ChuyenKhoan)}"
                    + (o.SoDiemTru > 0 ? $" + {o.SoDiemTru:N0} điểm" : "")
                    + (o.SoDiemCong > 0 ? $". Khách được cộng {o.SoDiemCong:N0} điểm." : ".");
                return RedirectToAction(nameof(Index), new { tram = o.StationId });
            }
            error = r.Error;
        }

        TempData["Error"] = error;
        form.Otp = null;
        return View(new PosPayViewModel { Order = order, Setting = await PosService.SettingAsync(_db, order.TenantId, ct), Form = form });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Huy(long id, string? lyDo, CancellationToken ct)
    {
        var order = await LoadAsync(id, ct);
        if (order == null) return NotFound();
        var daThu = order.TrangThai == PosOrderStatus.DaThanhToan;
        var r = await _pos.CancelAsync(_db, id, lyDo, NguoiThu, ct);
        if (r.Ok && daThu)
        {
            _audit.Add("Hủy hóa đơn bán hàng", $"{order.SoHoaDon} – {PosRules.Money(order.TongTien)} – {lyDo}");
            await _db.SaveChangesAsync(ct);
        }
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? $"Đã hủy hóa đơn {order.SoHoaDon}." : r.Error;
        return daThu ? RedirectToAction(nameof(DonHang), new { ngay = order.TaoLuc.ToString("yyyy-MM-dd") })
                     : RedirectToAction(nameof(Index), new { tram = order.StationId });
    }

    [HttpGet]
    public async Task<IActionResult> DonHang(string? ngay, int? tram, CancellationToken ct)
    {
        var d = DateTime.TryParseExact(ngay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var x) ? x : DateTime.Today;
        var allowed = await _scope.AllowedStationIdsAsync();
        var q = _db.PosOrders.AsNoTracking().Include(o => o.Lines).Include(o => o.Station)
            .Where(o => o.TaoLuc >= d && o.TaoLuc < d.AddDays(1));
        if (allowed != null) q = q.Where(o => allowed.Contains(o.StationId));
        if (tram != null) q = q.Where(o => o.StationId == tram);
        return View(new PosOrdersViewModel
        {
            Ngay = d,
            StationId = tram,
            Trams = await _scope.StationsAsync(),
            Orders = await q.OrderByDescending(o => o.TaoLuc).ToListAsync(ct),
        });
    }

    private async Task<bool> AllowedAsync(int stationId)
    {
        var allowed = await _scope.AllowedStationIdsAsync();
        return allowed == null || allowed.Contains(stationId);
    }

    private async Task<PosOrder?> LoadAsync(long id, CancellationToken ct)
    {
        var order = await _db.PosOrders.AsNoTracking().Include(o => o.Lines).Include(o => o.Station)
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        return order != null && await AllowedAsync(order.StationId) ? order : null;
    }
}
