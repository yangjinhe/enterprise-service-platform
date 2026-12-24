using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.Data;
using EnterpriseServicePlatform.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>系统操作日志查询接口，支持操作人、模块、结果与时间范围筛选。</summary>
[ApiController]
[Route("api/sys/operation-logs")]
public class SysOperationLogsController : ControllerBase
{
    private readonly AppDbContext _db;

    public SysOperationLogsController(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>分页查询写操作审计日志（按时间倒序）。</summary>
    [HttpGet]
    [RequirePermission("sys:log:view")]
    public async Task<ApiResponse<PageResult<OperationLogDto>>> GetPaged([FromQuery] OperationLogQuery query)
    {
        query.Normalize();
        var source = _db.SysOperationLogs.AsNoTracking().AsQueryable();
        var username = query.Username?.Trim();
        if (!string.IsNullOrEmpty(username)) source = source.Where(l => l.Username.Contains(username));
        var module = query.Module?.Trim();
        if (!string.IsNullOrEmpty(module)) source = source.Where(l => l.Module == module);
        if (query.IsSuccess.HasValue) source = source.Where(l => l.IsSuccess == query.IsSuccess.Value);
        if (query.StartDate.HasValue) source = source.Where(l => l.CreatedAt >= query.StartDate.Value.Date);
        if (query.EndDate.HasValue)
        {
            // 结束日期按“含当天”处理，转换为次日零点前的半开区间。
            var endExclusive = query.EndDate.Value.Date.AddDays(1);
            source = source.Where(l => l.CreatedAt < endExclusive);
        }

        var total = await source.LongCountAsync();
        var logs = await source.OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync();
        return ApiResponse.Ok(new PageResult<OperationLogDto>
        {
            Items = logs.Select(l => new OperationLogDto
            {
                Id = l.Id,
                UserId = l.UserId,
                Username = l.Username,
                Module = l.Module,
                Action = l.Action,
                HttpMethod = l.HttpMethod,
                RequestPath = l.RequestPath,
                RequestSummary = l.RequestSummary,
                ClientIp = l.ClientIp,
                IsSuccess = l.IsSuccess,
                ErrorMsg = l.ErrorMsg,
                ElapsedMs = l.ElapsedMs,
                CreatedAt = l.CreatedAt
            }).ToList(),
            Total = total,
            Page = query.Page,
            PageSize = query.PageSize
        });
    }
}
