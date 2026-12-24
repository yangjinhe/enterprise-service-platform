using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EnterpriseServicePlatform.Middleware;

/// <summary>写操作审计过滤器：自动记录所有 POST/PUT/PATCH/DELETE 接口的操作人、模块、脱敏入参、结果与耗时。</summary>
public class OperationAuditFilter : IAsyncActionFilter
{
    private static readonly string[] SensitiveKeyParts = { "password", "secret", "token" };
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OperationAuditFilter> _logger;

    public OperationAuditFilter(IServiceScopeFactory scopeFactory, ILogger<OperationAuditFilter> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var method = http.Request.Method;
        var isWrite = HttpMethods.IsPost(method) || HttpMethods.IsPut(method)
                      || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);
        var skip = context.ActionDescriptor.EndpointMetadata.OfType<SkipAuditAttribute>().Any();
        if (!isWrite || skip)
        {
            await next();
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var summary = await ReadSanitizedBodyAsync(http);
        var audit = context.ActionDescriptor.EndpointMetadata.OfType<AuditAttribute>().FirstOrDefault();
        var module = audit?.Module ?? context.ActionDescriptor.RouteValues["controller"] ?? "系统";
        var action = audit?.Action ?? context.ActionDescriptor.RouteValues["action"] ?? "写操作";
        var success = true;
        string? errorMsg = null;

        try
        {
            var executed = await next();
            // MVC 会把 Action 抛出的业务异常暂存在 ActionExecutedContext.Exception 中，随后才重新抛出给全局中间件，
            // 因此这里必须显式检查 Exception，否则失败的业务操作会被误记为成功。
            if (executed.Exception is not null && !executed.ExceptionHandled)
            {
                success = false;
                errorMsg = executed.Exception is BizException biz
                    ? biz.Message
                    : $"{executed.Exception.GetType().Name}: {executed.Exception.Message}";
            }
            else if (executed.Result is ObjectResult { Value: IApiResponse response })
            {
                success = response.Code == 200;
                if (!success) errorMsg = response.Message;
            }
            else if (http.Response.StatusCode >= 400)
            {
                success = false;
                errorMsg = $"HTTP {http.Response.StatusCode}";
            }
        }
        catch (Exception ex)
        {
            success = false;
            errorMsg = ex is BizException ? ex.Message : $"{ex.GetType().Name}: {ex.Message}";
            throw;
        }
        finally
        {
            stopwatch.Stop();
            await WriteLogAsync(http, module, action, summary, success, errorMsg, stopwatch.ElapsedMilliseconds);
        }
    }

    /// <summary>读取请求体并脱敏密码、令牌等敏感字段，非 JSON 请求则原样截断保存。</summary>
    private async Task<string?> ReadSanitizedBodyAsync(HttpContext http)
    {
        if (http.Request.Body is null || !http.Request.Body.CanSeek) return null;
        try
        {
            http.Request.Body.Position = 0;
            using var reader = new StreamReader(http.Request.Body, leaveOpen: true);
            var body = await reader.ReadToEndAsync();
            http.Request.Body.Position = 0;
            if (string.IsNullOrWhiteSpace(body)) return null;

            try
            {
                var node = JsonNode.Parse(body);
                RedactNode(node);
                return Truncate(node?.ToJsonString() ?? body, 2000);
            }
            catch (JsonException)
            {
                return Truncate(body, 2000);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "读取请求体生成审计摘要失败");
            return null;
        }
    }

    /// <summary>递归把敏感字段值替换为 ***，保留其余入参用于审计定位。</summary>
    private static void RedactNode(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(kv => kv.Key).ToList())
                {
                    if (SensitiveKeyParts.Any(part => key.Contains(part, StringComparison.OrdinalIgnoreCase)))
                    {
                        obj[key] = "***";
                    }
                    else
                    {
                        RedactNode(obj[key]);
                    }
                }
                break;
            case JsonArray array:
                foreach (var item in array) RedactNode(item);
                break;
        }
    }

    /// <summary>使用独立作用域写入审计日志，避免与业务 DbContext 的事务或异常状态相互影响。</summary>
    private async Task WriteLogAsync(HttpContext http, string module, string action, string? summary,
        bool success, string? errorMsg, long elapsedMs)
    {
        try
        {
            var username = http.User.Identity?.IsAuthenticated == true
                ? http.User.GetUsername()
                : ExtractUsername(summary) ?? "anonymous";
            int? userId = http.User.Identity?.IsAuthenticated == true && http.User.GetUserId() > 0
                ? http.User.GetUserId()
                : null;

            var log = new SysOperationLog
            {
                UserId = userId,
                Username = Truncate(username, 50),
                Module = Truncate(module, 50),
                Action = Truncate(action, 50),
                HttpMethod = http.Request.Method,
                RequestPath = Truncate(http.Request.Path.Value ?? string.Empty, 300),
                RequestSummary = summary,
                ClientIp = http.GetClientIp(),
                IsSuccess = success,
                ErrorMsg = errorMsg is null ? null : Truncate(errorMsg, 1000),
                ElapsedMs = elapsedMs,
                CreatedAt = DateTime.Now
            };

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.SysOperationLogs.Add(log);
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "写入系统操作日志失败：{Module}/{Action}", module, action);
        }
    }

    /// <summary>从未登录请求体（如登录接口）中提取 username，便于审计记录操作人。</summary>
    private static string? ExtractUsername(string? summary)
    {
        if (string.IsNullOrWhiteSpace(summary)) return null;
        try
        {
            var node = JsonNode.Parse(summary) as JsonObject;
            return node?["username"]?.GetValue<string>();
        }
        catch
        {
            return null;
        }
    }

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength];
}
