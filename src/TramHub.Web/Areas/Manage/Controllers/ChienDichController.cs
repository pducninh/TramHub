using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class ChienDichViewModel
{
    public bool CoOa { get; set; }
    public bool DaGuiHomNay { get; set; }
    public Dictionary<CampaignAudience, CampaignAudienceCount> Dem { get; set; } = new();
    public List<ZaloCampaign> LichSu { get; set; } = new();
    public string TenChuDauTu { get; set; } = "";
    public string? LinkDoiQua { get; set; }
}

/// <summary>Chiến dịch nhắn Zalo chăm sóc khách (chủ đầu tư; tối đa 1 chiến dịch / ngày).</summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu), RequireModule(SourceModule.Loyalty)]
public class ChienDichController : Controller
{
    private readonly AppDbContext _db;
    private readonly AuditWriter _audit;
    private readonly SiteOptions _site;

    public ChienDichController(AppDbContext db, AuditWriter audit, SiteOptions site)
    {
        _db = db;
        _audit = audit;
        _site = site;
    }

    private async Task<Tenant> TenantAsync(CancellationToken ct) =>
        await _db.Tenants.AsNoTracking().FirstAsync(t => t.Id == _db.CurrentTenantId, ct);

    private string? LinkFor(Tenant t) => string.IsNullOrWhiteSpace(t.Slug) ? null : _site.Url($"/s/{t.Slug}/rewards");

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var t = await TenantAsync(ct);
        var now = DateTime.Now;
        var vm = new ChienDichViewModel
        {
            TenChuDauTu = t.Ten,
            LinkDoiQua = LinkFor(t),
            LichSu = await _db.ZaloCampaigns.AsNoTracking().OrderByDescending(c => c.TaoLuc).Take(30).ToListAsync(ct),
        };
        vm.DaGuiHomNay = !CampaignRules.CanSend(vm.LichSu.FirstOrDefault()?.TaoLuc, now);
        foreach (var a in Enum.GetValues<CampaignAudience>())
        {
            var (ids, quaHan, coOa) = await ZaloCampaigns.AudienceAsync(_db, t.Id, a, now, ct);
            vm.CoOa = coOa;
            vm.Dem[a] = new CampaignAudienceCount(ids.Count, quaHan, coOa);
        }
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Gui(CampaignAudience doiTuong, string? noiDung, bool kemLink, CancellationToken ct)
    {
        var now = DateTime.Now;
        var text = noiDung?.Trim();
        var last = await _db.ZaloCampaigns.OrderByDescending(c => c.TaoLuc).Select(c => (DateTime?)c.TaoLuc).FirstOrDefaultAsync(ct);
        if (!Enum.IsDefined(doiTuong)) return BadRequest();
        if (string.IsNullOrEmpty(text) || text.Length < 10)
            TempData["Error"] = "Nội dung tin cần ít nhất 10 ký tự.";
        else if (text.Length > CampaignRules.MaxNoiDung)
            TempData["Error"] = $"Nội dung tối đa {CampaignRules.MaxNoiDung} ký tự để khách đọc trọn trên một màn hình.";
        else if (!CampaignRules.CanSend(last, now))
            TempData["Error"] = "Hôm nay đã gửi một chiến dịch. Mai bạn gửi tiếp nhé — gửi dày khách dễ bỏ quan tâm OA.";
        else
        {
            var t = await TenantAsync(ct);
            var c = await ZaloCampaigns.SendAsync(_db, new ZaloCampaign
            {
                TenantId = t.Id, DoiTuong = doiTuong, NoiDung = text, KemLinkDoiQua = kemLink, NguoiTao = User.Identity?.Name,
            }, t.Ten, LinkFor(t), now, ct);
            if (c.SoNguoiNhan > 0)
            {
                _audit.Add("Gửi chiến dịch Zalo", $"{CampaignRules.Label(doiTuong)} · {c.SoNguoiNhan} người nhận");
                await _db.SaveChangesAsync(ct);
            }
            if (c.SoNguoiNhan == 0) TempData["Error"] = "Không có khách nào trong nhóm này còn nhận được tin (khách cần nhắn OA trong 7 ngày gần đây).";
            else TempData["Success"] = $"Đã xếp hàng gửi {c.SoNguoiNhan} tin. Tin sẽ đi trong vài phút.";
        }
        return RedirectToAction(nameof(Index));
    }
}
