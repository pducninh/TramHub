using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Text;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Controllers;

/// <summary>
/// Hướng dẫn công khai cho khách, từ lần sạc đầu đến lúc kích hoạt ví: /huong-dan (xem trên điện thoại) và
/// /huong-dan/in (2 trang A4, in hoặc lưu PDF). Hai bản cùng nội dung — đổi luồng gửi phiếu / kích hoạt thì sửa CẢ HAI.
/// Có ?t={slug chủ đầu tư} thì hiện thêm khung giờ ưu đãi, quà, màu và Zalo OA của chủ đầu tư đó.
/// </summary>
[AllowAnonymous]
public class HuongDanController : Controller
{
    private readonly SystemDbFactory _dbf;

    public HuongDanController(SystemDbFactory dbf) => _dbf = dbf;

    [HttpGet("/huong-dan"), EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> Index(string? t, CancellationToken ct) => View(await LoadAsync(t, ct));

    [HttpGet("/huong-dan/in"), EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> In(string? t, CancellationToken ct) => View(await LoadAsync(t, ct));

    /// <summary>Tài xế không có ứng dụng VinFast: xem trên điện thoại, và tờ A4 dán tại trạm. Hai bản cùng nội dung.</summary>
    [HttpGet("/huong-dan/tai-xe"), EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> TaiXe(string? tram, CancellationToken ct) => View(await LoadDriverAsync(tram, ct));

    [HttpGet("/huong-dan/tai-xe/in"), EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> TaiXeIn(string? tram, CancellationToken ct) => View(await LoadDriverAsync(tram, ct));

    private async Task<HuongDanTaiXeViewModel> LoadDriverAsync(string? maTram, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var ma = maTram?.Trim();
        var st = string.IsNullOrEmpty(ma) ? null : await db.Stations.AsNoTracking().Include(s => s.Tenant)
            .FirstOrDefaultAsync(s => s.MaTram == ma && s.DangHoatDong && s.Tenant!.DangHoatDong, ct);
        // Trạm chưa bật cách này thì hiện bản chung, không in QR dẫn tới trang không nhận ảnh.
        if (st != null && (!TenantModules.IsEnabled(st.Tenant!, SourceModule.Loyalty)
            || !await db.FleetCompanies.AnyAsync(c => c.TenantId == st.TenantId && c.DangHoatDong && c.ChoGuiAnhTru, ct))) st = null;
        if (st == null) return new HuongDanTaiXeViewModel();

        var oa = await ZaloOaResolver.ForTenantAsync(db, st.TenantId, ct);
        var coZalo = ZaloOaResolver.IsConnected(oa);
        return new HuongDanTaiXeViewModel
        {
            MaTram = st.MaTram,
            TenTram = st.TenTram,
            SoDienThoaiTram = st.SoDienThoai,
            MauThuongHieu = st.Tenant!.MauThuongHieu,
            TenOa = coZalo ? oa!.Ten : null,
            LinkZalo = coZalo ? "https://zalo.me/" + oa!.OaId : null,
            KhungGio = await db.PointRateRules.AsNoTracking().ConHien(DateTime.Today)
                .Where(r => r.TenantId == st.TenantId && r.DangBat && (r.StationId == null || r.StationId == st.Id))
                .OrderByDescending(r => r.DiemMoiKwh).Take(3).ToListAsync(ct),
            Qua = await db.Rewards.AsNoTracking()
                .Where(r => r.TenantId == st.TenantId && r.DangMo && (r.SoLuongCon == null || r.SoLuongCon > 0))
                .OrderBy(r => r.ThuTu).ThenBy(r => r.SoDiem).Take(4).ToListAsync(ct),
        };
    }

    private async Task<HuongDanViewModel> LoadAsync(string? t, CancellationToken ct)
    {
        await using var db = _dbf.Create();
        var slug = TextNormalizer.Slug(t);
        var tenant = string.IsNullOrEmpty(slug) ? null : await db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Slug == slug && x.DangHoatDong, ct);
        if (tenant != null && !TenantModules.IsEnabled(tenant, SourceModule.Loyalty)) tenant = null;

        var oa = tenant != null
            ? await ZaloOaResolver.ForTenantAsync(db, tenant.Id, ct)
            : await db.ZaloOas.AsNoTracking().FirstOrDefaultAsync(o => o.TenantId == null && o.DangBat, ct);
        var coZalo = ZaloOaResolver.IsConnected(oa);
        var tenOa = coZalo ? oa!.Ten : null;
        var linkZalo = coZalo ? "https://zalo.me/" + oa!.OaId : null;
        if (tenant == null) return new HuongDanViewModel { CoZalo = coZalo, TenOa = tenOa, LinkZalo = linkZalo };

        var rules = await db.PointRateRules.AsNoTracking().ConHien(DateTime.Today)
            .Where(r => r.TenantId == tenant.Id && r.DangBat)
            .OrderByDescending(r => r.DiemMoiKwh).ThenBy(r => r.TuGio)
            .ToListAsync(ct);
        var rewards = await db.Rewards.AsNoTracking()
            .Where(r => r.TenantId == tenant.Id && r.DangMo && (r.SoLuongCon == null || r.SoLuongCon > 0))
            .OrderBy(r => r.ThuTu).ThenBy(r => r.SoDiem)
            .Take(8)
            .ToListAsync(ct);

        return new HuongDanViewModel
        {
            TenChuDauTu = tenant.Ten,
            TenantSlug = tenant.Slug,
            UrlTheLe = TheLeViewModel.Link((await ProgramTermsQueries.SlugsAsync(db, tenant.Id, ct)).FirstOrDefault()),
            KhungGioUuDai = rules,
            Qua = rewards,
            UrlGuiPhieu = "/s/" + tenant.Slug,
            ZaloOaUrl = tenant.ZaloOaUrl,
            MauThuongHieu = tenant.MauThuongHieu,
            CoZalo = coZalo,
            TenOa = tenOa,
            LinkZalo = linkZalo,
        };
    }
}
