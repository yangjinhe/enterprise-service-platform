using System.Text.Json;
using System.Text.Json.Serialization;
using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.DTOs;

namespace EnterpriseServicePlatform.Middleware;

/// <summary>全局异常捕获中间件：业务异常返回统一业务码，未知异常记录日志并返回通用错误，避免泄露堆栈。</summary>
public class GlobalExceptionMiddleware
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (BizException ex)
        {
            await WriteAsync(context, ex.Code, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            await WriteAsync(context, 401, ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "未处理异常：{Method} {Path}", context.Request.Method, context.Request.Path);
            if (context.Response.HasStarted)
            {
                throw;
            }
            await WriteAsync(context, 500, "服务器内部错误，请稍后重试");
        }
    }

    /// <summary>以 HTTP 200 输出统一失败响应，保持与业务接口一致的响应格式。</summary>
    private static async Task WriteAsync(HttpContext context, int code, string message)
    {
        if (context.Response.HasStarted) return;
        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "application/json; charset=utf-8";
        var payload = ApiResponse.Fail(code, message);
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }
}
