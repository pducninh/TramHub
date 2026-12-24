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
public sealed class BillingNotifier : IPaymentProofNotifier
{
    private readonly EmailQueue _email;
    private readonly ZaloOptions _zalo;
    private readonly SiteOptions _site;

    public BillingNotifier(EmailQueue email, ZaloOptions zalo, SiteOptions site)
    {
        _email = email;
        _zalo = zalo;
        _site = site;
    }

    /// <summary>Chủ đầu tư vừa gửi ảnh chuyển khoản: báo chủ đầu tư (mở tạm hay chờ kiểm) + email Super Admin (<c>Site:EmailLienHe</c>) để đối soát.</summary>
    public async Task ProofSubmittedAsync(AppDbContext db, Invoice inv, PaymentProof p, CancellationToken ct = default)
    {
        var tenant = await db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstAsync(t => t.Id == inv.TenantId, ct);
        var link = _zalo.Url($"/Manage/GoiDichVu/HoaDon/{inv.Id}");
        if (p.TrangThai == PaymentProofStatus.TamKichHoat)
        {
            var text = $"🧾 Đã nhận ảnh chuyển khoản hóa đơn {inv.Ma}. Gói được MỞ TẠM đến hết {p.TamKichHoatDen:dd/MM/yyyy} trong lúc chờ đối soát "
                + $"(tối đa {PaymentProofRules.SoNgayLamViec} ngày làm việc). Nếu không thấy tiền về, gói trở lại trạng thái cũ.\n{link}";
            ZaloNotify.Owners(db, tenant.Id, ZaloKinds.GiaHan, text);
        }
        else
        {
            ZaloNotify.Owners(db, tenant.Id, ZaloKinds.GiaHan,
                $"🧾 Đã nhận ảnh chuyển khoản hóa đơn {inv.Ma}. Ảnh chưa khớp đủ thông tin nên chưa mở tạm — quản trị sẽ kiểm tra và báo lại.\n{link}");
        }

        var tieuDe = p.TrangThai == PaymentProofStatus.TamKichHoat
            ? $"[Đối soát] {tenant.Ten} mở tạm theo ảnh chuyển khoản {inv.Ma}"
            : $"[Kiểm tra] {tenant.Ten} gửi ảnh chuyển khoản {inv.Ma} (chưa khớp)";
        _email.Add(db, _site.EmailLienHe, "anh-chuyen-khoan", tieuDe, new[]
        {
            $"Chủ đầu tư: {tenant.Ten} · Hóa đơn {inv.Ma} · Cần trả {BillingRules.Money(inv.ConThieu)}.",
            $"AI đọc: số tiền {(p.SoTienDoc is decimal t ? BillingRules.Money(t) : "—")} · nội dung \"{p.NoiDungDoc ?? "—"}\" · tài khoản nhận {p.SoTaiKhoanDoc ?? "—"}.",
            p.KetQuaKiem is { Length: > 0 } k ? $"Chưa khớp: {k}." : $"Khớp — đã mở tạm đến hết {p.TamKichHoatDen:dd/MM/yyyy}. Đối chiếu sao kê rồi xác nhận hoặc từ chối.",
        }, "Mở hóa đơn", _site.Url($"/Platform/HoaDon/ChiTiet/{inv.Id}"));
    }

    /// <summary>Super Admin từ chối ảnh chuyển khoản.</summary>
    public async Task ProofRejectedAsync(AppDbContext db, PaymentProof p, CancellationToken ct = default)
    {
        var ma = p.Invoice?.Ma ?? await db.Invoices.IgnoreQueryFilters().Where(i => i.Id == p.InvoiceId).Select(i => i.Ma).FirstOrDefaultAsync(ct);
        ZaloNotify.Owners(db, p.TenantId, ZaloKinds.GiaHan,
            $"⚠️ Chưa xác nhận được khoản chuyển cho hóa đơn {ma}: {p.LyDo}. Gói trở lại trạng thái trước khi mở tạm. Vui lòng kiểm tra lại hoặc gọi hỗ trợ.\n{_zalo.Url("/Manage/GoiDichVu")}");
    }

    public async Task ProvisionExpiredAsync(AppDbContext db, PaymentProof p, CancellationToken ct = default)
    {
        var tenant = await db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstAsync(t => t.Id == p.TenantId, ct);
        var ma = p.Invoice?.Ma;
        var text = $"⏰ Hết thời gian mở tạm cho hóa đơn {ma} mà nền tảng chưa nhận được tiền. Gói trở lại trạng thái trước đó (dữ liệu vẫn giữ nguyên). "
            + "Nếu bạn đã chuyển khoản, vui lòng gọi hỗ trợ kèm ảnh giao dịch.";
        ZaloNotify.Owners(db, tenant.Id, ZaloKinds.GiaHan, text + "\n" + _zalo.Url("/Manage/GoiDichVu"));
        _email.Add(db, await BillingService.OwnerEmailAsync(db, tenant, ct), "het-mo-tam", $"Hết thời gian mở tạm hóa đơn {ma}",
            new[] { $"Xin chào {tenant.Ten},", text[2..].Trim() }, "Xem gói dịch vụ", _zalo.Url("/Manage/GoiDichVu"), tenant.Id);
        _email.Add(db, _site.EmailLienHe, "het-mo-tam", $"[Hết mở tạm] {tenant.Ten} – {ma}",
            new[] { $"{tenant.Ten}: hết {PaymentProofRules.SoNgayLamViec} ngày làm việc mở tạm, hóa đơn {ma} chưa ghi nhận tiền." },
            "Mở hóa đơn", _site.Url($"/Platform/HoaDon/ChiTiet/{p.InvoiceId}"));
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
