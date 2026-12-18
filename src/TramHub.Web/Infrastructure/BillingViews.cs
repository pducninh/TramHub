using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Payments;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Infrastructure;

/// <summary>Dựng trang hóa đơn (mã VietQR đúng số tiền còn thiếu + nội dung = số hóa đơn) cho cả chủ đầu tư và Super Admin.</summary>
public static class BillingViews
{
    public static async Task<HoaDonViewModel> InvoiceAsync(AppDbContext db, Invoice inv, bool laQuanTri, CancellationToken ct)
    {
        var settings = await BillingService.SettingsAsync(db, ct);
        string? qr = null;
        if (inv.DangCho && settings.CoTaiKhoanNhanTien && inv.Ma != null)
        {
            var payload = VietQrBuilder.BuildPayload(settings.NganHangBin, settings.SoTaiKhoan, inv.ConThieu, inv.Ma);
            if (payload != null) qr = QrImage.DataUri(payload, 6);
        }
        var payments = await db.Payments.AsNoTracking().Where(p => p.InvoiceId == inv.Id).OrderBy(p => p.Id).ToListAsync(ct);
        var proofs = await db.PaymentProofs.AsNoTracking().Where(p => p.InvoiceId == inv.Id).OrderByDescending(p => p.Id).ToListAsync(ct);
        var ten = await db.Tenants.AsNoTracking().Where(t => t.Id == inv.TenantId).Select(t => t.Ten).FirstOrDefaultAsync(ct) ?? "";
        return new HoaDonViewModel
        {
            Invoice = inv,
            TenChuDauTu = ten,
            Lines = BillingRules.ParseLines(inv.ChiTiet),
            Settings = settings,
            QrDataUri = qr,
            TenNganHang = VietBanks.FindByBin(settings.NganHangBin)?.ShortName,
            Payments = payments,
            LaQuanTri = laQuanTri,
            Proofs = proofs,
        };
    }
}
