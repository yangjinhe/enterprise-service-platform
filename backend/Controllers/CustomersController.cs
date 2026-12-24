using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>客户档案接口：分页查询、下拉选项、新增、修改与删除。</summary>
[ApiController]
[Route("api/customers")]
public class CustomersController : ControllerBase
{
    private readonly CustomerService _customerService;

    public CustomersController(CustomerService customerService)
    {
        _customerService = customerService;
    }

    /// <summary>分页查询客户及订单/授信汇总。</summary>
    [HttpGet]
    [RequirePermission("biz:customer:view")]
    public async Task<ApiResponse<PageResult<CustomerDto>>> GetPaged([FromQuery] CustomerQuery query)
        => ApiResponse.Ok(await _customerService.GetPagedAsync(query));

    /// <summary>返回全部客户下拉选项与实时可用授信额度。</summary>
    [HttpGet("options")]
    [RequirePermission("biz:customer:view")]
    public async Task<ApiResponse<List<CustomerOptionDto>>> Options()
        => ApiResponse.Ok(await _customerService.GetOptionsAsync());

    /// <summary>新增客户。</summary>
    [HttpPost]
    [RequirePermission("biz:customer:create")]
    [Audit("客户管理", "新增客户")]
    public async Task<ApiResponse<CustomerDto>> Create([FromBody] SaveCustomerRequest request)
        => ApiResponse.Ok(await _customerService.CreateAsync(request));

    /// <summary>修改客户资料与状态。</summary>
    [HttpPut("{id:int}")]
    [RequirePermission("biz:customer:edit")]
    [Audit("客户管理", "修改客户")]
    public async Task<ApiResponse<CustomerDto>> Update(int id, [FromBody] SaveCustomerRequest request)
        => ApiResponse.Ok(await _customerService.UpdateAsync(id, request));

    /// <summary>删除无关联订单的客户。</summary>
    [HttpDelete("{id:int}")]
    [RequirePermission("biz:customer:delete")]
    [Audit("客户管理", "删除客户")]
    public async Task<ApiResponse<object?>> Delete(int id)
    {
        await _customerService.DeleteAsync(id);
        return ApiResponse.Success();
    }
}
