using EnterpriseServicePlatform.Common;
using EnterpriseServicePlatform.DTOs;
using EnterpriseServicePlatform.Services;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseServicePlatform.Controllers;

/// <summary>客户订单接口：查询、新增、修改、状态流转与手动发起结算单。</summary>
[ApiController]
[Route("api/orders")]
public class OrdersController : ControllerBase
{
    private readonly OrderService _orderService;

    public OrdersController(OrderService orderService)
    {
        _orderService = orderService;
    }

    /// <summary>按关键字、状态、客户分页查询订单。</summary>
    [HttpGet]
    [RequirePermission("biz:order:view")]
    public async Task<ApiResponse<PageResult<OrderDto>>> GetPaged([FromQuery] OrderQuery query)
        => ApiResponse.Ok(await _orderService.GetPagedAsync(query));

    /// <summary>读取单个订单详情。</summary>
    [HttpGet("{id:int}")]
    [RequirePermission("biz:order:view")]
    public async Task<ApiResponse<OrderDto>> Get(int id)
        => ApiResponse.Ok(await _orderService.GetAsync(id));

    /// <summary>创建订单并校验可用授信额度。</summary>
    [HttpPost]
    [RequirePermission("biz:order:create")]
    [Audit("订单管理", "新增订单")]
    public async Task<ApiResponse<OrderDto>> Create([FromBody] SaveOrderRequest request)
        => ApiResponse.Ok(await _orderService.CreateAsync(request, CurrentOperator()));

    /// <summary>修改待处理/处理中订单。</summary>
    [HttpPut("{id:int}")]
    [RequirePermission("biz:order:edit")]
    [Audit("订单管理", "修改订单")]
    public async Task<ApiResponse<OrderDto>> Update(int id, [FromBody] SaveOrderRequest request)
        => ApiResponse.Ok(await _orderService.UpdateAsync(id, request));

    /// <summary>流转订单状态；完成订单时自动生成结算单。</summary>
    [HttpPost("{id:int}/status")]
    [RequirePermission("biz:order:status")]
    [Audit("订单管理", "更新订单状态")]
    public async Task<ApiResponse<OrderDto>> ChangeStatus(int id, [FromBody] UpdateOrderStatusRequest request)
        => ApiResponse.Ok(await _orderService.ChangeStatusAsync(id, request, CurrentOperator()));

    /// <summary>为已完成且未结算的订单手动发起结算单。</summary>
    [HttpPost("{id:int}/create-settlement")]
    [RequirePermission("biz:order:settlement")]
    [Audit("订单管理", "发起结算单")]
    public async Task<ApiResponse<OrderDto>> CreateSettlement(int id)
        => ApiResponse.Ok(await _orderService.CreateSettlementAsync(id, CurrentOperator()));

    /// <summary>从 JWT Claims 构造当前操作人信息。</summary>
    private OperatorInfo CurrentOperator() => new(User.GetUserId(), User.GetRealName(), User.GetUsername());
}
