using System.Security.Claims;

namespace EnterpriseServicePlatform.Common;

/// <summary>当前登录用户 Claims 读取扩展，避免各控制器重复解析 Claim 类型。</summary>
public static class ClaimsPrincipalExtensions
{
    /// <summary>读取当前用户 ID；未登录或 Claim 异常时返回 0。</summary>
    public static int GetUserId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(value, out var id) ? id : 0;
    }

    /// <summary>读取当前用户真实姓名，缺失时退回用户名。</summary>
    public static string GetRealName(this ClaimsPrincipal user)
    {
        return user.FindFirstValue("realName")
               ?? user.FindFirstValue(ClaimTypes.Name)
               ?? "未知用户";
    }

    /// <summary>读取当前用户登录名。</summary>
    public static string GetUsername(this ClaimsPrincipal user)
    {
        return user.FindFirstValue(ClaimTypes.Name) ?? "anonymous";
    }
}
