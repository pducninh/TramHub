using Microsoft.EntityFrameworkCore;
using TramHub.Core.Pos;
using TramHub.Core.Shared.Payments;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Pos;

namespace TramHub.Web.Infrastructure;

/// <summary>
/// Cấu hình thu tiền & in của một người bán (quầy trạm / quán) — quy tắc ở <see cref="PosShopRules.Checkout"/>.
/// Ghép ở tầng Web: quầy / quán của chủ trạm chưa nhập tài khoản thì dùng tài khoản nhận tiền của module Rửa xe.
/// </summary>
public static class PosCheckouts
{
    public static async Task<PosCheckout> ForAsync(AppDbContext db, int tenantId, int stationId, int? shopId, CancellationToken ct = default)
    {
        var shop = shopId is int s ? await db.PosShops.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s, ct) : null;
        var setting = await PosService.SettingAsync(db, tenantId, ct);
        var tenTram = await db.Stations.Where(x => x.Id == stationId).Select(x => x.TenTram).FirstOrDefaultAsync(ct) ?? "";
        PosBankAccount? fallback = null;
        if (PosShopRules.BelongsToOwner(shop))
        {
            var cw = await db.CarWashSettings.AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == tenantId, ct);
            if (cw != null)
                fallback = PosShopRules.BankOf(new PosSetting { BankBin = cw.BankBin, BankAccountNo = cw.BankAccountNo, BankAccountName = cw.BankAccountName });
        }
        return PosShopRules.Checkout(shop, setting, tenTram, fallback);
    }

    /// <summary>Nội dung QR VietQR cho số tiền còn phải trả (nội dung chuyển khoản = số hóa đơn); null nếu chưa có tài khoản / 0 đ.</summary>
    public static string? QrPayload(PosCheckout c, decimal soTien, string soHoaDon) =>
        c.Bank == null || soTien <= 0 ? null : VietQrBuilder.BuildPayload(c.Bank.Bin, c.Bank.AccountNo, soTien, soHoaDon);

    /// <summary>Tên ngân hàng ngắn để hiện cạnh QR.</summary>
    public static string BankName(PosBankAccount b) => VietBanks.FindByBin(b.Bin)?.ShortName ?? b.Bin;
}
