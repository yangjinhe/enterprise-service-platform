using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>首页工作台接口：KPI 总览、近 N 天趋势与服务节点面板。</summary>
[ApiController]
[Route("api/dashboard")]
public class DashboardController : ControllerBase
{
    private readonly DashboardService _dashboardService;

    public DashboardController(DashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    /// <summary>返回工作台顶部 KPI 聚合数据。</summary>
    [HttpGet("overview")]
    [RequirePermission("dashboard:view")]
    public async Task<ApiResponse<DashboardOverviewDto>> Overview()
        => ApiResponse.Ok(await _dashboardService.GetOverviewAsync());

    /// <summary>返回近 days 天（默认 14 天）的业务单据量与 API 调用量趋势。</summary>
    [HttpGet("trends")]
    [RequirePermission("dashboard:view")]
    public async Task<ApiResponse<List<TrendPointDto>>> Trends([FromQuery] int days = 14)
        => ApiResponse.Ok(await _dashboardService.GetTrendsAsync(days));

    /// <summary>返回后端服务节点当前状态列表。</summary>
    [HttpGet("nodes")]
    [RequirePermission("dashboard:view")]
    public async Task<ApiResponse<List<ServiceNodeDto>>> Nodes()
        => ApiResponse.Ok(await _dashboardService.GetNodesAsync());
}
