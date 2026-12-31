using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Loyalty;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;

namespace TramHub.Web.Controllers;

/// <summary>Tài xế xe dịch vụ không có ứng dụng VinFast (VD Xanh SM) gửi ảnh màn hình trụ — vào từ mã QR tại trạm.</summary>
[AllowAnonymous]
public class TaiXeController(DriverChargeService drivers, SystemDbFactory dbf) : Controller
{
    [HttpGet("/tai-xe/{maTram?}"), EnableRateLimiting(RateLimits.Public)]
    public async Task<IActionResult> Index(string? maTram, CancellationToken ct)
    {
        var st = await StationAsync(maTram, ct);
        return View(new TaiXeViewModel { MaTram = st?.MaTram, TenTram = st?.TenTram });
    }

    [HttpPost("/tai-xe/gui"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimits.Upload)]
    [RequestSizeLimit(ImageKinds.MaxBytes + 64 * 1024)]
    public async Task<IActionResult> Gui(string? maTram, string? soDienThoai, IFormFile? anh, CancellationToken ct)
    {
        var st = await StationAsync(maTram, ct);
        var vm = new TaiXeViewModel { MaTram = st?.MaTram, TenTram = st?.TenTram, SoDienThoai = soDienThoai };
        if (st == null) return View("Index", vm);
        if (anh == null || anh.Length == 0) return Loi(vm, "Vui lòng chụp màn hình trụ sạc.");
        if (anh.Length > ImageKinds.MaxBytes) return Loi(vm, "Ảnh quá lớn (tối đa 8 MB).");

        using var ms = new MemoryStream();
        await anh.CopyToAsync(ms, ct);
        var kq = await drivers.SubmitAsync(new DriverChargeSubmission { Phone = soDienThoai, StationId = st.Id, Image = ms.ToArray() }, ct);
        if (kq.Phieu is not { } p) return Loi(vm, kq.Loi!);
        TempData["KetQuaTaiXe"] = JsonSerializer.Serialize(new TaiXeKetQua(kq.TenTram!, p.Kwh, p.CanKiemTra, st.MaTram));
        return RedirectToAction(nameof(DaGui));
    }

    [HttpGet("/tai-xe/da-gui")]
    public IActionResult DaGui() =>
        TempData["KetQuaTaiXe"] is string json ? View(JsonSerializer.Deserialize<TaiXeKetQua>(json)) : Redirect("/tai-xe");

    private ViewResult Loi(TaiXeViewModel vm, string loi)
    {
        vm.Loi = loi;
        return View("Index", vm);
    }

    /// <summary>Trạm có nhận ảnh màn hình trụ; không thì coi như không có trạm.</summary>
    private async Task<Station?> StationAsync(string? maTram, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(maTram)) return null;
        await using var db = dbf.Create();
        var ma = maTram.Trim();
        var st = await db.Stations.AsNoTracking().FirstOrDefaultAsync(s => s.MaTram == ma && s.DangHoatDong, ct);
        return st != null && await drivers.AnyAsync(st.TenantId, ct) ? st : null;
    }
}
