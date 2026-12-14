using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.CarWash;
using TramHub.Core.Loyalty;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class BaoCaoChuoiViewModel
{
    public ChainReportResult Report { get; set; } = null!;
    public DateTime Thang { get; set; }
    public int SoThang { get; set; }
}

/// <summary>
/// Báo cáo hợp nhất cho chuỗi: mọi trạm × mọi dịch vụ trên một trang, so với kỳ trước, gom theo tỉnh, cảnh báo, xuất Excel.
/// Gom số liệu ở đây (gốc ghép) vì cần đọc nhiều module; quy tắc tính ở <see cref="ChainReport"/>.
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.ChuDauTu), RequireFeature(PlanFeature.ThongKeLoiNhuan)]
public class BaoCaoChuoiController : Controller
{
    private readonly AppDbContext _db;

    public BaoCaoChuoiController(AppDbContext db) => _db = db;

    private static DateTime ParseMonth(string? thang)
    {
        var m = DateTime.TryParseExact(thang, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var x) ? x : DateTime.Today;
        var max = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        m = new DateTime(m.Year, m.Month, 1);
        return m > max ? max : m;
    }

    private async Task<(ChainReportResult Report, DateTime Thang, int SoThang)> BuildAsync(string? thang, int soThang, CancellationToken ct)
    {
        var m = ParseMonth(thang);
        if (!ChainReport.KyThang.Contains(soThang)) soThang = 1;
        var (tu, den, tuTruoc) = ChainReport.Period(m, soThang);
        var trams = await _db.Stations.AsNoTracking().OrderBy(s => s.TenTram).ToListAsync(ct);
        var ky = await ChainMetrics.LoadAsync(_db, trams, tu, den, true, ct);
        var truoc = await ChainMetrics.LoadAsync(_db, trams, tuTruoc, tu, false, ct);
        var report = ChainReport.Build(tu, den, tuTruoc, ky, await CashAsync(tu, den, ct), truoc, await CashAsync(tuTruoc, tu, ct));
        return (report, m, soThang);
    }

    private Task<List<CashEntry>> CashAsync(DateTime from, DateTime to, CancellationToken ct) =>
        _db.CashEntries.AsNoTracking().Where(x => x.Ngay >= from && x.Ngay < to).ToListAsync(ct);


    public async Task<IActionResult> Index(string? thang, int soThang = 1, CancellationToken ct = default)
    {
        var (r, m, n) = await BuildAsync(thang, soThang, ct);
        return View(new BaoCaoChuoiViewModel { Report = r, Thang = m, SoThang = n });
    }

    public async Task<IActionResult> Excel(string? thang, int soThang = 1, CancellationToken ct = default)
    {
        var (r, m, n) = await BuildAsync(thang, soThang, ct);
        var ten = await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.Ten).FirstOrDefaultAsync(ct);
        return File(ChainReport.ToExcel(r, ten), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"bao-cao-hop-nhat-{m:yyyy-MM}-{n}thang.xlsx");
    }
}
