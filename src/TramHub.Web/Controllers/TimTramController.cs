using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Discovery;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared.Discovery;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Controllers;

/// <summary>
/// Tìm trạm công khai trên tramhub.vn: /tram (trang tìm), /tram/tim (JSON cho bản đồ), /tram/{mã} (trang trạm).
/// Dữ liệu CHỈ lấy qua IStationDirectory.
/// </summary>
[AllowAnonymous, Route("tram")]
public class TimTramController : Controller
{
    private readonly IStationDirectory _directory;
    private readonly SystemDbFactory _dbf;
    private readonly StationBusyQueries _busy;

    public TimTramController(IStationDirectory directory, SystemDbFactory dbf, StationBusyQueries busy)
    {
        _directory = directory;
        _dbf = dbf;
        _busy = busy;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, string? tinh, StationService? dv, int ti, CancellationToken ct)
    {
        var all = await _directory.AllAsync(ct);
        var query = BuildQuery(q, tinh, dv, ti, null, null, null, 100);
        return View(new TimTramViewModel
        {
            Q = query.Q,
            Tinh = query.TinhThanh,
            Dv = query.DichVu,
            KetQua = StationDirectoryRules.Search(all, query),
            TheoTinh = ProvinceStats.Of(all),
            TongSoTram = all.Count,
        });
    }

    /// <summary>JSON cho bộ tìm trạm (bản đồ + danh sách). lat/lng = vị trí người dùng (Gần tôi), r = bán kính km.</summary>
    [HttpGet("tim"), EnableRateLimiting(RateLimits.Public)]
    [ResponseCache(Duration = 30, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> Tim(string? q, string? tinh, StationService? dv, int ti,
        double? lat, double? lng, double? r, int take = 50, CancellationToken ct = default)
    {
        var all = await _directory.AllAsync(ct);
        var hits = StationDirectoryRules.Search(all, BuildQuery(q, tinh, dv, ti, lat, lng, r, take));
        return Json(new
        {
            tongSoTram = all.Count,
            items = hits.Select(h => StationJson.From(h, ma => Url.Content("~/tram/" + Uri.EscapeDataString(ma)))),
        });
    }

    [HttpGet("{maTram}")]
    public async Task<IActionResult> ChiTiet(string maTram, CancellationToken ct)
    {
        var st = await _directory.FindAsync(maTram, ct);
        if (st == null) return View("KhongThay");
        if (!string.Equals(st.MaTram, maTram, StringComparison.Ordinal))
            return RedirectPermanent("~/tram/" + Uri.EscapeDataString(st.MaTram));

        var all = await _directory.AllAsync(ct);
        IReadOnlyList<StationHit> nearby = st.ViTri is GeoPoint p
            ? StationDirectoryRules.Search(all.Where(x => x.Id != st.Id), new StationSearchQuery { GanToi = p, BanKinhKm = 50, Take = 3 })
            : [];

        var qua = new List<Core.Loyalty.Reward>();
        var khungGio = new List<Core.Loyalty.PointRateRule>();
        string? theLe = null;
        if (st.DichVu.Contains(StationService.TichDiem))
        {
            await using var db = _dbf.Create();
            qua = await LoyaltyCatalog.OpenRewards(db, st.TenantId).Take(12).ToListAsync(ct);
            khungGio = await db.PointRateRules.AsNoTracking().ConHien(DateTime.Today)
                .Where(r => r.TenantId == st.TenantId && r.DangBat && r.DiemMoiKwh > 0 && (r.StationId == null || r.StationId == st.Id))
                .OrderBy(r => r.TuGio)
                .ToListAsync(ct);
            theLe = TheLeViewModel.Link((await ProgramTermsQueries.SlugsAsync(db, st.TenantId, ct)).FirstOrDefault());
        }
        await using var rdb = _dbf.Create();
        var stars = await rdb.StationReviews.AsNoTracking().Where(r => r.StationId == st.Id).Select(r => r.SoSao).ToListAsync(ct);
        var (tb, sl) = ReviewRules.Summary(stars);
        var reviews = (await rdb.StationReviews.AsNoTracking().Where(r => r.StationId == st.Id && !r.An)
                .OrderByDescending(r => r.SuaLuc ?? r.TaoLuc).Take(10)
                .Join(rdb.Customers, r => r.CustomerId, c => c.Id, (r, c) => new { r, c.HoTen, c.SoDienThoai })
                .ToListAsync(ct))
            .Select(x => new PublicReview(ReviewRules.PublicName(x.HoTen, x.SoDienThoai), x.r.SoSao, x.r.NhanXet, x.r.SuaLuc ?? x.r.TaoLuc, x.r.PhanHoi))
            .OrderByDescending(x => x.Ngay)
            .ToList();
        var doDong = await _busy.LoadAsync(st.Id, ct);
        return View(new TramCongKhaiViewModel
        {
            Tram = st, Qua = qua, GanDo = nearby, KhungGio = khungGio, UrlTheLe = theLe,
            DanhGia = reviews, DiemTrungBinh = sl >= ReviewRules.ToiThieuDeHien ? tb : 0, SoDanhGia = sl,
            DoDong = doDong,
        });
    }

    private static StationSearchQuery BuildQuery(string? q, string? tinh, StationService? dv, int ti,
        double? lat, double? lng, double? r, int take) => new()
    {
        Q = string.IsNullOrWhiteSpace(q) ? null : q.Trim()[..Math.Min(q.Trim().Length, 100)],
        TinhThanh = Provinces.Normalize(tinh),
        DichVu = dv is StationService s && Enum.IsDefined(s) ? s : null,
        TienIch = (StationAmenity)ti & StationAmenities.Combine(StationAmenities.All.Select(a => a.Value)),
        GanToi = GeoPoint.From(lat, lng),
        BanKinhKm = r is > 0 and <= 500 ? r : null,
        Take = take,
    };
}
