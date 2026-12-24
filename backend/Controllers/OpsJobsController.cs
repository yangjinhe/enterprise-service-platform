using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.Domain.Entities;
using EnterpriseServicePlatform.Domain.Enums;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services.Jobs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>任务调度中心接口：任务 CRUD、启停、立即触发一次与执行日志查询。</summary>
[ApiController]
[Route("api/ops/jobs")]
public class OpsJobsController : ControllerBase
{
    private static readonly SemaphoreSlim CodeLock = new(1, 1);
    private readonly AppDbContext _db;
    private readonly JobExecutionService _executor;
    private readonly HashSet<string> _handlerKeys;

    public OpsJobsController(AppDbContext db, JobExecutionService executor, IEnumerable<IJobHandler> handlers)
    {
        _db = db;
        _executor = executor;
        _handlerKeys = handlers.Select(h => h.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>读取全部定时任务（按 ID 升序）。</summary>
    [HttpGet]
    [RequirePermission("ops:job:view")]
    public async Task<ApiResponse<List<JobDto>>> GetAll()
    {
        var jobs = await _db.OpsScheduledJobs.AsNoTracking().OrderBy(j => j.Id).ToListAsync();
        return ApiResponse.Ok(jobs.Select(ToDto).ToList());
    }

    /// <summary>新增定时任务，任务编号自动生成，按启用状态计算下次执行时间。</summary>
    [HttpPost]
    [RequirePermission("ops:job:manage")]
    [Audit("任务调度", "新增任务")]
    public async Task<ApiResponse<JobDto>> Create([FromBody] SaveJobRequest request)
    {
        EnsureHandler(request.HandlerKey);
        var job = await WithCodeLockAsync(async () =>
        {
            var now = DateTime.Now;
            var entity = new OpsScheduledJob
            {
                JobCode = await GenerateJobCodeAsync(),
                Name = request.Name.Trim(),
                HandlerKey = NormalizeHandler(request.HandlerKey),
                IntervalSeconds = request.IntervalSeconds,
                IsEnabled = request.IsEnabled,
                NextRunAt = request.IsEnabled ? now.AddSeconds(request.IntervalSeconds) : null,
                LastStatus = JobLastStatus.IDLE,
                Description = Clean(request.Description)
            };
            _db.OpsScheduledJobs.Add(entity);
            await _db.SaveChangesAsync();
            return entity;
        });
        return ApiResponse.Ok(ToDto(job));
    }

    /// <summary>编辑定时任务配置并重新计算下次执行时间。</summary>
    [HttpPut("{id:int}")]
    [RequirePermission("ops:job:manage")]
    [Audit("任务调度", "修改任务")]
    public async Task<ApiResponse<JobDto>> Update(int id, [FromBody] SaveJobRequest request)
    {
        var job = await _db.OpsScheduledJobs.FirstOrDefaultAsync(j => j.Id == id)
                  ?? throw BizException.NotFound("定时任务不存在");
        EnsureHandler(request.HandlerKey);
        job.Name = request.Name.Trim();
        job.HandlerKey = NormalizeHandler(request.HandlerKey);
        job.IntervalSeconds = request.IntervalSeconds;
        job.IsEnabled = request.IsEnabled;
        job.Description = Clean(request.Description);
        job.NextRunAt = job.IsEnabled ? DateTime.Now.AddSeconds(job.IntervalSeconds) : null;
        await _db.SaveChangesAsync();
        return ApiResponse.Ok(ToDto(job));
    }

    /// <summary>切换任务启停状态；停用时清空下次执行时间，启用时从现在起按间隔排期。</summary>
    [HttpPost("{id:int}/toggle")]
    [RequirePermission("ops:job:manage")]
    [Audit("任务调度", "切换任务状态")]
    public async Task<ApiResponse<JobDto>> Toggle(int id)
    {
        var job = await _db.OpsScheduledJobs.FirstOrDefaultAsync(j => j.Id == id)
                  ?? throw BizException.NotFound("定时任务不存在");
        job.IsEnabled = !job.IsEnabled;
        job.NextRunAt = job.IsEnabled ? DateTime.Now.AddSeconds(job.IntervalSeconds) : null;
        await _db.SaveChangesAsync();
        return ApiResponse.Ok(ToDto(job));
    }

    /// <summary>立即触发一次任务（MANUAL），返回最新任务状态与本次执行日志。</summary>
    [HttpPost("{id:int}/trigger")]
    [RequirePermission("ops:job:trigger")]
    [Audit("任务调度", "立即触发任务")]
    public async Task<ApiResponse<JobTriggerResultDto>> Trigger(int id)
    {
        var log = await _executor.ExecuteAsync(id, TriggerType.MANUAL, HttpContext.RequestAborted,
            throwOnBusy: true, throwOnFailure: true);
        var job = await _db.OpsScheduledJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == id)
                  ?? throw BizException.NotFound("定时任务不存在");
        return ApiResponse.Ok(new JobTriggerResultDto { Job = ToDto(job), Log = log! });
    }

    /// <summary>分页查询指定任务的执行日志（按执行时间倒序）。</summary>
    [HttpGet("{id:int}/logs")]
    [RequirePermission("ops:job:log")]
    public async Task<ApiResponse<PageResult<JobLogDto>>> GetLogs(int id, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        var exists = await _db.OpsScheduledJobs.AsNoTracking().AnyAsync(j => j.Id == id);
        if (!exists) throw BizException.NotFound("定时任务不存在");
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var source = _db.OpsJobLogs.AsNoTracking().Where(l => l.JobId == id);
        var total = await source.LongCountAsync();
        var logs = await source.OrderByDescending(l => l.ExecutedAt).ThenByDescending(l => l.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        return ApiResponse.Ok(new PageResult<JobLogDto>
        {
            Items = logs.Select(JobExecutionService.ToDto).ToList(),
            Total = total,
            Page = page,
            PageSize = pageSize
        });
    }

    /// <summary>校验处理器 Key 是否属于已注册的真实 Job Handler。</summary>
    private void EnsureHandler(string handlerKey)
    {
        if (!_handlerKeys.Contains(handlerKey.Trim()))
        {
            throw new BizException("不支持的任务处理器，请从列表中选择");
        }
    }

    private string NormalizeHandler(string handlerKey)
        => _handlerKeys.First(k => string.Equals(k, handlerKey.Trim(), StringComparison.OrdinalIgnoreCase));

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    /// <summary>在进程内锁保护下按 JOB-001 规则生成任务编号并落库，确保并发的编号查询看不到未提交数据时也不会重号。</summary>
    private async Task<T> WithCodeLockAsync<T>(Func<Task<T>> action)
    {
        await CodeLock.WaitAsync();
        try
        {
            return await action();
        }
        finally
        {
            CodeLock.Release();
        }
    }

    /// <summary>按现有 JOB-xxx 的最大数字后缀递增生成任务编号。</summary>
    private async Task<string> GenerateJobCodeAsync()
    {
        var codes = await _db.OpsScheduledJobs.AsNoTracking()
            .Where(j => j.JobCode.StartsWith("JOB-"))
            .Select(j => j.JobCode)
            .ToListAsync();
        var max = codes.Select(code => int.TryParse(code[4..], out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return $"JOB-{(max + 1):D3}";
    }

    private static JobDto ToDto(OpsScheduledJob j) => new()
    {
        Id = j.Id,
        JobCode = j.JobCode,
        Name = j.Name,
        HandlerKey = j.HandlerKey,
        IntervalSeconds = j.IntervalSeconds,
        IsEnabled = j.IsEnabled,
        LastRunAt = j.LastRunAt,
        NextRunAt = j.NextRunAt,
        LastStatus = j.LastStatus,
        Description = j.Description
    };
}
