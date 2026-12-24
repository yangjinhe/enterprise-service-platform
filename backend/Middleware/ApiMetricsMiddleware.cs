using System.Diagnostics;
using System.Threading.Channels;
using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Middleware;

/// <summary>API 监控日志的内存队列，中间件只负责入队，由后台写入器批量落库以免阻塞主请求。</summary>
public class ApiLogQueue
{
    private readonly Channel<OpsApiLog> _channel = Channel.CreateBounded<OpsApiLog>(
        new BoundedChannelOptions(5000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public bool Enqueue(OpsApiLog log) => _channel.Writer.TryWrite(log);

    /// <summary>尝试非阻塞读取一条日志，供写入器聚合小批量后一次落库。</summary>
    public bool TryRead(out OpsApiLog log) => _channel.Reader.TryRead(out log!);

    public IAsyncEnumerable<OpsApiLog> ReadAllAsync(CancellationToken cancellationToken)
        => _channel.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>后台消费 API 监控队列并写入 ops_api_logs 的托管服务。</summary>
public class ApiLogWriterService : BackgroundService
{
    private readonly ApiLogQueue _queue;
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly ILogger<ApiLogWriterService> _logger;

    public ApiLogWriterService(ApiLogQueue queue, IDbContextFactory<AppDbContext> dbFactory, ILogger<ApiLogWriterService> logger)
    {
        _queue = queue;
        _dbFactory = dbFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<OpsApiLog>(64);
        try
        {
            await foreach (var log in _queue.ReadAllAsync(stoppingToken))
            {
                batch.Add(log);
                // 稍作聚合，把短时间内的零散请求合并为一次 SaveChanges，减少数据库往返。
                while (batch.Count < 32 && _queue.TryRead(out var more))
                {
                    batch.Add(more);
                }

                await FlushAsync(batch, stoppingToken);
                batch.Clear();
            }
        }
        catch (OperationCanceledException)
        {
            // 应用正常停止，无需记录错误。
        }
    }

    /// <summary>把一批监控日志写入数据库，失败只记录警告，不影响主请求链路。</summary>
    private async Task FlushAsync(List<OpsApiLog> logs, CancellationToken cancellationToken)
    {
        if (logs.Count == 0) return;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            db.OpsApiLogs.AddRange(logs);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "写入 API 监控日志失败，本批 {Count} 条日志被丢弃", logs.Count);
        }
    }
}

/// <summary>API 监控中间件：记录所有 /api/** 请求的真实耗时与状态码，排除监控页自身轮询与健康检查。</summary>
public class ApiMetricsMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ApiLogQueue _queue;

    public ApiMetricsMiddleware(RequestDelegate next, ApiLogQueue queue)
    {
        _next = next;
        _queue = queue;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (!path.StartsWith("/api", StringComparison.OrdinalIgnoreCase) || IsExcluded(path))
        {
            await _next(context);
            return;
        }

        var stopwatch = Stopwatch.StartNew();
        var statusCode = 500;
        try
        {
            await _next(context);
            statusCode = context.Response.StatusCode;
        }
        finally
        {
            stopwatch.Stop();
            var userId = context.User.Identity?.IsAuthenticated == true ? context.User.GetUserId() : (int?)null;
            _queue.Enqueue(new OpsApiLog
            {
                Method = context.Request.Method,
                Path = Truncate(path, 300),
                StatusCode = statusCode,
                ElapsedMs = (int)Math.Min(int.MaxValue, stopwatch.ElapsedMilliseconds),
                ClientIp = context.GetClientIp(),
                UserId = userId is > 0 ? userId : null,
                TraceId = Truncate(context.TraceIdentifier, 64),
                CreatedAt = DateTime.Now
            });
        }
    }

    /// <summary>判断是否属于需要排除采集的路径，防止监控页查询自身造成日志爆炸。</summary>
    private static bool IsExcluded(string path)
    {
        return path.StartsWith("/api/ops/api-logs", StringComparison.OrdinalIgnoreCase)
               || path.StartsWith("/api/ops/api-metrics", StringComparison.OrdinalIgnoreCase)
               || path.StartsWith("/api/health", StringComparison.OrdinalIgnoreCase);
    }

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength];
}
