using System.Collections.Concurrent;
using System.Diagnostics;
using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Services.Sync;

/// <summary>同步任务执行服务：按 TaskCode 路由处理器、防止同一任务并发重入，并持久化耗时与处理结果。</summary>
public class SyncTaskService
{
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> Gates = new();
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly Dictionary<string, ISyncTaskHandler> _handlers;
    private readonly ILogger<SyncTaskService> _logger;

    public SyncTaskService(IDbContextFactory<AppDbContext> dbFactory, IEnumerable<ISyncTaskHandler> handlers,
        ILogger<SyncTaskService> logger)
    {
        _dbFactory = dbFactory;
        _handlers = handlers.ToDictionary(h => h.TaskCode, StringComparer.OrdinalIgnoreCase);
        _logger = logger;
    }

    /// <summary>查询全部数据同步任务及其最近一次执行结果。</summary>
    public async Task<List<SyncTaskDto>> GetAllAsync()
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        var tasks = await db.OpsSyncTasks.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
        return tasks.Select(ToDto).ToList();
    }

    /// <summary>立即执行指定同步任务；同一任务正在执行时快速失败，异常会落库为 FAILED 并抛出业务错误。</summary>
    public async Task<SyncTaskDto> RunAsync(int id, CancellationToken cancellationToken = default)
    {
        var gate = Gates.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(0, cancellationToken))
        {
            throw new BizException("该同步任务正在执行中，请稍后再试");
        }

        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var task = await db.OpsSyncTasks.FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
                       ?? throw BizException.NotFound("同步任务不存在");
            if (!_handlers.TryGetValue(task.TaskCode, out var handler))
            {
                throw new BizException($"未找到同步任务处理器：{task.TaskCode}", 500);
            }

            task.LastStatus = SyncTaskStatus.RUNNING;
            await db.SaveChangesAsync(cancellationToken);

            var stopwatch = Stopwatch.StartNew();
            try
            {
                var result = await handler.ExecuteAsync(db, cancellationToken);
                stopwatch.Stop();
                task.LastStatus = SyncTaskStatus.SUCCESS;
                task.ProcessedCount = result.ProcessedCount;
                task.DurationMs = stopwatch.ElapsedMilliseconds;
                task.LastRunAt = DateTime.Now;
                task.LastMessage = Truncate(result.Message, 500);
                await db.SaveChangesAsync(cancellationToken);
                return ToDto(task);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                stopwatch.Stop();
                _logger.LogError(ex, "同步任务 {TaskCode} 执行失败", task.TaskCode);
                // 处理器的失败可能污染当前上下文跟踪状态，改用全新上下文可靠写入 FAILED 结果。
                await MarkFailedAsync(id, stopwatch.ElapsedMilliseconds, ex.Message);
                throw new BizException($"同步任务执行失败：{ex.Message}", 500);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>使用独立上下文记录任务失败状态，避免异常事务影响状态落库。</summary>
    private async Task MarkFailedAsync(int id, long elapsedMs, string error)
    {
        try
        {
            await using var failDb = await _dbFactory.CreateDbContextAsync();
            var task = await failDb.OpsSyncTasks.FirstOrDefaultAsync(t => t.Id == id);
            if (task is null) return;
            task.LastStatus = SyncTaskStatus.FAILED;
            task.ProcessedCount = 0;
            task.DurationMs = elapsedMs;
            task.LastRunAt = DateTime.Now;
            task.LastMessage = Truncate($"执行失败：{error}", 500);
            await failDb.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "记录同步任务失败状态时出错：{Id}", id);
        }
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private static SyncTaskDto ToDto(Domain.Entities.OpsSyncTask t) => new()
    {
        Id = t.Id,
        TaskCode = t.TaskCode,
        Name = t.Name,
        SourceTarget = t.SourceTarget,
        LastStatus = t.LastStatus,
        ProcessedCount = t.ProcessedCount,
        DurationMs = t.DurationMs,
        LastRunAt = t.LastRunAt,
        LastMessage = t.LastMessage
    };
}
