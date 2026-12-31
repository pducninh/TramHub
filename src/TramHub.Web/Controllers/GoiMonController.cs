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
    /// <summary>Chương trình giảm giá / phụ thu tự áp dụng lúc này — khách phải thấy TRƯỚC khi gửi đơn.</summary>
    public List<PosPromotion> KhuyenMai { get; set; } = new();
    public string? ViTri { get; set; }
    /// <summary>Các quầy / quán nhận gọi món tại trạm (≥ 2 thì cho khách chọn).</summary>
    public List<PosSeller> Sellers { get; set; } = new();
    /// <summary>Quầy / quán đang chọn; null = chưa chọn (hiện danh sách quán).</summary>
    public PosSeller? Seller { get; set; }
    /// <summary>Khách quét QR của bàn (null = gọi món ra xe / tự lấy).</summary>
    public PosTable? Ban { get; set; }
    /// <summary>Các đơn chưa thu của bàn — cả bàn cùng thấy ai đã gọi gì.</summary>
    public List<PosOrder> DaGoi { get; set; } = new();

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
            KhuyenMai = seller == null ? [] : await KhuyenMaiAsync(db, st, seller.ShopId, ct),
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
        var cart = PosCart.From((items ?? []).Select(i => i.ToCart()));
        var r = await _pos.CreateAsync(db, st, seller.ShopId, cart, PosOrderSource.TaiXe, viTri, soDienThoai, ghiChu, ct);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return Redirect(back + (viTri == null ? "" : $"&tru={Uri.EscapeDataString(viTri)}"));
        }
        return Redirect($"/goi-mon/don/{r.Value!.SoHoaDon}");
    }

    private static async Task<List<PosPromotion>> KhuyenMaiAsync(AppDbContext db, Station st, int? shopId, CancellationToken ct) =>
        (await PosService.PromotionsAsync(db, st.TenantId, st.Id, shopId, ct)).Where(p => p.Ma == null && PosPriceRules.IsActive(p, DateTime.Now)).ToList();

    // ---------- Gọi món tại bàn ----------

    [HttpGet("/goi-mon/ban/{ma}"), EnableRateLimiting(RateLimits.XemDon)]
    public async Task<IActionResult> Ban(string ma, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var b = await PosTableBoard.FindAsync(db, ma, DateTime.Now, ct);
        if (b == null) return View("TamDung", true);
        ViewData["MauThuongHieu"] = b.Tram.Tenant?.MauThuongHieu;
        return View(nameof(Index), new GoiMonViewModel
        {
            Tram = b.Tram,
            Ban = b.Ban,
            Sellers = [b.NguoiBan],
            Seller = b.NguoiBan,
            Menu = await PosService.MenuAsync(db, b.Tram.TenantId, b.Tram.Id, b.Ban.ShopId, ct),
            KhuyenMai = await KhuyenMaiAsync(db, b.Tram, b.Ban.ShopId, ct),
            DaGoi = (await PosTableBoard.TableAsync(db, b.Ban, DateTime.Today, ct)).Don,
        });
    }

    [HttpPost("/goi-mon/ban/{ma}"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.GoiMon)]
    public async Task<IActionResult> DatTaiBan(string ma, List<CartItemInput>? items, string? tenKhach, string? soDienThoai, string? ghiChu, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var b = await PosTableBoard.FindAsync(db, ma, DateTime.Now, ct);
        if (b == null) return View("TamDung", true);
        var cart = PosCart.From((items ?? []).Select(i => i.ToCart()));
        var r = await _pos.CreateAsync(db, b.Tram, b.Ban.ShopId, cart, PosOrderSource.TaiBan, null, soDienThoai, ghiChu, ct, b.Ban, tenKhach);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return Redirect($"/goi-mon/ban/{b.Ban.Ma}");
        }
        return Redirect($"/goi-mon/don/{r.Value!.SoHoaDon}");
    }

    /// <summary>Khách tại bàn bấm "Gọi nhân viên" / "Tính tiền" → màn hình của quán kêu chuông.</summary>
    [HttpPost("/goi-mon/ban/{ma}/goi"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.GoiMon)]
    public async Task<IActionResult> GoiNhanVien(string ma, PosTableCall viec, string? don, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var b = await PosTableBoard.FindAsync(db, ma, DateTime.Now, ct);
        if (b == null) return View("TamDung", true);
        b.Ban.GoiLuc = DateTime.Now;
        b.Ban.GoiViec = viec == PosTableCall.TinhTien ? PosTableCall.TinhTien : PosTableCall.NhanVien;
        await db.SaveChangesAsync(ct);
        TempData["Success"] = viec == PosTableCall.TinhTien ? "Đã báo quán tính tiền. Bạn chờ tại bàn nhé." : "Đã gọi nhân viên. Bạn chờ tại bàn nhé.";
        return Redirect(string.IsNullOrEmpty(don) ? $"/goi-mon/ban/{b.Ban.Ma}" : $"/goi-mon/don/{Uri.EscapeDataString(don)}");
    }

    /// <summary>Trạng thái đơn cho trang khách tự cập nhật.</summary>
    [HttpGet("/goi-mon/don/{soHoaDon}/trang-thai"), EnableRateLimiting(RateLimits.XemDon)]
    public async Task<IActionResult> TrangThai(string soHoaDon, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var o = await db.PosOrders.AsNoTracking().FirstOrDefaultAsync(x => x.SoHoaDon == soHoaDon && x.Nguon != PosOrderSource.TaiQuay, ct);
        if (o == null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return Json(new { s = DonState(o) });
    }

    public static string DonState(PosOrder o) => $"{(int)o.TrangThai}-{(int)PosTableRules.ServeState(o)}-{(long)o.TongTien}";

    [HttpGet("/goi-mon/don/{soHoaDon}"), EnableRateLimiting(RateLimits.XemDon)]
    public async Task<IActionResult> Don(string soHoaDon, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var o = await db.PosOrders.AsNoTracking().Include(x => x.Lines).Include(x => x.Station).Include(x => x.Shop).Include(x => x.Table)
            .FirstOrDefaultAsync(x => x.SoHoaDon == soHoaDon && x.Nguon != PosOrderSource.TaiQuay, ct);
        if (o == null) return NotFound();
        // Quán đã gộp hóa đơn cả bàn → xem hóa đơn chung (có thể gộp nhiều lần). Đích có thể là đơn nhân viên ghi hộ.
        for (var i = 0; i < 5 && o.GopVaoId is long gop; i++)
        {
            var dich = await db.PosOrders.AsNoTracking().Include(x => x.Lines).Include(x => x.Station).Include(x => x.Shop).Include(x => x.Table)
                .FirstOrDefaultAsync(x => x.Id == gop && x.TenantId == o.TenantId, ct);
            if (dich == null) break;
            o = dich;
        }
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
