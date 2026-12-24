using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EnterpriseServicePlatform.Common;

/// <summary>基于权限码的接口鉴权特性：未登录返回 401，缺少权限返回 403，权限来自数据库实时角色配置。</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public class RequirePermissionAttribute : Attribute, IAsyncAuthorizationFilter
{
    public string Permission { get; }

    public RequirePermissionAttribute(string permission)
    {
        Permission = permission;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;
        var userId = user.GetUserId();
        if (user.Identity?.IsAuthenticated != true || userId <= 0)
        {
            context.Result = new ObjectResult(ApiResponse.Fail(401, "登录状态已失效，请重新登录")) { StatusCode = 401 };
            return;
        }

        var permissionService = context.HttpContext.RequestServices.GetRequiredService<IPermissionService>();
        var codes = await permissionService.GetUserPermissionCodesAsync(userId);
        if (!codes.Contains(Permission, StringComparer.OrdinalIgnoreCase))
        {
            context.Result = new ObjectResult(ApiResponse.Fail(403, "无权限执行此操作")) { StatusCode = 403 };
        }
    }
}
