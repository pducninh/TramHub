using TramHub.Core.Channels.Zalo;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Infrastructure.Channels.Zalo;
using TramHub.Infrastructure.Data;
using TramHub.Infrastructure.Shared.Billing;
using TramHub.Infrastructure.Shared.Email;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Infrastructure;

/// <summary>Cấu hình mục "Billing" trong appsettings.</summary>
public sealed class BankWebhookOptions
{
    /// <summary>Khóa API dịch vụ đối soát gửi kèm (SePay: header "Authorization: Apikey {khóa}"). Trống = tắt webhook.</summary>
    public string WebhookApiKey { get; set; } = "";
    public string WebhookNguon { get; set; } = "SePay";
}

/// <summary>
/// Báo tin về gói dịch vụ cho chủ đầu tư qua Zalo (tin chủ đầu tư) và email (nếu có cấu hình SMTP + email nhận).
/// Chỉ xếp hàng — người gọi tự SaveChanges.
/// </summary>
public sealed class BillingNotifier
{
    private readonly EmailQueue _email;
    private readonly ZaloOptions _zalo;

    public BillingNotifier(EmailQueue email, ZaloOptions zalo)
    {
        _email = email;
        _zalo = zalo;
    }

    public async Task PaymentAsync(AppDbContext db, BillingService.PaymentOutcome o, decimal soTien, CancellationToken ct = default)
    {
        var tenant = await db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstAsync(t => t.Id == o.Invoice.TenantId, ct);
        var link = _zalo.Url("/Manage/GoiDichVu");
        var ma = o.Invoice.Ma!;
        if (o.VuaKichHoat)
        {
            var hetHan = tenant.HetHan ?? DateTime.Today;
            ZaloNotify.Owners(db, tenant.Id, ZaloKinds.GiaHan, ZaloText.PaymentConfirmed(ma, soTien, o.Invoice.TenGoi, hetHan));
            _email.Add(db, await BillingService.OwnerEmailAsync(db, tenant, ct), "thanh-toan", $"Đã nhận thanh toán hóa đơn {ma}",
                new[]
                {
                    $"Xin chào {tenant.Ten},",
                    $"Chúng tôi đã nhận {BillingRules.Money(soTien)} cho hóa đơn {ma}.",
                    $"Gói {o.Invoice.TenGoi} dùng đến hết ngày {hetHan:dd/MM/yyyy}. Cảm ơn bạn đã tin dùng!",
                }, "Xem gói dịch vụ", link, tenant.Id);
        }
        else
        {
            ZaloNotify.Owners(db, tenant.Id, ZaloKinds.GiaHan, ZaloText.PaymentPartial(ma, soTien, o.Invoice.ConThieu, link));
            _email.Add(db, await BillingService.OwnerEmailAsync(db, tenant, ct), "thanh-toan", $"Hóa đơn {ma} còn thiếu {BillingRules.Money(o.Invoice.ConThieu)}",
                new[]
                {
                    $"Xin chào {tenant.Ten},",
                    $"Chúng tôi đã nhận {BillingRules.Money(soTien)} cho hóa đơn {ma}, còn thiếu {BillingRules.Money(o.Invoice.ConThieu)}.",
                    "Bạn chuyển nốt phần còn thiếu (đúng nội dung chuyển khoản) để kích hoạt gói nhé.",
                }, "Thanh toán phần còn thiếu", link, tenant.Id);
        }

        if (o.NguoiGioiThieu is { } r && o.NgayThuong > 0)
        {
            var text = $"🎁 {tenant.Ten} (bạn giới thiệu) vừa trả phí lần đầu — bạn được tặng thêm {o.NgayThuong} ngày, dùng đến hết {r.HetHan:dd/MM/yyyy}. Cảm ơn bạn!";
            ZaloNotify.Owners(db, r.Id, ZaloKinds.GiaHan, text);
            _email.Add(db, await BillingService.OwnerEmailAsync(db, r, ct), "gioi-thieu", $"Bạn được tặng {o.NgayThuong} ngày sử dụng",
                new[] { $"Xin chào {r.Ten},", text[2..].Trim() }, "Xem gói dịch vụ", link, r.Id);
        }
    }
}
