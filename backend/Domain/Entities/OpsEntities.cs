using EnterpriseServicePlatform.Domain.Enums;

namespace EnterpriseServicePlatform.Domain.Entities;

/// <summary>API 请求监控流水，由中间件异步写入，CreatedAt 建有索引以支撑时间范围聚合。</summary>
public class OpsApiLog
{
    public long Id { get; set; }
    public string Method { get; set; } = "GET";
    public string Path { get; set; } = string.Empty;
    public int StatusCode { get; set; }
    public int ElapsedMs { get; set; }
    public string? ClientIp { get; set; }
    public int? UserId { get; set; }
    public string? TraceId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>后端服务节点，保存最近一次真实巡检得到的指标。</summary>
public class OpsServiceNode
{
    public int Id { get; set; }
    public string NodeName { get; set; } = string.Empty;
    public NodeType NodeType { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public NodeHealthStatus Status { get; set; } = NodeHealthStatus.HEALTHY;
    public decimal CpuPercent { get; set; }
    public decimal MemoryMb { get; set; }
    public int ActiveConnections { get; set; }
    public string? ExtraMetricLabel { get; set; }
    public DateTime LastHeartbeatAt { get; set; } = DateTime.Now;
}

/// <summary>数据同步任务定义与最近一次执行结果。</summary>
public class OpsSyncTask
{
    public int Id { get; set; }
    public string TaskCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string SourceTarget { get; set; } = string.Empty;
    public SyncTaskStatus LastStatus { get; set; } = SyncTaskStatus.IDLE;
    public int ProcessedCount { get; set; }
    public long DurationMs { get; set; }
    public DateTime? LastRunAt { get; set; }
    public string? LastMessage { get; set; }
}

/// <summary>定时调度任务配置，NextRunAt 到点后由后台调度器触发。</summary>
public class OpsScheduledJob
{
    public int Id { get; set; }
    public string JobCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string HandlerKey { get; set; } = string.Empty;
    public int IntervalSeconds { get; set; } = 60;
    public bool IsEnabled { get; set; } = true;
    public DateTime? LastRunAt { get; set; }
    public DateTime? NextRunAt { get; set; }
    public JobLastStatus LastStatus { get; set; } = JobLastStatus.IDLE;
    public string? Description { get; set; }

    public List<OpsJobLog> Logs { get; set; } = new();
}

/// <summary>定时任务执行日志，保留每次 AUTO/MANUAL 触发的耗时与输出。</summary>
public class OpsJobLog
{
    public long Id { get; set; }
    public int JobId { get; set; }
    public TriggerType TriggerType { get; set; }
    public JobLogStatus Status { get; set; }
    public long DurationMs { get; set; }
    public string OutputMessage { get; set; } = string.Empty;
    public DateTime ExecutedAt { get; set; } = DateTime.Now;

    public OpsScheduledJob? Job { get; set; }
}
