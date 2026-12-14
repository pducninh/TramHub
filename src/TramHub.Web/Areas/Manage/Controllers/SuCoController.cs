using System.ComponentModel.DataAnnotations;
using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Areas.Manage.Controllers;

public class IncidentFormViewModel
{
    public IncidentKind Loai { get; set; } = IncidentKind.SuCo;
    [Required(ErrorMessage = "Vui lòng chọn trạm.")] public int? StationId { get; set; }
    [StringLength(100)] public string? Tru { get; set; }
    [Required(ErrorMessage = "Vui lòng ghi ngắn gọn sự cố."), StringLength(200)] public string TieuDe { get; set; } = string.Empty;
    [StringLength(1000)] public string? MoTa { get; set; }
    public IncidentSeverity MucDo { get; set; } = IncidentSeverity.TrungBinh;
    public DateTime? HenNgay { get; set; }
}

public class SuCoListViewModel
{
    public string Loc { get; set; } = "mo";
    public List<Incident> Items { get; set; } = new();
    public List<Station> Trams { get; set; } = new();
    public int SoMo { get; set; }
    public double? GioKhacPhucTB { get; set; }
    public IncidentFormViewModel Form { get; set; } = new();
}

/// <summary>Sự cố & bảo trì trụ: nhân viên báo từ điện thoại, sự cố nặng báo chủ đầu tư qua Zalo, xong việc ghi chi phí vào sổ chi.</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), AllowWhenReadOnly]
public class SuCoController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly AuditWriter _audit;
    private readonly ZaloOptions _zalo;

    public SuCoController(AppDbContext db, StationScope scope, AuditWriter audit, ZaloOptions zalo)
    {
        _db = db;
        _scope = scope;
        _audit = audit;
        _zalo = zalo;
    }

    private async Task<IQueryable<Incident>> ScopedAsync()
    {
        var allowed = await _scope.AllowedStationIdsAsync();
        var q = _db.Incidents.Include(i => i.Station).AsQueryable();
        return allowed == null ? q : q.Where(i => allowed.Contains(i.StationId));
    }

    public async Task<IActionResult> Index(string loc = "mo", CancellationToken ct = default)
    {
        var q = await ScopedAsync();
        var done = await q.AsNoTracking().Where(i => i.TrangThai == IncidentStatus.DaXong && i.XongLuc != null && i.BaoLuc >= DateTime.Today.AddDays(-90))
            .Select(i => new { i.BaoLuc, i.XongLuc }).ToListAsync(ct);
        var items = loc == "xong"
            ? await q.AsNoTracking().Where(i => i.TrangThai == IncidentStatus.DaXong).OrderByDescending(i => i.XongLuc).Take(100).ToListAsync(ct)
            : await q.AsNoTracking().Where(i => i.TrangThai != IncidentStatus.DaXong)
                .OrderByDescending(i => i.MucDo).ThenBy(i => i.HenNgay ?? i.BaoLuc).ToListAsync(ct);
        return View(new SuCoListViewModel
        {
            Loc = loc,
            Items = items,
            Trams = await _scope.StationsAsync(),
            SoMo = await q.CountAsync(i => i.TrangThai != IncidentStatus.DaXong, ct),
            GioKhacPhucTB = done.Count == 0 ? null : Math.Round(done.Average(i => (i.XongLuc!.Value - i.BaoLuc).TotalHours), 1),
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Bao([Bind(Prefix = "Form")] IncidentFormViewModel vm, CancellationToken ct)
    {
        var stations = await _scope.StationsAsync();
        var st = stations.FirstOrDefault(s => s.Id == vm.StationId);
        if (st == null) ModelState.AddModelError("Form.StationId", "Bạn không quản lý trạm này.");
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Distinct());
            return RedirectToAction(nameof(Index));
        }
        var i = new Incident
        {
            StationId = st!.Id,
            Loai = vm.Loai,
            Tru = Trim(vm.Tru),
            TieuDe = vm.TieuDe.Trim(),
            MoTa = Trim(vm.MoTa),
            MucDo = vm.Loai == IncidentKind.BaoTriDinhKy ? IncidentSeverity.Thap : vm.MucDo,
            HenNgay = vm.Loai == IncidentKind.BaoTriDinhKy ? vm.HenNgay?.Date : null,
            NguoiBao = User.Identity?.Name,
            BaoLuc = DateTime.Now,
        };
        _db.Incidents.Add(i);
        if (i.Loai == IncidentKind.SuCo && i.MucDo == IncidentSeverity.Cao)
            ZaloNotify.Owners(_db, st.TenantId, ZaloKinds.SuCo,
                $"🚨 {st.TenTram}: {i.TieuDe}{(i.Tru != null ? " (" + i.Tru + ")" : "")} — trụ không sạc được. Báo bởi {i.NguoiBao}. Xem: {_zalo.Url("/Manage/SuCo")}");
        _audit.Add(i.Loai == IncidentKind.SuCo ? "Báo sự cố" : "Lên lịch bảo trì", $"{st.TenTram}: {i.TieuDe}");
        TramHub.Infrastructure.Shared.Integrations.Webhooks.Enqueue(_db, st.TenantId, TramHub.Core.Shared.Integrations.WebhookEvents.SuCo, new
        {
            tramId = st.Id, maTram = st.MaTram, loai = i.Loai.ToString(), mucDo = i.MucDo.ToString(), tieuDe = i.TieuDe, tru = i.Tru, baoLuc = i.BaoLuc,
        });
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = i.Loai == IncidentKind.SuCo
            ? (i.MucDo == IncidentSeverity.Cao ? "Đã báo sự cố và nhắn Zalo cho chủ trạm." : "Đã ghi nhận sự cố.")
            : "Đã lên lịch bảo trì.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CapNhat(long id, IncidentStatus trangThai, string? ketQua, string? chiPhi, CancellationToken ct)
    {
        var i = await (await ScopedAsync()).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (i == null) return NotFound();
        if (i.TrangThai == IncidentStatus.DaXong)
        {
            TempData["Error"] = "Phiếu đã đóng.";
            return RedirectToAction(nameof(Index));
        }
        var now = DateTime.Now;
        i.TrangThai = trangThai;
        i.NguoiXuLy = User.Identity?.Name;
        i.KetQua = Trim(ketQua) ?? i.KetQua;
        i.XuLyLuc ??= now;
        if (trangThai == IncidentStatus.DaXong)
        {
            i.XongLuc = now;
            var digits = new string((chiPhi ?? "").Where(char.IsAsciiDigit).ToArray());
            if (decimal.TryParse(digits, out var tien) && tien > 0)
            {
                i.ChiPhi = tien;
                // Chi phí sửa chữa tự vào sổ chi của tháng.
                _db.CashEntries.Add(new CashEntry
                {
                    StationId = i.StationId, Ngay = now.Date, Loai = CashKind.Chi, DanhMuc = CashCategory.BaoTri,
                    SoTien = tien, GhiChu = Cut($"Sự cố #{i.Id}: {i.TieuDe}", 300), IncidentId = i.Id, NguoiTao = User.Identity?.Name,
                });
            }
        }
        _audit.Add("Cập nhật sự cố", $"#{i.Id} {i.TieuDe} → {Incidents.Label(trangThai)}{(i.ChiPhi > 0 ? $" · chi {i.ChiPhi:N0} đ" : "")}");
        await _db.SaveChangesAsync(ct);
        TempData["Success"] = trangThai == IncidentStatus.DaXong
            ? "Đã đóng phiếu." + (i.ChiPhi > 0 ? " Chi phí đã ghi vào sổ thu chi." : "")
            : "Đã cập nhật.";
        return RedirectToAction(nameof(Index));
    }

    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string Cut(string s, int n) => s.Length > n ? s[..n] : s;
}
