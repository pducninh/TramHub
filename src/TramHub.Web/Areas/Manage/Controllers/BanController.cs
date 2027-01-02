using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class BoardViewModel
{
    public List<PosSeller> Sellers { get; set; } = new();
    public PosSeller Seller { get; set; } = null!;
    public PosBoard Board { get; set; } = null!;
    public bool CoQuyenCaiDat { get; set; }
    /// <summary>Đơn chưa in phiếu bếp (quầy / quán bật tự in phiếu bếp) — trang tự mở bản in rồi quay lại.</summary>
    public long? InBepId { get; set; }
}

public class TableDetailViewModel
{
    public PosSeller Seller { get; set; } = null!;
    public PosTableView Ban { get; set; } = null!;
    public List<PosTable> BanKhac { get; set; } = new();
}

public class TableSetupViewModel
{
    public PosSeller Seller { get; set; } = null!;
    public List<PosTable> Ban { get; set; } = new();
    public List<PosSeller> Sellers { get; set; } = new();
}

public class TableForm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Nhập tên bàn."), StringLength(PosTableRules.MaxTen, ErrorMessage = "Tên bàn tối đa 30 ký tự.")] public string Ten { get; set; } = "";
    [StringLength(PosTableRules.MaxKhuVuc, ErrorMessage = "Tên khu vực tối đa 40 ký tự.")] public string? KhuVuc { get; set; }
}

public sealed record TableQr(PosTable Ban, string Qr);

public class TableQrViewModel
{
    public PosSeller Seller { get; set; } = null!;
    public List<TableQr> Qrs { get; set; } = new();
    public string? LogoUrl { get; set; }
    public string? MauThuongHieu { get; set; }
}

/// <summary>
/// Gọi món tại bàn, phía quán: màn hình "Đơn theo bàn" (ai gọi món gì, tự cập nhật), thu riêng từng người hoặc gộp cả bàn,
/// chuyển bàn; tạo bàn và in mã QR. Quyền theo <see cref="PosAccess"/> như màn hình bán hàng.
/// Các thao tác trên màn hình gửi bằng <c>pos-board.js</c>, trả JSON { ok, error, url }.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos)]
public class BanController : Controller
{
    private readonly AppDbContext _db;
    private readonly PosAccess _access;
    private readonly AuditWriter _audit;
    private readonly SiteOptions _site;

    public BanController(AppDbContext db, PosAccess access, AuditWriter audit, SiteOptions site)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _site = site;
    }

    private int Tid => _db.CurrentTenantId ?? 0;

    // ---------- Màn hình đơn theo bàn ----------

    public async Task<IActionResult> Index(int? tram, int? quan, CancellationToken ct)
    {
        var sellers = await _access.SellersAsync(ct);
        var se = (tram != null ? PosSellers.Find(sellers, tram.Value, quan) : null) ?? sellers.FirstOrDefault();
        if (se == null) return RedirectToAction("Index", "BanHang");
        var vm = new BoardViewModel
        {
            Sellers = sellers, Seller = se,
            Board = await PosTableBoard.LoadAsync(_db, se.StationId, se.ShopId, DateTime.Today, ct),
            CoQuyenCaiDat = await _access.CanConfigureAsync(se.ShopId, ct),
        };
        vm.InBepId = await InBepAsync(vm.Board, se, ct);
        return View(vm);
    }

    /// <summary>Phần nội dung màn hình (trang hỏi lại 5 giây / lần).</summary>
    [HttpGet]
    public async Task<IActionResult> DuLieu(int tram, int? quan, CancellationToken ct)
    {
        var se = await _access.FindAsync(tram, quan, ct);
        if (se == null) return Forbid();
        var board = await PosTableBoard.LoadAsync(_db, tram, quan, DateTime.Today, ct);
        return PartialView("_Bang", new BoardViewModel { Seller = se, Board = board, InBepId = await InBepAsync(board, se, ct) });
    }

    private async Task<long?> InBepAsync(PosBoard board, PosSeller se, CancellationToken ct)
    {
        var don = board.CanLam.FirstOrDefault(o => o.DaInBepLuc == null && o.TaoLuc >= DateTime.Today);
        return don != null && (await PosCheckouts.ForAsync(_db, Tid, se.StationId, se.ShopId, ct)).InPhieuBep ? don.Id : null;
    }

    [HttpGet]
    public async Task<IActionResult> ChiTiet(int id, CancellationToken ct)
    {
        var vm = await DetailAsync(id, ct);
        return vm == null ? NotFound() : View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> ChiTietDuLieu(int id, CancellationToken ct)
    {
        var vm = await DetailAsync(id, ct);
        return vm == null ? NotFound() : PartialView("_ChiTiet", vm);
    }

    private async Task<TableDetailViewModel?> DetailAsync(int id, CancellationToken ct)
    {
        var (ban, se) = await TableAsync(id, ct);
        if (ban == null || se == null) return null;
        return new TableDetailViewModel
        {
            Seller = se,
            Ban = await PosTableBoard.TableAsync(_db, ban, DateTime.Today, ct),
            BanKhac = (await PosTableBoard.TablesAsync(_db, ban.StationId, ban.ShopId, ct)).Where(t => t.Id != id).ToList(),
        };
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> NhanDon(long id, CancellationToken ct) =>
        await OrderAsync(id, ct) == null ? NotFound() : Ket(await PosService.AcceptAsync(_db, id, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MangRa(long id, CancellationToken ct) =>
        await OrderAsync(id, ct) == null ? NotFound() : Ket(await PosService.ServedAsync(_db, id, ct));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> BoMon(long id, long mon, int bot, string? lyDo, string? khac, CancellationToken ct) =>
        await OrderAsync(id, ct) == null ? NotFound() : Ket(await PosService.ReduceLineAsync(_db, id, mon, bot, PosEditRules.LyDo(lyDo, khac),
            new PosActor(User.FindFirst(AppClaims.HoTen)?.Value ?? User.Identity?.Name ?? "Nhân viên", User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value), ct));

    /// <summary>Gộp mọi đơn chưa thu của bàn rồi mở trang thu tiền.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ThuCaBan(int id, CancellationToken ct)
    {
        var (ban, se) = await TableAsync(id, ct);
        if (ban == null || se == null) return NotFound();
        var r = await PosService.MergeTableAsync(_db, id, ct);
        return Ket(r, r.Ok ? Url.Action("ThanhToan", "BanHang", new { id = r.Value!.Id }) : null);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChuyenBan(int id, int toi, CancellationToken ct)
    {
        var (ban, se) = await TableAsync(id, ct);
        if (ban == null || se == null) return NotFound();
        var r = await PosService.MoveTableAsync(_db, ban, toi, ct);
        return Ket(r, r.Ok ? Url.Action(nameof(ChiTiet), new { id = r.Value }) : null);
    }

    /// <summary>Nhân viên đã tới bàn khách gọi.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DaToi(int id, CancellationToken ct)
    {
        var (ban, se) = await TableAsync(id, ct);
        if (ban == null || se == null) return NotFound();
        ban.GoiLuc = null;
        await _db.SaveChangesAsync(ct);
        return Json(new { ok = true });
    }

    /// <summary>Khách vừa ngồi, chưa gọi món.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> KhachVao(int id, CancellationToken ct)
    {
        var (ban, se) = await TableAsync(id, ct);
        if (ban == null || se == null) return NotFound();
        await PosTableBoard.SeatAsync(_db, id, DateTime.Now, ct);
        return Json(new { ok = true });
    }

    /// <summary>Khách đã về, bàn trống trở lại.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DonBan(int id, CancellationToken ct)
    {
        var (ban, se) = await TableAsync(id, ct);
        return ban == null || se == null ? NotFound() : Ket(await PosTableBoard.ClearAsync(_db, id, DateTime.Today, ct));
    }

    private JsonResult Ket<T>(ServiceResult<T> r, string? url = null) => Json(new { ok = r.Ok, error = r.Error, url });

    // ---------- Tạo bàn & mã QR (chủ đầu tư, quản lý quán) ----------

    [HttpGet]
    public async Task<IActionResult> QuanLy(int tram, int? quan, CancellationToken ct)
    {
        var se = await ConfigurableAsync(tram, quan, ct);
        if (se == null) return Forbid();
        return View(new TableSetupViewModel { Seller = se, Ban = await PosTableBoard.TablesAsync(_db, tram, quan, ct), Sellers = await _access.SellersAsync(ct) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TaoNhieu(int tram, int? quan, string? tienTo, int tu, int den, string? khuVuc, CancellationToken ct)
    {
        var se = await ConfigurableAsync(tram, quan, ct);
        if (se == null) return Forbid();
        var back = RedirectToAction(nameof(QuanLy), new { tram, quan });
        var names = PosTableRules.Names(tienTo, tu, den);
        if (names.Count == 0)
        {
            TempData["Error"] = $"Số bàn chưa đúng. Nhập từ số nhỏ đến số lớn, tối đa {PosTableRules.MaxBan} bàn.";
            return back;
        }
        var co = await PosTableBoard.TablesAsync(_db, tram, quan, ct);
        var daCo = co.Select(t => t.Ten).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var moi = names.Where(n => !daCo.Contains(n)).ToList();
        if (co.Count + moi.Count > PosTableRules.MaxBan)
        {
            TempData["Error"] = $"Mỗi quầy / quán có tối đa {PosTableRules.MaxBan} bàn (đang có {co.Count}).";
            return back;
        }
        var thuTu = co.Count == 0 ? 0 : co.Max(t => t.ThuTu);
        foreach (var n in moi)
            _db.PosTables.Add(new PosTable
            {
                TenantId = Tid, StationId = tram, ShopId = quan, Ten = n, ThuTu = ++thuTu, Ma = PosTableRules.NewCode(),
                KhuVuc = PosTableRules.Clean(khuVuc, PosTableRules.MaxKhuVuc),
            });
        if (moi.Count > 0) _audit.Add("Tạo bàn gọi món", $"{se.Ten}: {moi.Count} bàn ({moi[0]} – {moi[^1]})");
        await _db.SaveChangesAsync(ct);
        TempData[moi.Count > 0 ? "Success" : "Error"] = moi.Count == 0 ? "Các bàn này đã có sẵn."
            : $"Đã tạo {moi.Count} bàn{(moi.Count < names.Count ? $" (bỏ qua {names.Count - moi.Count} bàn đã có)" : "")}. Bấm \"In mã QR\" để in dán lên bàn.";
        return back;
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Luu(TableForm f, CancellationToken ct)
    {
        var ban = await ConfigurableTableAsync(f.Id, ct);
        if (ban == null) return NotFound();
        var ten = PosTableRules.Clean(f.Ten, PosTableRules.MaxTen);
        var trung = ten != null && (await PosTableBoard.TablesAsync(_db, ban.StationId, ban.ShopId, ct))
            .Any(t => t.Id != ban.Id && string.Equals(t.Ten, ten, StringComparison.CurrentCultureIgnoreCase));
        if (!ModelState.IsValid || ten == null || trung)
            TempData["Error"] = trung ? $"Đã có \"{ten}\" rồi. Chọn tên khác." : "Tên bàn chưa hợp lệ (tối đa 30 ký tự).";
        else
        {
            ban.Ten = ten;
            ban.KhuVuc = PosTableRules.Clean(f.KhuVuc, PosTableRules.MaxKhuVuc);
            await _db.SaveChangesAsync(ct);
            TempData["Success"] = $"Đã lưu {ten}.";
        }
        return RedirectToAction(nameof(QuanLy), new { tram = ban.StationId, quan = ban.ShopId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Xoa(int id, CancellationToken ct)
    {
        var ban = await ConfigurableTableAsync(id, ct);
        if (ban == null) return NotFound();
        if (await _db.PosOrders.AnyAsync(o => o.TableId == id && o.TrangThai == PosOrderStatus.ChoThanhToan && o.TaoLuc >= DateTime.Today.AddDays(-1), ct))
            TempData["Error"] = $"{ban.Ten} còn đơn chưa thu tiền. Thu hoặc hủy đơn trước rồi xóa bàn.";
        else
        {
            ban.DangDung = false;
            _audit.Add("Xóa bàn gọi món", ban.Ten);
            await _db.SaveChangesAsync(ct);
            TempData["Success"] = $"Đã xóa {ban.Ten}. Mã QR của bàn này không dùng được nữa.";
        }
        return RedirectToAction(nameof(QuanLy), new { tram = ban.StationId, quan = ban.ShopId });
    }

    /// <summary>Đổi mã QR (khi mã cũ bị chụp lại, đặt đơn phá).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DoiMa(int id, CancellationToken ct)
    {
        var ban = await ConfigurableTableAsync(id, ct);
        if (ban == null) return NotFound();
        ban.Ma = PosTableRules.NewCode();
        _audit.Add("Đổi mã QR bàn", ban.Ten);
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Đã đổi mã QR của {ban.Ten}. Nhớ in và dán lại mã mới.";
        return RedirectToAction(nameof(QuanLy), new { tram = ban.StationId, quan = ban.ShopId });
    }

    /// <summary>Tờ A4 mã QR các bàn (hoặc một bàn) để cắt dán.</summary>
    [HttpGet]
    public async Task<IActionResult> InQr(int tram, int? quan, int? ban, CancellationToken ct)
    {
        var se = await ConfigurableAsync(tram, quan, ct);
        if (se == null) return Forbid();
        var tables = (await PosTableBoard.TablesAsync(_db, tram, quan, ct)).Where(t => ban == null || t.Id == ban).ToList();
        return View(new TableQrViewModel
        {
            Seller = se,
            LogoUrl = se.LogoUrl,
            MauThuongHieu = await _db.Tenants.Where(t => t.Id == Tid).Select(t => t.MauThuongHieu).FirstOrDefaultAsync(ct),
            Qrs = tables.Select(t => new TableQr(t, QrImage.DataUri(_site.Url("/goi-mon/ban/" + t.Ma), 8))).ToList(),
        });
    }

    // ---------- Kiểm quyền ----------

    private async Task<(PosTable? Ban, PosSeller? Seller)> TableAsync(int id, CancellationToken ct)
    {
        var ban = await _db.PosTables.FirstOrDefaultAsync(t => t.Id == id && t.DangDung, ct);
        return ban == null ? (null, null) : (ban, await _access.FindAsync(ban.StationId, ban.ShopId, ct));
    }

    private async Task<PosOrder?> OrderAsync(long id, CancellationToken ct)
    {
        var o = await _db.PosOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return o != null && await _access.FindAsync(o.StationId, o.ShopId, ct) != null ? o : null;
    }

    private async Task<PosSeller?> ConfigurableAsync(int tram, int? quan, CancellationToken ct) =>
        await _access.CanConfigureAsync(quan, ct) ? await _access.FindAsync(tram, quan, ct) : null;

    private async Task<PosTable?> ConfigurableTableAsync(int id, CancellationToken ct)
    {
        var (ban, se) = await TableAsync(id, ct);
        return ban != null && se != null && await _access.CanConfigureAsync(ban.ShopId, ct) ? ban : null;
    }
}
