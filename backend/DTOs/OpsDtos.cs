using System.ComponentModel.DataAnnotations;
using EnterpriseServicePlatform.Domain.Enums;

namespace EnterpriseServicePlatform.DTOs;

/// <summary>API 调用明细查询条件。</summary>
public class ApiLogQuery : PagedQuery
{
    public string? Path { get; set; }
    public string? Method { get; set; }

    /// <summary>状态码分组，支持 2xx/3xx/4xx/5xx。</summary>
    public string? StatusGroup { get; set; }

    public int? MinElapsedMs { get; set; }
}

/// <summary>API 请求明细。</summary>
public class OpsApiLogDto
{
    public long Id { get; set; }
    public string Method { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public int StatusCode { get; set; }
    public int ElapsedMs { get; set; }
    public string? ClientIp { get; set; }
    public int? UserId { get; set; }
    public string? UserName { get; set; }
    public string? TraceId { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>慢接口排行项（按平均耗时倒序）。</summary>
public class SlowEndpointDto
{
    public string Method { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public int RequestCount { get; set; }
    public decimal AvgElapsedMs { get; set; }
    public int MaxElapsedMs { get; set; }
    public int ErrorCount { get; set; }
    public decimal ErrorRate { get; set; }
}

/// <summary>HTTP 状态码分布项。</summary>
public class StatusDistributionDto
{
    public int StatusCode { get; set; }
    public int Count { get; set; }
}

/// <summary>API 接口监控总览。</summary>
public class ApiMetricsDto
{
    public long TotalRequests { get; set; }
    public decimal SuccessRate { get; set; }
    public decimal ErrorRate { get; set; }
    public decimal AvgElapsedMs { get; set; }
    public int P95ElapsedMs { get; set; }
    public List<SlowEndpointDto> SlowEndpoints { get; set; } = new();
    public List<StatusDistributionDto> StatusDistribution { get; set; } = new();
}

/// <summary>服务节点状态返回模型。</summary>
public class ServiceNodeDto
{
    public int Id { get; set; }
    public string NodeName { get; set; } = string.Empty;
    public NodeType NodeType { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public NodeHealthStatus Status { get; set; }
    public decimal CpuPercent { get; set; }
    public decimal MemoryMb { get; set; }
    public int ActiveConnections { get; set; }
    public string? ExtraMetricLabel { get; set; }
    public DateTime LastHeartbeatAt { get; set; }
}

/// <summary>数据同步任务返回模型。</summary>
public class SyncTaskDto
{
    public int Id { get; set; }
    public string TaskCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string SourceTarget { get; set; } = string.Empty;
    public SyncTaskStatus LastStatus { get; set; }
    public int ProcessedCount { get; set; }
    public long DurationMs { get; set; }
    public DateTime? LastRunAt { get; set; }
    public string? LastMessage { get; set; }
}

/// <summary>定时调度任务返回模型。</summary>
public class JobDto
{
    public int Id { get; set; }
    public string JobCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string HandlerKey { get; set; } = string.Empty;
    public int IntervalSeconds { get; set; }
    public bool IsEnabled { get; set; }
    public DateTime? LastRunAt { get; set; }
    public DateTime? NextRunAt { get; set; }
    public JobLastStatus LastStatus { get; set; }
    public string? Description { get; set; }
}

/// <summary>新增/编辑定时任务请求。</summary>
public class SaveJobRequest
{
    [Required(ErrorMessage = "请输入任务名称")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "任务名称长度需为 2-100 个字符")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "请选择任务处理器")]
    [StringLength(100)]
    public string HandlerKey { get; set; } = string.Empty;

    [Range(10, 86400, ErrorMessage = "执行间隔需在 10-86400 秒之间")]
    public int IntervalSeconds { get; set; } = 60;

    public bool IsEnabled { get; set; } = true;

    [StringLength(500, ErrorMessage = "任务描述不能超过 500 个字符")]
    public string? Description { get; set; }
}

/// <summary>定时任务执行日志返回模型。</summary>
public class JobLogDto
{
    public long Id { get; set; }
    public int JobId { get; set; }
    public TriggerType TriggerType { get; set; }
    public JobLogStatus Status { get; set; }
    public long DurationMs { get; set; }
    public string OutputMessage { get; set; } = string.Empty;
    public DateTime ExecutedAt { get; set; }
}

/// <summary>人工立即触发任务后的返回结果。</summary>
public class JobTriggerResultDto
{
    public JobDto Job { get; set; } = new();
    public JobLogDto Log { get; set; } = new();
}
