using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using TramHub.Web.Infrastructure;

namespace TramHub.Web.Areas.Manage.Controllers;

public class DoiSoatQuanViewModel
{
    public DateTime Thang { get; set; }
    public int GiaTriMotDiemVnd { get; set; }
    public List<(PosShop Shop, PosShopSettlement Kq)> Rows { get; set; } = new();
    public bool LaChuTram { get; set; }
}

/// <summary>
/// Đối soát điểm hằng tháng với quán của chủ khác: khách trả bằng điểm ở quán → chủ trạm trả quán; quán cộng điểm cho khách → quán trả chủ trạm.
/// Chủ đầu tư xem mọi quán; quản lý quán chỉ xem quán mình. Số tiền điểm trừ lấy theo hóa đơn (giá trị điểm lúc bán).
/// </summary>
[Area("Manage"), Authorize(Policy = Policies.BanHang), RequireModule(SourceModule.Pos)]
public class DoiSoatQuanController : Controller
{
    private readonly AppDbContext _db;
    private readonly PosAccess _access;

    public DoiSoatQuanController(AppDbContext db, PosAccess access)
    {
        _db = db;
        _access = access;
    }

    public async Task<IActionResult> Index(string? thang, CancellationToken ct)
    {
        var managed = await _access.ManagedShopIdsAsync(ct);
        if (managed is { Count: 0 }) return Forbid();
        var from = DateTime.TryParseExact(thang, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m)
            ? m : new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var to = from.AddMonths(1);

        var shops = await _db.PosShops.AsNoTracking().Include(s => s.Station)
            .Where(s => !s.LaCuaChuTram).OrderBy(s => s.Station!.TenTram).ThenBy(s => s.Ten).ToListAsync(ct);
        if (managed != null) shops = shops.Where(s => managed.Contains(s.Id)).ToList();
        var ids = shops.Select(s => s.Id).ToList();
        var orders = await _db.PosOrders.AsNoTracking()
            .Where(o => o.ShopId != null && ids.Contains(o.ShopId.Value) && o.TrangThai == PosOrderStatus.DaThanhToan
                        && o.ThanhToanLuc >= from && o.ThanhToanLuc < to)
            .ToListAsync(ct);
        var gia = await PointValue.CurrentAsync(_db, ct);
        return View(new DoiSoatQuanViewModel
        {
            Thang = from,
            GiaTriMotDiemVnd = gia,
            LaChuTram = managed == null,
            Rows = shops.Select(s => (s, PosShopRules.Settle(s, orders, gia))).ToList(),
        });
    }
}
