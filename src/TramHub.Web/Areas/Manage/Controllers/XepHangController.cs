using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public sealed class XepHangManageViewModel
{
    public LeaderboardMode CheDo { get; init; }
    public string? GiaiThuong { get; init; }
    public DateTime Thang { get; init; }
    public IReadOnlyList<LeaderEntry> Bang { get; init; } = [];
    public int PhieuDangCho { get; init; }
}

/// <summary>Bảng xếp hạng khách sạc nhiều theo tháng: chủ đầu tư bật / tắt, ghi giải thưởng, xem SĐT để trao giải.</summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu), RequireModule(SourceModule.Loyalty)]
public class XepHangController : Controller
{
    public const int SoThangXem = 12;
    public const int SoDong = 20;

    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;

    public XepHangController(AppDbContext db, AuditWriter audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<IActionResult> Index(string? thang, CancellationToken ct)
    {
        var t = await _db.Tenants.AsNoTracking().FirstAsync(x => x.Id == _db.CurrentTenantId, ct);
        var m = LeaderboardRules.ParseThang(thang, DateTime.Today, SoThangXem);
        // Đang tắt thì chủ trạm vẫn xem trước được bảng trước khi bật.
        var mode = t.BangXepHang == LeaderboardMode.Tat ? LeaderboardMode.KhongDoiXe : t.BangXepHang;
        return View(new XepHangManageViewModel
        {
            CheDo = t.BangXepHang, GiaiThuong = t.GiaiThuongXepHang, Thang = m,
            Bang = await Leaderboard.LoadAsync(_db, t.Id, mode, m, ct),
            PhieuDangCho = await Leaderboard.PendingAsync(_db, m, ct),
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Luu(LeaderboardMode cheDo, [StringLength(LeaderboardRules.GiaiThuongToiDa)] string? giaiThuong)
    {
        if (!Enum.IsDefined(cheDo)) return BadRequest();
        if (!ModelState.IsValid)
        {
            TempData["Error"] = $"Giải thưởng tối đa {LeaderboardRules.GiaiThuongToiDa} ký tự.";
            return RedirectToAction(nameof(Index));
        }
        var t = await _db.Tenants.FirstAsync(x => x.Id == _db.CurrentTenantId);
        t.BangXepHang = cheDo;
        t.GiaiThuongXepHang = string.IsNullOrWhiteSpace(giaiThuong) ? null : giaiThuong.Trim();
        _audit.Add("Đổi bảng xếp hạng", (cheDo switch { LeaderboardMode.Tat => "Tắt", LeaderboardMode.TatCa => "Bật, tính cả tài xế doanh nghiệp", _ => "Bật, không tính tài xế doanh nghiệp" })
            + (t.GiaiThuongXepHang == null ? "" : " · " + t.GiaiThuongXepHang));
        await _db.SaveChangesAsync();
        TempData["Success"] = cheDo == LeaderboardMode.Tat ? "Đã tắt bảng xếp hạng. Khách không còn thấy." : "Đã lưu. Khách thấy bảng xếp hạng trong ví điểm và Zalo.";
        return RedirectToAction(nameof(Index));
    }
}
