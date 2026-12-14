using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public record ReviewRow(StationReview Review, string TenKhach);

public class DanhGiaViewModel
{
    public List<ReviewRow> Items { get; set; } = new();
    public List<(Station Tram, double TrungBinh, int SoLuong)> TheoTram { get; set; } = new();
    public int? SoSao { get; set; }
}

/// <summary>Đánh giá trạm của khách: xem theo trạm (nhân viên theo trạm được gán), chủ đầu tư trả lời / ẩn.</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram)]
public class DanhGiaController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly AuditWriter _audit;

    public DanhGiaController(AppDbContext db, StationScope scope, AuditWriter audit)
    {
        _db = db;
        _scope = scope;
        _audit = audit;
    }

    public async Task<IActionResult> Index(int? soSao, CancellationToken ct)
    {
        var trams = await _scope.StationsAsync();
        var ids = trams.Select(t => t.Id).ToList();
        var all = await _db.StationReviews.AsNoTracking().Where(r => ids.Contains(r.StationId)).Include(r => r.Station)
            .OrderByDescending(r => r.SuaLuc ?? r.TaoLuc).Take(300).ToListAsync(ct);
        var cids = all.Select(r => r.CustomerId).Distinct().ToList();
        var names = await _db.Customers.AsNoTracking().Where(c => cids.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => ReviewRules.PublicName(c.HoTen, c.SoDienThoai), ct);
        return View(new DanhGiaViewModel
        {
            SoSao = soSao,
            Items = all.Where(r => soSao == null || r.SoSao == soSao)
                .Select(r => new ReviewRow(r, names.GetValueOrDefault(r.CustomerId, "Khách"))).ToList(),
            TheoTram = trams.Select(t =>
            {
                var (tb, sl) = ReviewRules.Summary(all.Where(r => r.StationId == t.Id).Select(r => r.SoSao));
                return (t, tb, sl);
            }).Where(x => x.Item3 > 0).ToList(),
        });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> PhanHoi(int id, string? noiDung, CancellationToken ct)
    {
        var r = await _db.StationReviews.FindAsync([id], ct);
        if (r == null) return NotFound();
        var text = noiDung?.Trim();
        r.PhanHoi = string.IsNullOrEmpty(text) ? null : text.Length > ReviewRules.MaxNhanXet ? text[..ReviewRules.MaxNhanXet] : text;
        r.PhanHoiLuc = r.PhanHoi == null ? null : DateTime.Now;
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = r.PhanHoi == null ? "Đã xóa phản hồi." : "Đã đăng phản hồi lên trang trạm.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Policy = Policies.ChuDauTu)]
    public async Task<IActionResult> AnHien(int id, CancellationToken ct)
    {
        var r = await _db.StationReviews.FindAsync([id], ct);
        if (r == null) return NotFound();
        r.An = !r.An;
        _audit.Add(r.An ? "Ẩn đánh giá trạm" : "Hiện lại đánh giá trạm", $"#{r.Id} – {r.SoSao} sao");
        await _db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Index));
    }
}
