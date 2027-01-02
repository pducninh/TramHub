using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public sealed class EInvoiceListViewModel
{
    public List<PosPlace> Places { get; init; } = [];
    public PosPlace Place { get; init; } = null!;
    public PosEInvoiceConfig? Config { get; init; }
    public DateTime Ngay { get; init; }
    public bool ChiCanXem { get; init; }
    public int SoCanXem { get; init; }
    public List<PosEInvoice> Items { get; init; } = [];
    public List<PosOrder> ChuaXuat { get; init; } = [];
}

public sealed class EInvoiceSettingsViewModel
{
    public List<PosPlace> Places { get; init; } = [];
    public PosPlace Place { get; init; } = null!;
    public PosEInvoiceConfig? Config { get; init; }
    public List<EInvoiceAccount> TaiKhoan { get; init; } = [];
    public string? Loi { get; init; }
}

public class EInvoiceForm
{
    public int? Quan { get; set; }
    /// <summary>"{tài khoản}|{mẫu số}|{ký hiệu}".</summary>
    public string? Mau { get; set; }
    public int ThueSuat { get; set; } = 8;
    public bool TuXuat { get; set; }
    public bool DangBat { get; set; }
}

/// <summary>
/// Hóa đơn điện tử bán hàng: kết nối SePay eInvoice, danh sách đã xuất / lỗi / chưa xuất. Người đứng tên: chủ trạm (quầy và quán của
/// chủ trạm) hoặc từng quán chủ khác (<see cref="PosEInvoiceRules.SellerShopId"/>). Nhân viên bán hàng chỉ xuất từng đơn ở trang thu tiền.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos)]
public class HoaDonDienTuController : Controller
{
    private readonly AppDbContext _db;
    private readonly PosAccess _access;
    private readonly AuditWriter _audit;
    private readonly SePayEInvoiceClient _api;
    private readonly EInvoiceSecretProtector _secrets;

    public HoaDonDienTuController(AppDbContext db, PosAccess access, AuditWriter audit, SePayEInvoiceClient api, EInvoiceSecretProtector secrets)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _api = api;
        _secrets = secrets;
    }

    private int Tid => _db.CurrentTenantId ?? 0;

    /// <summary>Người đứng tên hóa đơn mà người này được quản lý: chủ trạm và các quán chủ khác.</summary>
    private async Task<List<PosPlace>> PlacesAsync(CancellationToken ct)
    {
        var rieng = (await _db.PosShops.Where(s => !s.LaCuaChuTram).Select(s => s.Id).ToListAsync(ct)).ToHashSet();
        return (await _access.PlacesAsync(ct)).Where(p => p.Quan == null || rieng.Contains(p.Quan.Value))
            .Select(p => p.Quan == null ? new PosPlace(null, "Chủ trạm (quầy và quán của trạm)") : p).ToList();
    }

    private async Task<PosPlace?> PlaceAsync(int? quan, CancellationToken ct) => (await PlacesAsync(ct)).FirstOrDefault(p => p.Quan == quan);

    private IQueryable<PosOrder> PaidOf(int? quan) => _db.PosOrders.Where(o => o.TrangThai == PosOrderStatus.DaThanhToan && o.TongTien > 0
        && (quan == null ? o.ShopId == null || o.Shop!.LaCuaChuTram : o.ShopId == quan));

    private IQueryable<PosOrder> MissingOn(int? quan, DateTime ngay) => PaidOf(quan)
        .Where(o => o.ThanhToanLuc >= ngay && o.ThanhToanLuc < ngay.AddDays(1) && !_db.PosEInvoices.Any(h => h.OrderId == o.Id));

    private static DateTime Ngay(string? s) => DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : DateTime.Today;

    public async Task<IActionResult> Index(int? quan, string? ngay, bool canXem = false, CancellationToken ct = default)
    {
        var places = await PlacesAsync(ct);
        if (places.Count == 0) return View("ChuTramLo");
        var place = places.FirstOrDefault(p => p.Quan == quan) ?? places[0];
        var c = await _db.PosEInvoiceConfigs.AsNoTracking().FirstOrDefaultAsync(x => x.ShopId == place.Quan, ct);
        if (c == null) return RedirectToAction(nameof(CaiDat), new { quan = place.Quan });
        var d = Ngay(ngay);
        var all = _db.PosEInvoices.AsNoTracking().Where(h => h.ShopId == place.Quan);
        var can = all.Where(h => h.TrangThai == PosEInvoiceStatus.Loi || h.TrangThai == PosEInvoiceStatus.CanKiemTra
            || (h.TrangThai == PosEInvoiceStatus.DaXuat && h.Order!.TrangThai == PosOrderStatus.DaHuy));
        return View(new EInvoiceListViewModel
        {
            Places = places, Place = place, Config = c, Ngay = d, ChiCanXem = canXem, SoCanXem = await can.CountAsync(ct),
            Items = await (canXem ? can : all.Where(h => h.Order!.ThanhToanLuc >= d && h.Order.ThanhToanLuc < d.AddDays(1))).Include(h => h.Order)
                .OrderByDescending(h => h.Id).Take(300).ToListAsync(ct),
            ChuaXuat = canXem ? [] : await MissingOn(place.Quan, d).AsNoTracking().OrderBy(o => o.Id).Take(300).ToListAsync(ct),
        });
    }

    /// <summary>Xuất mọi hóa đơn đã thu trong ngày mà chưa có hóa đơn điện tử (người mua = khách lẻ).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> XuatHet(int? quan, string? ngay, CancellationToken ct)
    {
        if (await PlaceAsync(quan, ct) == null) return Forbid();
        var d = Ngay(ngay);
        var ids = await MissingOn(quan, d).OrderBy(o => o.Id).Take(300).Select(o => o.Id).ToListAsync(ct);
        int xong = 0;
        string? loi = null;
        foreach (var id in ids)
        {
            var r = await PosEInvoiceService.QueueAsync(_db, id, null, ct);
            if (r.Ok) xong++; else loi = r.Error;
        }
        _audit.Add("Xuất hóa đơn điện tử hàng loạt", $"{d:dd/MM/yyyy} – {xong} hóa đơn");
        await _db.SaveChangesAsync(ct);
        TempData[loi == null ? "Success" : "Error"] = loi == null ? $"Đang gửi {xong} hóa đơn. Tải lại trang sau ít phút để xem kết quả." : $"Đã gửi {xong} hóa đơn, còn lại chưa gửi được: {loi}";
        return RedirectToAction(nameof(Index), new { quan, ngay = d.ToString("yyyy-MM-dd") });
    }

    // ---------- Một hóa đơn (nhân viên bán hàng cũng dùng, từ trang thu tiền) ----------

    /// <summary>Đơn thuộc quầy / quán người này được bán.</summary>
    private async Task<PosOrder?> OrderAsync(long id, CancellationToken ct)
    {
        var o = await _db.PosOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return o != null && (_access.LaChuTram || await _access.FindAsync(o.StationId, o.ShopId, ct) != null) ? o : null;
    }

    /// <summary>Xuất, sửa người mua hoặc gửi lại hóa đơn của một đơn đã thu.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Xuat(long don, string? nguoiMua, string? tenDonVi, string? maSoThue, string? diaChi, string? email, bool giuNguoiMua, CancellationToken ct)
    {
        if (await OrderAsync(don, ct) == null) return NotFound();
        var r = await PosEInvoiceService.QueueAsync(_db, don, giuNguoiMua ? null : new PosBuyer(nguoiMua, tenDonVi, maSoThue, diaChi, email), ct);
        TempData[r.Ok ? "Success" : "Error"] = r.Ok ? "Đang gửi hóa đơn điện tử. Tải lại trang sau khoảng một phút để xem kết quả." : r.Error;
        return RedirectToAction("ThanhToan", "BanHang", new { id = don }, "hoa-don-dien-tu");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> KiemTraLai(long id, CancellationToken ct)
    {
        var h = await _db.PosEInvoices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (h == null || await OrderAsync(h.OrderId, ct) == null) return NotFound();
        await PosEInvoiceService.RecheckAsync(_db, id, ct);
        TempData["Success"] = "Đang hỏi lại SePay. Tải lại trang sau khoảng một phút.";
        return RedirectToAction("ThanhToan", "BanHang", new { id = h.OrderId }, "hoa-don-dien-tu");
    }

    /// <summary>SePay đã trả lời là không có hóa đơn này → cho gửi lại. Chỉ người đứng tên hóa đơn.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChoGuiLai(long id, CancellationToken ct)
    {
        var h = await _db.PosEInvoices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (h == null) return NotFound();
        if (await PlaceAsync(h.ShopId, ct) == null) return Forbid();
        if (await PosEInvoiceService.AllowResendAsync(_db, id, ct))
        {
            _audit.Add("Cho gửi lại hóa đơn điện tử", $"{h.SoHoaDon} – SePay xác nhận chưa có hóa đơn");
            await _db.SaveChangesAsync(ct);
        }
        return RedirectToAction("ThanhToan", "BanHang", new { id = h.OrderId }, "hoa-don-dien-tu");
    }

    [HttpGet]
    public async Task<IActionResult> Pdf(long id, CancellationToken ct)
    {
        var h = await _db.PosEInvoices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (h == null || await OrderAsync(h.OrderId, ct) == null) return NotFound();
        var c = await _db.PosEInvoiceConfigs.AsNoTracking().FirstOrDefaultAsync(x => x.ShopId == h.ShopId, ct);
        var pdf = c == null || h.MaTheoDoi == null || c.ChayThu != h.ChayThu ? null : await _api.PdfAsync(c, h.MaTheoDoi, ct);
        if (pdf != null) return File(pdf, "application/pdf", $"hoa-don-{h.SoHddt ?? h.SoHoaDon}.pdf");
        if (h.PdfUrl != null) return Redirect(h.PdfUrl);
        TempData["Error"] = "Chưa tải được tệp hóa đơn từ SePay. Bạn thử lại sau ít phút.";
        return RedirectToAction("ThanhToan", "BanHang", new { id = h.OrderId }, "hoa-don-dien-tu");
    }

    // ---------- Cài đặt ----------

    [HttpGet]
    public async Task<IActionResult> CaiDat(int? quan, CancellationToken ct)
    {
        var places = await PlacesAsync(ct);
        if (places.Count == 0) return View("ChuTramLo");
        var place = places.FirstOrDefault(p => p.Quan == quan) ?? places[0];
        var c = await _db.PosEInvoiceConfigs.AsNoTracking().FirstOrDefaultAsync(x => x.ShopId == place.Quan, ct);
        var (tk, loi) = c == null ? ([], null) : await _api.AccountsAsync(c, ct);
        return View(new EInvoiceSettingsViewModel { Places = places, Place = place, Config = c, TaiKhoan = tk, Loi = loi });
    }

    /// <summary>Bước 1: nhập mã kết nối, hỏi SePay ngay rồi mới lưu. Để trống Secret = giữ mã cũ.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> KetNoi(int? quan, string? clientId, string? clientSecret, bool chayThu, CancellationToken ct)
    {
        if (await PlaceAsync(quan, ct) == null) return Forbid();
        var ve = RedirectToAction(nameof(CaiDat), new { quan });
        (clientId, clientSecret) = (clientId?.Trim(), clientSecret?.Trim());
        var c = await _db.PosEInvoiceConfigs.FirstOrDefaultAsync(x => x.ShopId == quan, ct);
        if (string.IsNullOrEmpty(clientId) || clientId.Length > 200 || clientSecret?.Length > 500 || (string.IsNullOrEmpty(clientSecret) && c == null))
        {
            TempData["Error"] = "Nhập đủ Client ID và Client Secret lấy ở SePay.";
            return ve;
        }
        if (c != null && (c.ClientId != clientId || c.ChayThu != chayThu) && await _db.PosEInvoices.AnyAsync(h => h.ShopId == quan
                && (h.TrangThai == PosEInvoiceStatus.DangGui || h.TrangThai == PosEInvoiceStatus.ChoKetQua || h.TrangThai == PosEInvoiceStatus.CanKiemTra), ct))
        {
            TempData["Error"] = "Còn hóa đơn đang phát hành hoặc cần kiểm tra ở kết nối cũ. Xử lý xong rồi hãy đổi.";
            return ve;
        }
        var thu = new PosEInvoiceConfig { ClientId = clientId, ChayThu = chayThu, SecretMaHoa = string.IsNullOrEmpty(clientSecret) ? c!.SecretMaHoa : _secrets.Protect(clientSecret) };
        var (_, loi) = await _api.AccountsAsync(thu, ct);
        if (loi != null)
        {
            TempData["Error"] = "Chưa kết nối được. " + loi;
            return ve;
        }
        if (c == null) _db.PosEInvoiceConfigs.Add(c = new PosEInvoiceConfig { TenantId = Tid, ShopId = quan });
        // Đổi tài khoản hoặc môi trường thì phải chọn lại mẫu hóa đơn.
        if (c.ClientId != clientId || c.ChayThu != chayThu) (c.DangBat, c.TaiKhoanId, c.NhaCungCap, c.MauSo, c.KyHieu) = (false, null, null, null, null);
        (c.ClientId, c.SecretMaHoa, c.ChayThu, c.LoiCuoi) = (clientId, thu.SecretMaHoa, chayThu, null);
        _audit.Add("Kết nối hóa đơn điện tử", $"{(quan == null ? "Chủ trạm" : $"Quán #{quan}")}{(chayThu ? " – chạy thử" : "")}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã kết nối SePay. Chọn mẫu hóa đơn rồi bật xuất hóa đơn.";
        return ve;
    }

    /// <summary>Bước 2: chọn mẫu, thuế suất, cách xuất.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Luu(EInvoiceForm f, CancellationToken ct)
    {
        if (await PlaceAsync(f.Quan, ct) == null) return Forbid();
        var ve = RedirectToAction(nameof(CaiDat), new { quan = f.Quan });
        var c = await _db.PosEInvoiceConfigs.FirstOrDefaultAsync(x => x.ShopId == f.Quan, ct);
        if (c == null) return ve;
        if (!PosEInvoiceRules.ThueSuat.Contains(f.ThueSuat)) f.ThueSuat = 8;
        if (!string.IsNullOrEmpty(f.Mau))
        {
            var (tk, loi) = await _api.AccountsAsync(c, ct);
            var p = f.Mau.Split('|');
            var t = p.Length == 3 ? tk.FirstOrDefault(x => x.Id == p[0]) : null;
            var m = t?.Mau.FirstOrDefault(x => x.MauSo == p[1] && x.KyHieu == p[2]);
            if (m == null)
            {
                TempData["Error"] = loi ?? "Mẫu hóa đơn này không còn ở SePay. Chọn lại.";
                return ve;
            }
            (c.TaiKhoanId, c.NhaCungCap, c.MauSo, c.KyHieu) = (t!.Id, t.NhaCungCap, m.MauSo, m.KyHieu);
        }
        if (f.DangBat && (c.TaiKhoanId == null || c.MauSo == null || c.KyHieu == null))
        {
            TempData["Error"] = "Chọn mẫu hóa đơn trước khi bật.";
            return ve;
        }
        (c.ThueSuat, c.TuXuat, c.DangBat, c.LoiCuoi) = (f.ThueSuat, f.TuXuat, f.DangBat, null);
        _audit.Add("Cài đặt hóa đơn điện tử", $"{(f.Quan == null ? "Chủ trạm" : $"Quán #{f.Quan}")} – mẫu {c.MauSo} {c.KyHieu} – {(c.DangBat ? c.TuXuat ? "tự xuất" : "xuất tay" : "tắt")}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã lưu cài đặt hóa đơn điện tử.";
        return ve;
    }
}
