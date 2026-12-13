using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Web.Areas.Manage.Controllers;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Controllers;

public class GoiMonViewModel
{
    public Station Tram { get; set; } = null!;
    public List<PosProduct> Menu { get; set; } = new();
    public string? ViTri { get; set; }
}

/// <summary>Khách quét QR tại trụ → chọn món → nhân viên mang ra xe, thu tiền khi giao. Không cần đăng nhập.</summary>
[AllowAnonymous]
public class GoiMonController : Controller
{
    private readonly SystemDbFactory _dbf;
    private readonly PosService _pos;

    public GoiMonController(SystemDbFactory dbf, PosService pos)
    {
        _dbf = dbf;
        _pos = pos;
    }

    [HttpGet("/goi-mon/{maTram}")]
    public async Task<IActionResult> Index(string maTram, string? tru, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var st = await PosService.OrderableStationAsync(db, maTram, DateTime.Now, ct);
        if (st == null) return View("TamDung");
        return View(new GoiMonViewModel
        {
            Tram = st,
            Menu = await PosService.MenuAsync(db, st.TenantId, st.Id, ct),
            ViTri = tru,
        });
    }

    [HttpPost("/goi-mon/{maTram}"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> Dat(string maTram, List<CartItemInput>? items, string? viTri, string? soDienThoai, string? ghiChu, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var st = await PosService.OrderableStationAsync(db, maTram, DateTime.Now, ct);
        if (st == null) return View("TamDung");
        if (string.IsNullOrWhiteSpace(viTri))
        {
            TempData["Error"] = "Vui lòng ghi số trụ hoặc vị trí xe để nhân viên mang món ra.";
            return Redirect($"/goi-mon/{Uri.EscapeDataString(st.MaTram)}");
        }
        var cart = PosRules.NormalizeCart((items ?? []).Select(i => (i.ProductId, i.Qty)));
        var r = await _pos.CreateAsync(db, st, cart, PosOrderSource.TaiXe, viTri, soDienThoai, ghiChu, ct);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return Redirect($"/goi-mon/{Uri.EscapeDataString(st.MaTram)}?tru={Uri.EscapeDataString(viTri)}");
        }
        return Redirect($"/goi-mon/don/{r.Value!.SoHoaDon}");
    }

    [HttpGet("/goi-mon/don/{soHoaDon}")]
    public async Task<IActionResult> Don(string soHoaDon, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var o = await db.PosOrders.AsNoTracking().Include(x => x.Lines).Include(x => x.Station)
            .FirstOrDefaultAsync(x => x.SoHoaDon == soHoaDon && x.Nguon == PosOrderSource.TaiXe, ct);
        return o == null ? NotFound() : View(o);
    }
}
