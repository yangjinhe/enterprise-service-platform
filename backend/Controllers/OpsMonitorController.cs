using System.Text.RegularExpressions;
using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using EnterpriseServicePlatform.Services.Sync;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>运维监控接口：API 调用明细与指标、服务节点巡检、数据同步任务执行。</summary>
[ApiController]
[Route("api/ops")]
public class OpsMonitorController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly NodeHealthService _nodeHealthService;
    private readonly SyncTaskService _syncTaskService;

    public OpsMonitorController(AppDbContext db, NodeHealthService nodeHealthService, SyncTaskService syncTaskService)
    {
        _db = db;
        _nodeHealthService = nodeHealthService;
        _syncTaskService = syncTaskService;
    }

    /// <summary>分页查询 API 调用明细，支持路径关键字、请求方法、状态码分组与最小耗时筛选。</summary>
    [HttpGet("api-logs")]
    [RequirePermission("ops:api:view")]
    public async Task<ApiResponse<PageResult<OpsApiLogDto>>> GetApiLogs([FromQuery] ApiLogQuery query)
    {
        query.Normalize();
        var source = _db.OpsApiLogs.AsNoTracking().AsQueryable();
        var path = query.Path?.Trim();
        if (!string.IsNullOrEmpty(path)) source = source.Where(l => l.Path.Contains(path));
        var method = query.Method?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(method)) source = source.Where(l => l.Method == method);
        if (!string.IsNullOrWhiteSpace(query.StatusGroup) && Regex.IsMatch(query.StatusGroup.Trim(), "^[1-5]xx$", RegexOptions.IgnoreCase))
        {
            var hundred = (query.StatusGroup.Trim()[0] - '0') * 100;
            source = source.Where(l => l.StatusCode >= hundred && l.StatusCode < hundred + 100);
        }
        if (query.MinElapsedMs is > 0) source = source.Where(l => l.ElapsedMs >= query.MinElapsedMs.Value);

        var total = await source.LongCountAsync();
        var logs = await source.OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync();
        var userIds = logs.Where(l => l.UserId.HasValue).Select(l => l.UserId!.Value).Distinct().ToList();
        var names = userIds.Count == 0
            ? new Dictionary<int, string>()
            : await _db.SysUsers.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username);

        return ApiResponse.Ok(new PageResult<OpsApiLogDto>
        {
            Items = logs.Select(l => new OpsApiLogDto
            {
                Id = l.Id,
                Method = l.Method,
                Path = l.Path,
                StatusCode = l.StatusCode,
                ElapsedMs = l.ElapsedMs,
                ClientIp = l.ClientIp,
                UserId = l.UserId,
                UserName = l.UserId.HasValue ? names.GetValueOrDefault(l.UserId.Value) : null,
                TraceId = l.TraceId,
                CreatedAt = l.CreatedAt
            }).ToList(),
            Total = total,
            Page = query.Page,
            PageSize = query.PageSize
        });
    }

    /// <summary>实时计算 API 总量、成功率、错误率、平均与 P95 延迟、慢接口 Top 10 及状态码分布。</summary>
    [HttpGet("api-metrics")]
    [RequirePermission("ops:api:view")]
    public async Task<ApiResponse<ApiMetricsDto>> GetApiMetrics()
    {
        var source = _db.OpsApiLogs.AsNoTracking();
        var total = await source.LongCountAsync();
        var success = await source.LongCountAsync(l => l.StatusCode >= 200 && l.StatusCode < 400);
        var errorCount = total - success;
        var avg = await source.AverageAsync(l => (double?)l.ElapsedMs) ?? 0d;
        var elapsed = await source.Select(l => l.ElapsedMs).ToListAsync();
        elapsed.Sort();
        var p95 = elapsed.Count == 0 ? 0 : elapsed[Math.Clamp((int)Math.Ceiling(0.95 * elapsed.Count) - 1, 0, elapsed.Count - 1)];

        var slowRaw = await source
            .GroupBy(l => new { l.Method, l.Path })
            .Select(g => new
            {
                g.Key.Method,
                g.Key.Path,
                RequestCount = g.Count(),
                AvgMs = g.Average(l => (double)l.ElapsedMs),
                MaxElapsedMs = g.Max(l => l.ElapsedMs),
                ErrorCount = g.Count(l => l.StatusCode >= 400)
            })
            .OrderByDescending(x => x.AvgMs)
            .Take(10)
            .ToListAsync();
        var slowEndpoints = slowRaw.Select(x => new SlowEndpointDto
        {
            Method = x.Method,
            Path = x.Path,
            RequestCount = x.RequestCount,
            AvgElapsedMs = Math.Round((decimal)x.AvgMs, 1),
            MaxElapsedMs = x.MaxElapsedMs,
            ErrorCount = x.ErrorCount,
            ErrorRate = x.RequestCount == 0 ? 0 : Math.Round(x.ErrorCount * 100m / x.RequestCount, 2)
        }).ToList();

        var statusRaw = await source.GroupBy(l => l.StatusCode)
            .Select(g => new { StatusCode = g.Key, Count = g.Count() })
            .OrderBy(x => x.StatusCode)
            .ToListAsync();

        return ApiResponse.Ok(new ApiMetricsDto
        {
            TotalRequests = total,
            SuccessRate = total == 0 ? 100m : Math.Round(success * 100m / total, 2),
            ErrorRate = total == 0 ? 0m : Math.Round(errorCount * 100m / total, 2),
            AvgElapsedMs = Math.Round((decimal)avg, 1),
            P95ElapsedMs = p95,
            SlowEndpoints = slowEndpoints,
            StatusDistribution = statusRaw.Select(x => new StatusDistributionDto { StatusCode = x.StatusCode, Count = x.Count }).ToList()
        });
    }

    /// <summary>读取服务节点当前落库状态（不触发额外探活）。</summary>
    [HttpGet("nodes")]
    [RequirePermission("ops:node:view")]
    public async Task<ApiResponse<List<ServiceNodeDto>>> GetNodes()
    {
        var nodes = await _db.OpsServiceNodes.AsNoTracking().OrderBy(n => n.Id).ToListAsync();
        return ApiResponse.Ok(nodes.Select(NodeHealthService.ToDto).ToList());
    }

    /// <summary>立即巡检全部服务节点并返回最新指标。</summary>
    [HttpPost("nodes/check")]
    [RequirePermission("ops:node:check")]
    [Audit("服务节点", "立即巡检")]
    public async Task<ApiResponse<List<ServiceNodeDto>>> CheckNodes()
        => ApiResponse.Ok(await _nodeHealthService.CheckAllAsync(HttpContext.RequestAborted));

    /// <summary>读取数据同步任务列表及最近一次执行结果。</summary>
    [HttpGet("sync-tasks")]
    [RequirePermission("ops:sync:view")]
    public async Task<ApiResponse<List<SyncTaskDto>>> GetSyncTasks()
        => ApiResponse.Ok(await _syncTaskService.GetAllAsync());

    /// <summary>立即执行指定数据同步任务。</summary>
    [HttpPost("sync-tasks/{id:int}/run")]
    [RequirePermission("ops:sync:run")]
    [Audit("数据同步", "立即同步")]
    public async Task<ApiResponse<SyncTaskDto>> RunSyncTask(int id)
        => ApiResponse.Ok(await _syncTaskService.RunAsync(id, HttpContext.RequestAborted));
}
