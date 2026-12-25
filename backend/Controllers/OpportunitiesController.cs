using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>商机接口：查询、直接创建、编辑、阶段推进与可关联订单选项。</summary>
[ApiController]
[Route("api/opportunities")]
public class OpportunitiesController : ControllerBase
{
    private readonly OpportunityService _opportunityService;

    public OpportunitiesController(OpportunityService opportunityService)
    {
        _opportunityService = opportunityService;
    }

    /// <summary>按关键字、阶段、归属销售分页查询商机。</summary>
    [HttpGet]
    [RequirePermission("biz:opportunity:view")]
    public async Task<ApiResponse<PageResult<OpportunityDto>>> GetPaged([FromQuery] OpportunityQuery query)
        => ApiResponse.Ok(await _opportunityService.GetPagedAsync(query));

    /// <summary>返回可被订单关联的商机下拉选项（未输单且尚未关联订单）。</summary>
    [HttpGet("options")]
    [RequirePermission("biz:opportunity:view")]
    public async Task<ApiResponse<List<OpportunityOptionDto>>> GetOptions()
        => ApiResponse.Ok(await _opportunityService.GetOptionsAsync());

    /// <summary>读取单个商机详情。</summary>
    [HttpGet("{id:int}")]
    [RequirePermission("biz:opportunity:view")]
    public async Task<ApiResponse<OpportunityDto>> Get(int id)
        => ApiResponse.Ok(await _opportunityService.GetAsync(id));

    /// <summary>直接创建商机。</summary>
    [HttpPost]
    [RequirePermission("biz:opportunity:manage")]
    [Audit("商机管理", "新增商机")]
    public async Task<ApiResponse<OpportunityDto>> Create([FromBody] SaveOpportunityRequest request)
        => ApiResponse.Ok(await _opportunityService.CreateAsync(request, CurrentOperator()));

    /// <summary>编辑尚未转订单的商机基础信息。</summary>
    [HttpPut("{id:int}")]
    [RequirePermission("biz:opportunity:manage")]
    [Audit("商机管理", "修改商机")]
    public async Task<ApiResponse<OpportunityDto>> Update(int id, [FromBody] SaveOpportunityRequest request)
        => ApiResponse.Ok(await _opportunityService.UpdateAsync(id, request));

    /// <summary>推进商机阶段（赢单/输单/重新激活等）。</summary>
    [HttpPost("{id:int}/stage")]
    [RequirePermission("biz:opportunity:manage")]
    [Audit("商机管理", "更新商机阶段")]
    public async Task<ApiResponse<OpportunityDto>> ChangeStage(int id, [FromBody] UpdateOpportunityStageRequest request)
        => ApiResponse.Ok(await _opportunityService.ChangeStageAsync(id, request, CurrentOperator()));

    /// <summary>从 JWT Claims 构造当前操作人信息。</summary>
    private OperatorInfo CurrentOperator() => new(User.GetUserId(), User.GetRealName(), User.GetUsername());
}
