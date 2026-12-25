using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>绩效自动核算接口：月度指标录入/调整、绩效汇总与明细查询；普通员工仅能查看本人数据。</summary>
[ApiController]
[Route("api/performance")]
public class PerformanceController : ControllerBase
{
    private readonly PerformanceService _performanceService;

    public PerformanceController(PerformanceService performanceService)
    {
        _performanceService = performanceService;
    }

    /// <summary>查询指定月份绩效汇总与未配置指标的员工列表，按当前账号数据范围过滤。</summary>
    [HttpGet("summary")]
    [RequirePermission("perf:view")]
    public async Task<ApiResponse<PerformanceSummaryDto>> Summary([FromQuery] string? month)
        => ApiResponse.Ok(await _performanceService.GetSummaryAsync(month, CurrentOperator()));

    /// <summary>查询指定员工某月绩效明细及当月贡献的线索、商机与已完成订单。</summary>
    [HttpGet("detail")]
    [RequirePermission("perf:view")]
    public async Task<ApiResponse<PerformanceDetailDto>> Detail([FromQuery] string? month, [FromQuery] int? userId)
        => ApiResponse.Ok(await _performanceService.GetDetailAsync(month, userId, CurrentOperator()));

    /// <summary>录入月度绩效指标。</summary>
    [HttpPost("targets")]
    [RequirePermission("perf:target:manage")]
    [Audit("绩效管理", "录入绩效指标")]
    public async Task<ApiResponse<PerformanceItemDto>> CreateTarget([FromBody] SavePerformanceTargetRequest request)
        => ApiResponse.Ok(await _performanceService.CreateTargetAsync(request, CurrentOperator()));

    /// <summary>调整已录入的月度绩效指标。</summary>
    [HttpPut("targets/{id:int}")]
    [RequirePermission("perf:target:manage")]
    [Audit("绩效管理", "调整绩效指标")]
    public async Task<ApiResponse<PerformanceItemDto>> UpdateTarget(int id, [FromBody] SavePerformanceTargetRequest request)
        => ApiResponse.Ok(await _performanceService.UpdateTargetAsync(id, request, CurrentOperator()));

    /// <summary>从 JWT Claims 构造当前操作人信息。</summary>
    private OperatorInfo CurrentOperator() => new(User.GetUserId(), User.GetRealName(), User.GetUsername());
}
