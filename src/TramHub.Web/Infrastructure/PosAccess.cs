using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;

namespace TramHub.Web.Infrastructure;

/// <summary>Một thực đơn: quầy chủ trạm (<c>Quan</c> = null) hoặc một quán.</summary>
public record PosPlace(int? Quan, string Ten);

/// <summary>
/// Quyền bán hàng của người đăng nhập: chủ đầu tư — mọi quầy / quán; nhân viên trạm — quầy + quán của chủ trạm ở trạm được gán;
/// nhân viên quán — CHỈ quán được gán (không thấy dữ liệu sạc, phiếu, khách). Mọi trang bán hàng kiểm quyền qua đây.
/// </summary>
public sealed class PosAccess
{
    private readonly AppDbContext _db;
    private readonly StationScope _scope;
    private readonly IHttpContextAccessor _http;
    private readonly ITenantContext _tenant;
    private List<PosSeller>? _sellers;

    public PosAccess(AppDbContext db, StationScope scope, IHttpContextAccessor http, ITenantContext tenant)
    {
        _db = db;
        _scope = scope;
        _http = http;
        _tenant = tenant;
    }

    public PosViewer Viewer
    {
        get
        {
            var u = _http.HttpContext?.User;
            if (u?.IsInRole(Roles.ChuDauTu) == true) return PosViewer.ChuTram;
            if (u?.IsInRole(Roles.NhanVien) == true) return PosViewer.NhanVienTram;
            return PosViewer.NhanVienQuan;
        }
    }

    public bool LaChuTram => Viewer == PosViewer.ChuTram;

    public async Task<List<PosSeller>> SellersAsync(CancellationToken ct = default)
    {
        if (_sellers != null) return _sellers;
        var stations = Viewer == PosViewer.NhanVienQuan
            ? await _db.Stations.AsNoTracking().Where(s => s.DangHoatDong).ToListAsync(ct)
            : await _scope.StationsAsync();
        return _sellers = await PosSellers.ListAsync(_db, stations, Viewer, _tenant.UserId, ct);
    }

    public async Task<PosSeller?> FindAsync(int stationId, int? shopId, CancellationToken ct = default) =>
        PosSellers.Find(await SellersAsync(ct), stationId, shopId);

    /// <summary>Quán người này được quản lý thực đơn / xem đối soát. null = mọi quán (chủ đầu tư).</summary>
    public async Task<HashSet<int>?> ManagedShopIdsAsync(CancellationToken ct = default)
    {
        if (LaChuTram) return null;
        if (Viewer != PosViewer.NhanVienQuan) return [];
        var uid = _tenant.UserId;
        return (await _db.PosShopStaffs.AsNoTracking().Where(x => x.UserId == uid && x.LaQuanLy).Select(x => x.ShopId).ToListAsync(ct)).ToHashSet();
    }

    /// <summary>Cài đặt quầy của trạm (thu tiền, in, bàn & QR): chỉ chủ đầu tư. Quán: chủ đầu tư hoặc quản lý quán đó.</summary>
    public async Task<bool> CanConfigureAsync(int? shopId, CancellationToken ct = default)
    {
        var managed = await ManagedShopIdsAsync(ct);
        return managed == null || (shopId is int q && managed.Contains(q));
    }

    /// <summary>Các thực đơn người này được sửa: quầy chủ trạm (Quan = null, chỉ chủ đầu tư) và từng quán.</summary>
    public async Task<List<PosPlace>> PlacesAsync(CancellationToken ct = default)
    {
        var managed = await ManagedShopIdsAsync(ct);
        var shops = (await _db.PosShops.AsNoTracking().Include(s => s.Station).Where(s => s.DangHoatDong).OrderBy(s => s.Ten).ToListAsync(ct))
            .Where(s => managed == null || managed.Contains(s.Id)).Select(s => new PosPlace(s.Id, $"{s.Ten} · {s.Station?.TenTram}"));
        return managed == null ? [new PosPlace(null, PosSellers.TenQuayChuTram + " · mọi trạm"), .. shops] : shops.ToList();
    }

    /// <summary>Được quản lý thực đơn / đối soát không (chủ đầu tư hoặc quản lý ít nhất một quán).</summary>
    public async Task<bool> CanManageAsync(CancellationToken ct = default) =>
        await ManagedShopIdsAsync(ct) is not { Count: 0 };
}
