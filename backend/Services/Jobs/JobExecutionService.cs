using System.Collections.Concurrent;
using System.Diagnostics;
using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services.Jobs;

/// <summary>定时任务执行器：统一处理 AUTO/MANUAL 触发、按任务防重入、记录执行日志并推进 NextRunAt。</summary>
public class JobExecutionService
{
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> Gates = new();
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly Dictionary<string, IJobHandler> _handlers;
    private readonly ILogger<JobExecutionService> _logger;

    public JobExecutionService(IDbContextFactory<AppDbContext> dbFactory, IEnumerable<IJobHandler> handlers,
        ILogger<JobExecutionService> logger)
    {
        _dbFactory = dbFactory;
        _handlers = handlers.ToDictionary(h => h.Key, StringComparer.OrdinalIgnoreCase);
        _logger = logger;
    }

    /// <summary>
    /// 执行指定任务并写入 ops_job_logs。<paramref name="throwOnBusy"/> 为 true 时任务运行中抛出业务错误；
    /// <paramref name="throwOnFailure"/> 为 true 时执行失败在落库后抛出业务错误（用于人工触发接口）。
    /// 任务正被占用且不抛错时返回 null（供调度器跳过）。
    /// </summary>
    public async Task<JobLogDto?> ExecuteAsync(int jobId, TriggerType trigger, CancellationToken cancellationToken = default,
        bool throwOnBusy = false, bool throwOnFailure = false)
    {
        var gate = Gates.GetOrAdd(jobId, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(0, cancellationToken))
        {
            if (throwOnBusy) throw new BizException("任务正在执行中，请稍后再试");
            return null;
        }

        try
        {
            // 状态上下文与执行上下文分离：处理器内部即使发生异常或执行原生 SQL，也不会污染任务状态的更新。
            await using var stateDb = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var job = await stateDb.OpsScheduledJobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);
            if (job is null)
            {
                if (trigger == TriggerType.MANUAL) throw BizException.NotFound("定时任务不存在");
                return null;
            }

            var stopwatch = Stopwatch.StartNew();
            string output;
            JobLogStatus status;
            try
            {
                if (!_handlers.TryGetValue(job.HandlerKey, out var handler))
                {
                    throw new InvalidOperationException($"未注册的任务处理器：{job.HandlerKey}");
                }
                await using var handlerDb = await _dbFactory.CreateDbContextAsync(cancellationToken);
                output = await handler.ExecuteAsync(handlerDb, cancellationToken);
                status = JobLogStatus.SUCCESS;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // 应用正在停止，不写入半截执行结果，下一次调度会继续执行。
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "定时任务 {JobCode}（{Trigger}）执行失败", job.JobCode, trigger);
                status = JobLogStatus.FAILED;
                output = $"执行失败：{ex.Message}";
            }
            stopwatch.Stop();

            var now = DateTime.Now;
            job.LastRunAt = now;
            job.LastStatus = status == JobLogStatus.SUCCESS ? JobLastStatus.SUCCESS : JobLastStatus.FAILED;
            job.NextRunAt = job.IsEnabled ? now.AddSeconds(job.IntervalSeconds) : null;
            var log = new OpsJobLog
            {
                JobId = job.Id,
                TriggerType = trigger,
                Status = status,
                DurationMs = stopwatch.ElapsedMilliseconds,
                OutputMessage = Truncate(output, 4000),
                ExecutedAt = now
            };
            stateDb.OpsJobLogs.Add(log);
            await stateDb.SaveChangesAsync(cancellationToken);

            if (status == JobLogStatus.FAILED && throwOnFailure)
            {
                throw new BizException($"任务执行失败：{output}", 500);
            }
            return ToDto(log);
        }
        finally
        {
            gate.Release();
        }
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    /// <summary>执行日志实体转 DTO。</summary>
    public static JobLogDto ToDto(OpsJobLog log) => new()
    {
        Id = log.Id,
        JobId = log.JobId,
        TriggerType = log.TriggerType,
        Status = log.Status,
        DurationMs = log.DurationMs,
        OutputMessage = log.OutputMessage,
        ExecutedAt = log.ExecutedAt
    };
}

/// <summary>轻量级后台调度器：每 10 秒轮询一次启用的任务，把到点的任务交给 JobExecutionService 执行。</summary>
public class JobSchedulerService : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly ILogger<JobSchedulerService> _logger;

    public JobSchedulerService(IServiceScopeFactory scopeFactory, IDbContextFactory<AppDbContext> dbFactory,
        ILogger<JobSchedulerService> logger)
    {
        _scopeFactory = scopeFactory;
        _dbFactory = dbFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(PollInterval, stoppingToken);
                await using var db = await _dbFactory.CreateDbContextAsync(stoppingToken);
                var now = DateTime.Now;
                var dueIds = await db.OpsScheduledJobs.AsNoTracking()
                    .Where(j => j.IsEnabled && j.NextRunAt != null && j.NextRunAt <= now)
                    .OrderBy(j => j.NextRunAt)
                    .Select(j => j.Id)
                    .ToListAsync(stoppingToken);
                foreach (var jobId in dueIds)
                {
                    using var scope = _scopeFactory.CreateScope();
                    var executor = scope.ServiceProvider.GetRequiredService<JobExecutionService>();
                    // 调度器遇到正在运行的任务直接跳过，等待下一次轮询或本次执行完成时刷新 NextRunAt。
                    await executor.ExecuteAsync(jobId, TriggerType.AUTO, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "定时任务调度轮询发生异常");
            }
        }
    }
}
