namespace EnterpriseServicePlatform.Common;

/// <summary>HTTP 上下文公共扩展。</summary>
public static class HttpContextExtensions
{
    /// <summary>获取客户端 IP：优先反向代理的 X-Forwarded-For 首个地址，并把 IPv6 回环映射为 127.0.0.1。</summary>
    public static string GetClientIp(this HttpContext context)
    {
        var forwarded = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        var ip = !string.IsNullOrWhiteSpace(forwarded)
            ? forwarded.Split(',')[0].Trim()
            : context.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(ip)) return "unknown";
        if (ip == "::1") return "127.0.0.1";
        if (ip.StartsWith("::ffff:", StringComparison.OrdinalIgnoreCase)) return ip[7..];
        return ip;
    }
}
