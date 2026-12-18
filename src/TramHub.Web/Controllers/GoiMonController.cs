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
    /// <summary>Các quầy / quán nhận gọi món tại trạm (≥ 2 thì cho khách chọn).</summary>
    public List<PosSeller> Sellers { get; set; } = new();
    /// <summary>Quầy / quán đang chọn; null = chưa chọn (hiện danh sách quán).</summary>
    public PosSeller? Seller { get; set; }

    /// <summary>Giá trị tham số <c>quan</c> của người bán: 0 = quầy của trạm.</summary>
    public static int Key(PosSeller s) => s.ShopId ?? 0;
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
    public async Task<IActionResult> Index(string maTram, string? tru, int? quan, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var st = await PosService.OrderableStationAsync(db, maTram, DateTime.Now, ct);
        if (st == null) return View("TamDung");
        ViewData["MauThuongHieu"] = st.Tenant?.MauThuongHieu;
        var sellers = await PosSellers.ListAsync(db, [st], PosViewer.KhachGoiMon, ct: ct);
        var seller = sellers.Count == 1 ? sellers[0]
            : quan is { } q ? sellers.FirstOrDefault(s => GoiMonViewModel.Key(s) == q) : null;
        return View(new GoiMonViewModel
        {
            Tram = st,
            Sellers = sellers,
            Seller = seller,
            Menu = seller == null ? [] : await PosService.MenuAsync(db, st.TenantId, st.Id, seller.ShopId, ct),
            ViTri = tru,
        });
    }

    [HttpPost("/goi-mon/{maTram}"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.GoiMon)]
    public async Task<IActionResult> Dat(string maTram, int? quan, List<CartItemInput>? items, string? viTri, string? soDienThoai, string? ghiChu, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var st = await PosService.OrderableStationAsync(db, maTram, DateTime.Now, ct);
        if (st == null) return View("TamDung");
        var back = $"/goi-mon/{Uri.EscapeDataString(st.MaTram)}?quan={quan ?? 0}";
        // Vị trí không bắt buộc: để trống = khách tự lấy tại quầy (khách vãng lai không sạc xe).
        viTri = string.IsNullOrWhiteSpace(viTri) ? null : viTri.Trim();
        var sellers = await PosSellers.ListAsync(db, [st], PosViewer.KhachGoiMon, ct: ct);
        var seller = sellers.FirstOrDefault(s => GoiMonViewModel.Key(s) == (quan ?? 0));
        if (seller == null)
        {
            TempData["Error"] = "Quán này đang tạm nghỉ nhận gọi món. Bạn chọn quán khác nhé.";
            return Redirect($"/goi-mon/{Uri.EscapeDataString(st.MaTram)}" + (viTri == null ? "" : $"?tru={Uri.EscapeDataString(viTri)}"));
        }
        var cart = PosRules.NormalizeCart((items ?? []).Select(i => (i.ProductId, i.Qty)));
        var r = await _pos.CreateAsync(db, st, seller.ShopId, cart, PosOrderSource.TaiXe, viTri, soDienThoai, ghiChu, ct);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return Redirect(back + (viTri == null ? "" : $"&tru={Uri.EscapeDataString(viTri)}"));
        }
        return Redirect($"/goi-mon/don/{r.Value!.SoHoaDon}");
    }

    [HttpGet("/goi-mon/don/{soHoaDon}"), EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> Don(string soHoaDon, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var o = await db.PosOrders.AsNoTracking().Include(x => x.Lines).Include(x => x.Station).Include(x => x.Shop)
            .FirstOrDefaultAsync(x => x.SoHoaDon == soHoaDon && x.Nguon == PosOrderSource.TaiXe, ct);
        if (o == null) return NotFound();
        ViewData["MauThuongHieu"] = await db.Tenants.Where(t => t.Id == o.TenantId).Select(t => t.MauThuongHieu).FirstOrDefaultAsync(ct);
        // Ảnh món của từng dòng (món đã xóa / đổi vẫn hiện tên đã lưu trên hóa đơn).
        var ids = o.Lines.Where(l => l.ProductId != null).Select(l => l.ProductId!.Value).Distinct().ToList();
        ViewData["Mon"] = await db.PosProducts.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.TenantId == o.TenantId)
            .Select(p => new PosProduct { Id = p.Id, TenantId = p.TenantId, Ten = p.Ten, Nhom = p.Nhom, AnhTep = p.AnhTep })
            .ToDictionaryAsync(p => p.Id, ct);
        return View(o);
    }
}
