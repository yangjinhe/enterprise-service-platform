using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services.Jobs;

/// <summary>定时任务处理器策略接口：按 HandlerKey 路由到真实业务逻辑，返回本次执行输出说明。</summary>
public interface IJobHandler
{
    string Key { get; }
    Task<string> ExecuteAsync(AppDbContext db, CancellationToken cancellationToken);
}

/// <summary>NodeHealthCheckHandler：刷新全部服务节点的真实运行指标与 MySQL 探活结果。</summary>
public class NodeHealthCheckHandler : IJobHandler
{
    private readonly NodeHealthService _nodeHealthService;

    public NodeHealthCheckHandler(NodeHealthService nodeHealthService)
    {
        _nodeHealthService = nodeHealthService;
    }

    public string Key => "NodeHealthCheckHandler";

    public async Task<string> ExecuteAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var nodes = await _nodeHealthService.CheckAllAsync(cancellationToken);
        var healthy = nodes.Count(n => n.Status == NodeHealthStatus.HEALTHY);
        var degraded = nodes.Count(n => n.Status == NodeHealthStatus.DEGRADED);
        var down = nodes.Count(n => n.Status == NodeHealthStatus.DOWN);
        return $"节点巡检完成：共 {nodes.Count} 个，健康 {healthy}，降级 {degraded}，离线 {down}；心跳时间 {DateTime.Now:HH:mm:ss}";
    }
}

/// <summary>OrderTimeoutCheckHandler：扫描超过 24 小时仍未处理的草稿/待审核单据并输出巡检报告。</summary>
public class OrderTimeoutCheckHandler : IJobHandler
{
    public string Key => "OrderTimeoutCheckHandler";

    public async Task<string> ExecuteAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var cutoff = DateTime.Now.AddHours(-24);
        var docs = await db.BizDocuments.AsNoTracking()
            .Where(d => (d.Status == DocumentStatus.DRAFT || d.Status == DocumentStatus.PENDING_AUDIT)
                        && (d.SubmittedAt ?? d.CreatedAt) < cutoff)
            .OrderBy(d => d.CreatedAt)
            .Select(d => new { d.DocNo, d.Status })
            .ToListAsync(cancellationToken);
        if (docs.Count == 0)
        {
            return "未发现超过 24 小时未处理的草稿/待审核单据";
        }

        var detail = string.Join("、", docs.Take(10).Select(d => $"{d.DocNo}({BusinessLabels.DocumentStatus(d.Status)})"));
        return $"发现 {docs.Count} 条超时单据：{detail}{(docs.Count > 10 ? " 等" : string.Empty)}";
    }
}

/// <summary>ApiLogCleanupHandler：按 30 天保留策略清理过期 API 监控流水。</summary>
public class ApiLogCleanupHandler : IJobHandler
{
    public string Key => "ApiLogCleanupHandler";

    public async Task<string> ExecuteAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var cutoff = DateTime.Now.AddDays(-30);
        var deleted = await db.OpsApiLogs.Where(l => l.CreatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
        return $"已清理 {deleted} 条 30 天前的 API 监控日志（截止 {cutoff:yyyy-MM-dd HH:mm}）";
    }
}
