using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared.Text;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Infrastructure.Shared.Discovery;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Controllers;

/// <summary>
/// Thể lệ tích điểm của từng chủ đầu tư: /the-le/{slug} (điện thoại) và /the-le/{slug}/in (A4, có QR).
/// Tự dựng từ cấu hình (<see cref="ProgramTerms"/>), hai bản dùng chung nội dung _NoiDung.cshtml.
/// </summary>
[AllowAnonymous]
public class TheLeController : Controller
{
    private readonly SystemDbFactory _dbf;
    private readonly IStationDirectory _directory;

    public TheLeController(SystemDbFactory dbf, IStationDirectory directory)
    {
        _dbf = dbf;
        _directory = directory;
    }

    [HttpGet("/the-le/{slug}"), EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> Index(string slug, CancellationToken ct) => await LoadAsync(slug, ct) is { } vm ? View(vm) : NotFound();

    [HttpGet("/the-le/{slug}/in"), EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> In(string slug, CancellationToken ct) => await LoadAsync(slug, ct) is { } vm ? View(vm) : NotFound();

    private async Task<TheLeViewModel?> LoadAsync(string slug, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var d = await ProgramTermsQueries.LoadAsync(db, TextNormalizer.Slug(slug), await _directory.AllAsync(ct), DateTime.Now, ct);
        if (d == null) return null;
        var t = d.ChuDauTu;
        var oa = await ZaloOaResolver.ForTenantAsync(db, t.Id, ct);
        var coZalo = ZaloOaResolver.IsConnected(oa);
        return new TheLeViewModel
        {
            TenChuDauTu = t.Ten,
            Slug = t.Slug!,
            MauThuongHieu = t.MauThuongHieu,
            Tram = d.Tram,
            MucDiem = d.MucDiem,
            Qua = d.Qua,
            TamNgungDoiQua = d.TamNgungDoiQua,
            NoiNhanQua = await RewardPlaces.LoadAsync(db, d.Qua.Select(q => q.QuanId), ct),
            TenOa = coZalo ? oa!.Ten : null,
            LinkZalo = coZalo ? "https://zalo.me/" + oa!.OaId : null,
            Muc = ProgramTerms.Sections(new ProgramTermsInput
            {
                HanDiemThang = t.HanDiemThang,
                ThuongGioiThieu = d.TamNgungDoiQua ? null : t.ThuongGioiThieuDiem,
                ThuongKichHoat = d.TamNgungDoiQua ? null : t.ThuongKichHoatDiem,
                ThuongLienKetZalo = d.TamNgungDoiQua ? null : t.ThuongLienKetZaloDiem,
                CoZalo = coZalo,
                CoQua = d.Qua.Count > 0,
                XepHang = t.BangXepHang,
                GiaiThuongXepHang = t.GiaiThuongXepHang,
            }),
        };
    }
}
