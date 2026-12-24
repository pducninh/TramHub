using TramHub.Core.Shared;
using TramHub.Core.Loyalty;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Loyalty;
using TramHub.Web.Infrastructure;
using TramHub.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Shared.Wallet;

namespace TramHub.Web.Areas.Manage.Controllers;

/// <summary>Nhân viên quét / nhập mã khuyến mãi của khách và xác nhận đã dùng (mỗi mã một lần).</summary>
[Area("Manage"), Authorize(Policy = Policies.NhanVienTram), RequireModule(SourceModule.Loyalty)]
public class MaKhuyenMaiController : Controller
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly AuditWriter _audit;
    private readonly ITenantContext _tenant;

    public MaKhuyenMaiController(AppDbContext db, StationScope scope, AuditWriter audit, ITenantContext tenant)
    {
        _db = db;
        _scope = scope;
        _audit = audit;
        _tenant = tenant;
    }

    public async Task<IActionResult> Index(string? ma)
    {
        var vm = new CodeCheckViewModel { Ma = ma, Trams = await _scope.StationsAsync() };
        if (!string.IsNullOrWhiteSpace(ma))
        {
            var code = RedemptionCode.Normalize(ma);
            if (code == null) vm.Loi = "Mã không đúng định dạng (VD EV-AB12-CD34).";
            else
            {
                await RedemptionService.ExpireOverdueAsync(_db);
                // Lọc chủ đầu tư: mã của chủ đầu tư khác coi như không có.
                vm.Redemption = await _db.Redemptions.AsNoTracking().Include(r => r.Customer).FirstOrDefaultAsync(r => r.MaKhuyenMai == code);
                if (vm.Redemption == null) vm.Loi = "Không tìm thấy mã này trong hệ thống của bạn.";
                else
                {
                    vm.Customer = vm.Redemption.Customer;
                    vm.QuanChuKhac = await ShopOfOtherOwnerAsync(vm.Redemption.RewardId);
                    if (vm.Redemption.StationIdDung is int sid)
                        vm.TenTramDung = await _db.Stations.Where(s => s.Id == sid).Select(s => s.TenTram).FirstOrDefaultAsync();
                }
            }
        }
        var today = DateTime.Today;
        var allowed = vm.Trams.Select(t => t.Id).ToList();
        vm.DungHomNay = await _db.Redemptions.AsNoTracking().Include(r => r.Customer)
            .Where(r => r.TrangThai == RedemptionStatus.DaDung && r.DungLuc >= today && r.StationIdDung != null && allowed.Contains(r.StationIdDung.Value))
            .OrderByDescending(r => r.DungLuc).Take(50).ToListAsync();
        return View(vm);
    }

    // Chế độ chỉ xem vẫn xác nhận mã quà đã cấp — khách không mất quyền lợi.
    [HttpPost, ValidateAntiForgeryToken, AllowWhenReadOnly]
    public async Task<IActionResult> XacNhan(long id, int stationId)
    {
        var allowed = await _scope.AllowedStationIdsAsync();
        var stationOk = await _db.Stations.AnyAsync(s => s.Id == stationId) && (allowed == null || allowed.Contains(stationId));
        var code = await _db.Redemptions.Where(r => r.Id == id).Select(r => r.MaKhuyenMai).FirstOrDefaultAsync();
        if (!stationOk || code == null)
        {
            TempData["Error"] = "Vui lòng chọn trạm bạn đang trực.";
            return RedirectToAction(nameof(Index), new { ma = code });
        }
        var rewardId = await _db.Redemptions.Where(x => x.Id == id).Select(x => x.RewardId).FirstAsync();
        if (await ShopOfOtherOwnerAsync(rewardId) is { } quan)
        {
            TempData["Error"] = $"Quà này nhận tại {quan} — khách đưa mã cho nhân viên quán xác nhận.";
            return RedirectToAction(nameof(Index), new { ma = code });
        }
        var r = await RedemptionService.UseAsync(_db, id, stationId, _tenant.UserId, _tenant.UserName);
        if (r.Ok)
        {
            _audit.Add("Xác nhận dùng mã khuyến mãi", $"{RedemptionCode.Display(r.Value!.MaKhuyenMai)} – {r.Value.TenQua}");
            await _db.SaveChangesAsync();
            TempData["Success"] = $"Đã xác nhận khách dùng \"{r.Value.TenQua}\". Mã không dùng lại được.";
        }
        else TempData["Error"] = r.Error;
        return RedirectToAction(nameof(Index), new { ma = code });
    }

    /// <summary>Tên quán (của chủ khác) nơi khách nhận quà; null nếu quà nhận tại trạm / quán của chủ trạm.</summary>
    private async Task<string?> ShopOfOtherOwnerAsync(int rewardId)
    {
        var quanId = await _db.Rewards.Where(x => x.Id == rewardId).Select(x => x.QuanId).FirstOrDefaultAsync();
        return quanId == null ? null
            : await _db.PosShops.Where(s => s.Id == quanId && !s.LaCuaChuTram).Select(s => s.Ten).FirstOrDefaultAsync();
    }
}
