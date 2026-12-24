using TramHub.Core.Shared;
using TramHub.Core.Shared.Billing;
using TramHub.Core.Shared.Wallet;
using TramHub.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace TramHub.Web.Infrastructure;

/// <summary>
/// Module, tính năng gói và trạng thái gói của chủ đầu tư đang đăng nhập (đọc một lần mỗi yêu cầu).
/// Super Admin thấy mọi module / tính năng.
/// </summary>
public sealed class ModuleAccess
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private Tenant? _row;
    private bool _loaded;

    public ModuleAccess(AppDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task<Tenant?> TenantAsync()
    {
        if (!_loaded)
        {
            _row = _tenant.TenantId is int id
                ? await _db.Tenants.AsNoTracking().Include(t => t.Plan).FirstOrDefaultAsync(t => t.Id == id)
                : null;
            _loaded = true;
        }
        return _row;
    }

    public async Task<bool> IsEnabledAsync(SourceModule module)
    {
        if (_tenant.IsSuperAdmin) return true;
        var row = await TenantAsync();
        return row != null && TenantModules.IsEnabled(row, module);
    }

    /// <summary>Trạng thái gói (Super Admin / chưa gắn chủ đầu tư: không giới hạn).</summary>
    public async Task<TenantAccess> AccessAsync()
    {
        var row = _tenant.IsSuperAdmin ? null : await TenantAsync();
        return row == null
            ? SubscriptionRules.Evaluate(null, false, DateTime.Now)
            : SubscriptionRules.Evaluate(row, DateTime.Now);
    }

    public async Task<bool> HasFeatureAsync(PlanFeature feature)
    {
        if (_tenant.IsSuperAdmin) return true;
        var row = await TenantAsync();
        return row != null && PlanFeatures.Has(row.Plan, feature);
    }
}

/// <summary>
/// Trang thuộc một module: chủ đầu tư chưa bật module trong gói dịch vụ thì hiện trang thông báo thay vì nội dung.
/// Gắn lên controller của module (VD <c>[RequireModule(SourceModule.Loyalty)]</c>).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireModuleAttribute : Attribute, IAsyncActionFilter
{
    public RequireModuleAttribute(SourceModule module) => Module = module;

    public SourceModule Module { get; }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var access = context.HttpContext.RequestServices.GetRequiredService<ModuleAccess>();
        if (await access.IsEnabledAsync(Module))
        {
            await next();
            return;
        }
        var controller = context.Controller as Controller;
        var viewData = controller?.ViewData ?? new ViewDataDictionary(new Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider(), context.ModelState);
        viewData["Module"] = SourceModules.Label(Module);
        context.Result = new ViewResult { ViewName = "~/Views/Shared/ModuleTat.cshtml", ViewData = viewData, StatusCode = StatusCodes.Status403Forbidden };
    }
}

/// <summary>Trang chỉ có ở gói có tính năng này (VD khách doanh nghiệp): gói thiếu thì hiện trang mời nâng gói.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireFeatureAttribute : Attribute, IAsyncActionFilter
{
    public RequireFeatureAttribute(PlanFeature feature) => Feature = feature;

    public PlanFeature Feature { get; }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var access = context.HttpContext.RequestServices.GetRequiredService<ModuleAccess>();
        if (await access.HasFeatureAsync(Feature))
        {
            await next();
            return;
        }
        var controller = context.Controller as Controller;
        var viewData = controller?.ViewData ?? new ViewDataDictionary(new Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider(), context.ModelState);
        viewData["TinhNang"] = PlanFeatures.Label(Feature);
        context.Result = new ViewResult { ViewName = "~/Views/Shared/CanNangGoi.cshtml", ViewData = viewData, StatusCode = StatusCodes.Status403Forbidden };
    }
}

/// <summary>Thao tác ghi vẫn cho phép khi gói ở chế độ CHỈ XEM (VD xác nhận mã quà đã cấp cho khách, liên kết Zalo).</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowWhenReadOnlyAttribute : Attribute;

/// <summary>
/// Chặn trang quản lý theo vòng đời gói (đăng ký toàn cục):
/// TẠM NGƯNG → chỉ vào được trang Gói dịch vụ; CHỈ XEM → chặn mọi thao tác ghi (POST) trừ nơi gắn <see cref="AllowWhenReadOnlyAttribute"/>.
/// </summary>
public sealed class SubscriptionGateFilter : IAsyncActionFilter
{
    public const string BillingController = "GoiDichVu";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var area = context.RouteData.Values["area"]?.ToString();
        var controllerName = context.RouteData.Values["controller"]?.ToString();
        if (area != "Manage" || controllerName == BillingController
            || !(http.User.IsInRole(Roles.ChuDauTu) || http.User.IsInRole(Roles.NhanVien) || http.User.IsInRole(Roles.NhanVienQuan)))
        {
            await next();
            return;
        }

        var access = await http.RequestServices.GetRequiredService<ModuleAccess>().AccessAsync();
        var allowed = context.ActionDescriptor.EndpointMetadata.OfType<AllowWhenReadOnlyAttribute>().Any();

        if (access.TrangThai == TenantLifecycle.TamNgung && !allowed)
        {
            context.Result = new RedirectToActionResult("Index", BillingController, new { area = "Manage" });
            return;
        }

        var isWrite = !HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method);
        if (isWrite && !access.ChoGhi && !allowed)
        {
            if (context.Controller is Controller c)
                c.TempData["Error"] = "Gói dịch vụ đã hết hạn nên đang ở chế độ chỉ xem — chưa lưu được thay đổi. Gia hạn gói để tiếp tục.";
            var referer = http.Request.Headers.Referer.ToString();
            context.Result = Uri.TryCreate(referer, UriKind.Absolute, out var u) && u.Host == http.Request.Host.Host
                ? new RedirectResult(u.PathAndQuery)
                : new RedirectToActionResult("Index", BillingController, new { area = "Manage" });
            return;
        }

        await next();
    }
}
