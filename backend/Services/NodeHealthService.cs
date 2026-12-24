using System.Diagnostics;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace EnterpriseServicePlatform.Services;

/// <summary>当前 .NET 进程的实时指标快照。</summary>
public record ProcessSnapshot(double CpuPercent, double MemoryMb, double GcHeapMb, int ThreadCount, TimeSpan Uptime, int HandleCount);

/// <summary>进程指标采集器：通过两次采样之间的 CPU 时间差计算真实 CPU 占用，并读取工作集、GC 堆、线程数。</summary>
public class ProcessMetricsCollector
{
    private readonly object _gate = new();
    private TimeSpan _prevCpu;
    private DateTime _prevAt;
    private bool _hasPrev;

    /// <summary>采集一次进程快照；首次调用使用进程生命周期平均 CPU，后续使用两次调用的增量 CPU。</summary>
    public ProcessSnapshot Capture()
    {
        lock (_gate)
        {
            using var process = Process.GetCurrentProcess();
            var now = DateTime.UtcNow;
            var cpuTime = process.TotalProcessorTime;
            var startUtc = process.StartTime.ToUniversalTime();
            double cpuPercent;
            if (!_hasPrev)
            {
                var lifeSeconds = Math.Max(0.1, (now - startUtc).TotalSeconds);
                cpuPercent = cpuTime.TotalSeconds / lifeSeconds / Environment.ProcessorCount * 100.0;
                _hasPrev = true;
            }
            else
            {
                var deltaSeconds = (now - _prevAt).TotalSeconds;
                cpuPercent = deltaSeconds <= 0
                    ? 0
                    : (cpuTime - _prevCpu).TotalSeconds / deltaSeconds / Environment.ProcessorCount * 100.0;
            }
            _prevCpu = cpuTime;
            _prevAt = now;

            process.Refresh();
            return new ProcessSnapshot(
                Math.Round(Math.Clamp(cpuPercent, 0, 100), 2),
                Math.Round(process.WorkingSet64 / 1048576.0, 2),
                Math.Round(GC.GetTotalMemory(false) / 1048576.0, 2),
                process.Threads.Count,
                now - startUtc,
                process.HandleCount);
        }
    }
}

/// <summary>服务节点健康巡检：采集 .NET 进程真实指标、MySQL 探活延迟与连接数、权限缓存命中率并更新节点表。</summary>
public class NodeHealthService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly IConfiguration _configuration;
    private readonly ProcessMetricsCollector _processMetrics;
    private readonly CacheMetrics _cacheMetrics;
    private readonly ILogger<NodeHealthService> _logger;

    public NodeHealthService(IDbContextFactory<AppDbContext> dbFactory, IConfiguration configuration,
        ProcessMetricsCollector processMetrics, CacheMetrics cacheMetrics, ILogger<NodeHealthService> logger)
    {
        _dbFactory = dbFactory;
        _configuration = configuration;
        _processMetrics = processMetrics;
        _cacheMetrics = cacheMetrics;
        _logger = logger;
    }

    /// <summary>立即巡检所有节点并持久化指标，返回最新节点状态；MySQL 探活失败不会抛出异常，而是把节点标记为 DOWN。</summary>
    public async Task<List<ServiceNodeDto>> CheckAllAsync(CancellationToken cancellationToken = default)
    {
        var snapshot = _processMetrics.Capture();
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var nodes = await db.OpsServiceNodes.OrderBy(n => n.Id).ToListAsync(cancellationToken);

        // MySQL 探活只需执行一次，多个 MySQL 类型节点复用同一份探测结果。
        (bool Ok, int Connections, long LatencyMs, string? Error) mysqlProbe = default;
        if (nodes.Any(n => n.NodeType == NodeType.MYSQL))
        {
            mysqlProbe = await ProbeMySqlAsync(cancellationToken);
        }

        var now = DateTime.Now;
        foreach (var node in nodes)
        {
            node.LastHeartbeatAt = now;
            switch (node.NodeType)
            {
                case NodeType.MYSQL:
                    ApplyMySqlMetrics(node, mysqlProbe);
                    break;
                case NodeType.CACHE:
                    ApplyCacheMetrics(node, snapshot);
                    break;
                default:
                    ApplyProcessMetrics(node, snapshot);
                    break;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return nodes.Select(ToDto).ToList();
    }

    /// <summary>把真实进程指标写入网关、核心服务与同步工作节点；不同节点用额外指标区分展示重点。</summary>
    private static void ApplyProcessMetrics(OpsServiceNode node, ProcessSnapshot snapshot)
    {
        node.CpuPercent = (decimal)snapshot.CpuPercent;
        node.MemoryMb = (decimal)snapshot.MemoryMb;
        node.ActiveConnections = snapshot.ThreadCount;
        node.Status = snapshot.CpuPercent > 85 || snapshot.MemoryMb > 8192
            ? NodeHealthStatus.DEGRADED
            : NodeHealthStatus.HEALTHY;
        node.ExtraMetricLabel = node.NodeType switch
        {
            NodeType.GATEWAY => $"运行 {FormatUptime(snapshot.Uptime)} · 句柄 {snapshot.HandleCount}",
            NodeType.SYNC_WORKER => $"GC 堆 {snapshot.GcHeapMb:0.0} MB · 运行 {FormatUptime(snapshot.Uptime)}",
            _ => $"GC 堆 {snapshot.GcHeapMb:0.0} MB · 线程 {snapshot.ThreadCount}"
        };
    }

    /// <summary>缓存节点展示 IMemoryCache 权限缓存的真实命中率与 GC 堆占用。</summary>
    private void ApplyCacheMetrics(OpsServiceNode node, ProcessSnapshot snapshot)
    {
        node.CpuPercent = 0;
        node.MemoryMb = (decimal)snapshot.GcHeapMb;
        node.ActiveConnections = 0;
        node.Status = NodeHealthStatus.HEALTHY;
        node.ExtraMetricLabel = $"命中率 {_cacheMetrics.HitRate():0.0}% · 命中 {_cacheMetrics.Hits} / 未命中 {_cacheMetrics.Misses}";
    }

    /// <summary>根据 MySQL 探活结果更新连接数、状态与探活延迟。</summary>
    private static void ApplyMySqlMetrics(OpsServiceNode node, (bool Ok, int Connections, long LatencyMs, string? Error) probe)
    {
        node.CpuPercent = 0;
        node.MemoryMb = 0;
        if (!probe.Ok)
        {
            node.Status = NodeHealthStatus.DOWN;
            node.ActiveConnections = 0;
            node.ExtraMetricLabel = $"探活失败：{Truncate(probe.Error ?? "未知错误", 100)}";
            return;
        }
        node.Status = probe.LatencyMs > 300 ? NodeHealthStatus.DEGRADED : NodeHealthStatus.HEALTHY;
        node.ActiveConnections = probe.Connections;
        node.ExtraMetricLabel = probe.LatencyMs > 300 ? $"探活延迟 {probe.LatencyMs} ms（偏慢）" : $"探活延迟 {probe.LatencyMs} ms";
    }

    /// <summary>连接 MySQL 执行 SHOW STATUS LIKE 'Threads_connected'，返回活跃连接数与耗时。</summary>
    private async Task<(bool Ok, int Connections, long LatencyMs, string? Error)> ProbeMySqlAsync(CancellationToken cancellationToken)
    {
        var connectionString = _configuration.GetConnectionString("DefaultConnection");
        var stopwatch = Stopwatch.StartNew();
        try
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new InvalidOperationException("未配置数据库连接字符串");
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SHOW STATUS LIKE 'Threads_connected'";
            // SHOW STATUS 返回 Variable_name、Value 两列，Connect 数在第二列，不能用 ExecuteScalar（只会拿到列名）。
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var connections = 0;
            if (await reader.ReadAsync(cancellationToken))
            {
                int.TryParse(reader.GetValue(1)?.ToString(), out connections);
            }
            stopwatch.Stop();
            return (true, connections, stopwatch.ElapsedMilliseconds, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            stopwatch.Stop();
            _logger.LogWarning(ex, "MySQL 节点探活失败");
            return (false, 0, stopwatch.ElapsedMilliseconds, ex.Message);
        }
    }

    private static string FormatUptime(TimeSpan uptime)
    {
        if (uptime.TotalDays >= 1) return $"{(int)uptime.TotalDays}天{uptime.Hours}小时";
        if (uptime.TotalHours >= 1) return $"{(int)uptime.TotalHours}小时{uptime.Minutes}分";
        return $"{Math.Max(1, (int)uptime.TotalMinutes)}分钟";
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    /// <summary>实体转 DTO，供控制器与启动巡检返回。</summary>
    public static ServiceNodeDto ToDto(OpsServiceNode n) => new()
    {
        Id = n.Id,
        NodeName = n.NodeName,
        NodeType = n.NodeType,
        Endpoint = n.Endpoint,
        Status = n.Status,
        CpuPercent = n.CpuPercent,
        MemoryMb = n.MemoryMb,
        ActiveConnections = n.ActiveConnections,
        ExtraMetricLabel = n.ExtraMetricLabel,
        LastHeartbeatAt = n.LastHeartbeatAt
    };
}
