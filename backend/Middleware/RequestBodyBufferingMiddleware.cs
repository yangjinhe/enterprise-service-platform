namespace EnterpriseServicePlatform.Middleware;

/// <summary>为写请求开启请求体缓冲，使模型绑定消费请求体后审计过滤器仍能读取入参摘要。</summary>
public class RequestBodyBufferingMiddleware
{
    private readonly RequestDelegate _next;

    public RequestBodyBufferingMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        var isWrite = HttpMethods.IsPost(method) || HttpMethods.IsPut(method)
                      || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);
        var contentType = context.Request.ContentType ?? string.Empty;
        // 只缓冲小型 JSON 请求体，避免大文件上传占用内存。
        if (isWrite && context.Request.Path.StartsWithSegments("/api")
                    && contentType.Contains("application/json", StringComparison.OrdinalIgnoreCase))
        {
            context.Request.EnableBuffering(bufferThreshold: 32 * 1024, bufferLimit: 1024 * 1024);
        }

        await _next(context);
    }
}
