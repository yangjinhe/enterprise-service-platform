using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>线索接口：查询、新增、编辑与线索转商机。</summary>
[ApiController]
[Route("api/leads")]
public class LeadsController : ControllerBase
{
    private readonly LeadService _leadService;

    public LeadsController(LeadService leadService)
    {
        _leadService = leadService;
    }

    /// <summary>按关键字、状态、来源、归属销售分页查询线索。</summary>
    [HttpGet]
    [RequirePermission("biz:lead:view")]
    public async Task<ApiResponse<PageResult<LeadDto>>> GetPaged([FromQuery] LeadQuery query)
        => ApiResponse.Ok(await _leadService.GetPagedAsync(query));

    /// <summary>读取单条线索详情。</summary>
    [HttpGet("{id:int}")]
    [RequirePermission("biz:lead:view")]
    public async Task<ApiResponse<LeadDto>> Get(int id)
        => ApiResponse.Ok(await _leadService.GetAsync(id));

    /// <summary>新建线索。</summary>
    [HttpPost]
    [RequirePermission("biz:lead:manage")]
    [Audit("线索管理", "新增线索")]
    public async Task<ApiResponse<LeadDto>> Create([FromBody] SaveLeadRequest request)
        => ApiResponse.Ok(await _leadService.CreateAsync(request, CurrentOperator()));

    /// <summary>编辑新建/跟进中的线索（可标记为无效，转商机需调用 convert 接口）。</summary>
    [HttpPut("{id:int}")]
    [RequirePermission("biz:lead:manage")]
    [Audit("线索管理", "修改线索")]
    public async Task<ApiResponse<LeadDto>> Update(int id, [FromBody] SaveLeadRequest request)
        => ApiResponse.Ok(await _leadService.UpdateAsync(id, request));

    /// <summary>把线索转为商机，成功后线索状态变为“已转商机”。</summary>
    [HttpPost("{id:int}/convert")]
    [RequirePermission("biz:lead:manage")]
    [Audit("线索管理", "线索转商机")]
    public async Task<ApiResponse<OpportunityDto>> Convert(int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ConvertLeadRequest? request)
        => ApiResponse.Ok(await _leadService.ConvertAsync(id, request, CurrentOperator()));

    /// <summary>从 JWT Claims 构造当前操作人信息。</summary>
    private OperatorInfo CurrentOperator() => new(User.GetUserId(), User.GetRealName(), User.GetUsername());
}
