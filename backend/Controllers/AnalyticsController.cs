using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>业务数据分析接口。</summary>
[ApiController]
[Route("api/analytics")]
public class AnalyticsController : ControllerBase
{
    private readonly AnalyticsService _analyticsService;

    public AnalyticsController(AnalyticsService analyticsService)
    {
        _analyticsService = analyticsService;
    }

    /// <summary>返回近 days 天（7/14/30）的业务分析聚合结果。</summary>
    [HttpGet("summary")]
    [RequirePermission("biz:analytics:view")]
    public async Task<ApiResponse<AnalyticsSummaryDto>> Summary([FromQuery] int days = 14)
        => ApiResponse.Ok(await _analyticsService.GetSummaryAsync(days));
}
