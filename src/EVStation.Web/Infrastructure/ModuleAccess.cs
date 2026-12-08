using EVStation.Core.Shared;
using EVStation.Core.Shared.Wallet;
using EVStation.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace EVStation.Web.Infrastructure;

/// <summary>Module nào đang bật cho chủ đầu tư của người đăng nhập (đọc một lần mỗi yêu cầu). Super Admin thấy mọi module.</summary>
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

    public async Task<bool> IsEnabledAsync(SourceModule module)
    {
        if (_tenant.IsSuperAdmin) return true;
        if (!_loaded)
        {
            _row = _tenant.TenantId is int id ? await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id) : null;
            _loaded = true;
        }
        return _row != null && TenantModules.IsEnabled(_row, module);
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
