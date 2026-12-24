using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared;
using TramHub.Infrastructure.Data;

namespace TramHub.Infrastructure.Pos;

/// <summary>Ai đang dùng màn hình bán hàng.</summary>
public enum PosViewer
{
    /// <summary>Chủ đầu tư: mọi trạm, mọi quán.</summary>
    ChuTram,
    /// <summary>Nhân viên trạm: trạm được gán — quầy chủ trạm + quán của chủ trạm (không bán hộ quán độc lập).</summary>
    NhanVienTram,
    /// <summary>Nhân viên quán: CHỈ quán được gán.</summary>
    NhanVienQuan,
    /// <summary>Khách quét QR gọi món tại xe: người bán đang nhận đơn tại xe và có món.</summary>
    KhachGoiMon,
}

/// <summary>Một "người bán" tại trạm: quầy của chủ trạm (ShopId null) hoặc một quán.</summary>
/// <param name="LogoUrl">Logo bản nhỏ (quán chủ trạm chưa có logo thì dùng logo quầy — <see cref="PosShopRules.LogoOf"/>).</param>
public sealed record PosSeller(int StationId, string TenTram, int? ShopId, string Ten, PosShopKind? Loai, bool CuaChuTram,
    string? LogoUrl = null, string? MoTa = null, string? GioMoCua = null)
{
    public string Icon => Loai is { } k ? PosShopRules.KindIcon(k) : "bi-shop-window";
}

public static class PosSellers
{
    public const string TenQuayChuTram = "Quầy của trạm";

    /// <summary>
    /// Người bán mà <paramref name="viewer"/> được bán / đặt món, trên các trạm <paramref name="stations"/> (đã lọc theo quyền xem trạm).
    /// Quầy chủ trạm hiện khi trạm chưa có quán nào hoặc quầy có món. <paramref name="userId"/> bắt buộc với nhân viên quán.
    /// </summary>
    public static async Task<List<PosSeller>> ListAsync(AppDbContext db, IReadOnlyCollection<Station> stations, PosViewer viewer,
        string? userId = null, CancellationToken ct = default)
    {
        if (stations.Count == 0) return [];
        var ids = stations.Select(s => s.Id).ToList();
        var tenantIds = stations.Select(s => s.TenantId).Distinct().ToList();
        var shops = await db.PosShops.AsNoTracking()
            .Where(s => ids.Contains(s.StationId) && tenantIds.Contains(s.TenantId) && s.DangHoatDong)
            .OrderBy(s => s.Ten).ToListAsync(ct);

        if (viewer == PosViewer.NhanVienQuan)
        {
            var mine = userId == null ? [] : await db.PosShopStaffs.AsNoTracking().Where(x => x.UserId == userId).Select(x => x.ShopId).ToListAsync(ct);
            shops = shops.Where(s => mine.Contains(s.Id)).ToList();
        }
        else if (viewer == PosViewer.NhanVienTram) shops = shops.Where(s => s.LaCuaChuTram).ToList();
        else if (viewer == PosViewer.KhachGoiMon)
        {
            var coMon = await db.PosProducts.AsNoTracking().Where(p => p.ShopId != null && p.DangBan).Select(p => p.ShopId!.Value).Distinct().ToListAsync(ct);
            shops = shops.Where(s => s.NhanGoiMonTaiXe && coMon.Contains(s.Id)).ToList();
        }

        // Quầy chủ trạm: trạm nào có món quầy (riêng trạm hoặc "mọi trạm").
        var counterProducts = viewer == PosViewer.NhanVienQuan ? [] : await db.PosProducts.AsNoTracking()
            .Where(p => p.ShopId == null && p.DangBan && tenantIds.Contains(p.TenantId) && (p.StationId == null || ids.Contains(p.StationId.Value)))
            .Select(p => new { p.TenantId, p.StationId }).Distinct().ToListAsync(ct);
        var allShops = viewer == PosViewer.NhanVienQuan ? [] : await db.PosShops.AsNoTracking()
            .Where(s => ids.Contains(s.StationId) && s.DangHoatDong).Select(s => s.StationId).Distinct().ToListAsync(ct);

        var settings = await db.PosSettings.AsNoTracking().Where(s => tenantIds.Contains(s.TenantId)).ToListAsync(ct);
        PosSetting? SettingOf(int tenantId) => settings.FirstOrDefault(s => s.TenantId == tenantId);

        var list = new List<PosSeller>();
        foreach (var st in stations.OrderBy(s => s.TenTram))
        {
            if (viewer != PosViewer.NhanVienQuan)
            {
                var coMonQuay = counterProducts.Any(p => p.TenantId == st.TenantId && (p.StationId == null || p.StationId == st.Id));
                if (coMonQuay || (viewer != PosViewer.KhachGoiMon && !allShops.Contains(st.Id)))
                    list.Add(new PosSeller(st.Id, st.TenTram, null, TenQuayChuTram, null, true, PosShopRules.LogoOf(null, SettingOf(st.TenantId))));
            }
            list.AddRange(shops.Where(s => s.StationId == st.Id)
                .Select(s => new PosSeller(st.Id, st.TenTram, s.Id, s.Ten, s.Loai, s.LaCuaChuTram,
                    PosShopRules.LogoOf(s, SettingOf(st.TenantId)), s.MoTa, s.GioMoCua)));
        }
        return list;
    }

    /// <summary>Người bán (trạm, quán) có nằm trong danh sách được phép không.</summary>
    public static PosSeller? Find(IEnumerable<PosSeller> sellers, int stationId, int? shopId) =>
        sellers.FirstOrDefault(s => s.StationId == stationId && s.ShopId == shopId);
}
