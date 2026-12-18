using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using TramHub.Core.Shared;
using TramHub.Core.Shared.Security;

namespace TramHub.Web.Infrastructure;

/// <summary>Cấu hình bảo mật (mục "BaoMat" trong appsettings).</summary>
public sealed class SecurityOptions
{
    /// <summary>Super Admin bắt buộc bật xác thực 2 lớp (mặc định có; máy phát triển tắt trong appsettings.Development.json).</summary>
    public bool BatBuoc2LopSuperAdmin { get; set; } = true;

    /// <summary>Chủ đầu tư bắt buộc bật xác thực 2 lớp (mặc định không — chủ đầu tư tự bật ở menu tài khoản).</summary>
    public bool BatBuoc2LopChuDauTu { get; set; }

    /// <summary>
    /// IP hoặc dải IP (CIDR) của proxy đứng trước ứng dụng (Cloudflare, Nginx…). Có giá trị thì ứng dụng đọc IP thật
    /// của khách từ header X-Forwarded-For — CHỈ tin header từ các địa chỉ này. Để trống khi khách kết nối thẳng vào IIS.
    /// </summary>
    public string[] ProxyTinCay { get; set; } = [];

    /// <summary>
    /// Đường dẫn tệp chứng chỉ .pfx dùng mã hóa các khóa trong App_Data/dp-keys (lộ bản sao lưu cũng không đọc được
    /// khóa AI, bí mật Zalo…). Để trống = khóa lưu dạng thường (như cũ). Sao lưu chứng chỉ RIÊNG, ngoài bản sao lưu dữ liệu.
    /// </summary>
    public string? ChungChiKhoa { get; set; }

    public string? MatKhauChungChi { get; set; }

    public bool Required(System.Security.Claims.ClaimsPrincipal user) =>
        TwoFactorRules.Required(user.IsInRole(Roles.SuperAdmin), user.IsInRole(Roles.ChuDauTu), BatBuoc2LopSuperAdmin, BatBuoc2LopChuDauTu);
}

/// <summary>
/// Tài khoản bắt buộc 2 lớp mà chưa bật → mọi trang (trừ trang tài khoản) chuyển về trang bật xác thực 2 lớp.
/// Trạng thái đọc từ claim <see cref="AppClaims.HaiLop"/> (làm mới mỗi phút cùng SecurityStamp) — không truy vấn CSDL mỗi lượt.
/// </summary>
public sealed class TwoFactorGateFilter : IAsyncActionFilter
{
    private readonly SecurityOptions _o;

    public TwoFactorGateFilter(SecurityOptions o) => _o = o;

    public Task OnActionExecutionAsync(ActionExecutingContext ctx, ActionExecutionDelegate next)
    {
        var user = ctx.HttpContext.User;
        var controller = (ctx.ActionDescriptor as ControllerActionDescriptor)?.ControllerName;
        if (user.Identity?.IsAuthenticated == true
            && user.FindFirst(AppClaims.HaiLop) == null
            && controller is not ("TaiKhoan" or null)
            && _o.Required(user))
        {
            if (ctx.Controller is Controller c) c.TempData["Error"] = "Tài khoản của bạn cần bật xác thực 2 lớp trước khi tiếp tục.";
            ctx.Result = new RedirectResult("/TaiKhoan/BaoMat2Lop");
            return Task.CompletedTask;
        }
        return next();
    }
}
