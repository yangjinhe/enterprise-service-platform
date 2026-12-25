using System.ComponentModel.DataAnnotations;
using EnterpriseServicePlatform.Domain.Enums;

namespace EnterpriseServicePlatform.DTOs;

/// <summary>启用中的用户下拉选项，供线索/商机归属、绩效指标录入等场景选择销售员。</summary>
public class CommonUserOptionDto
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string RealName { get; set; } = string.Empty;
    public string? DeptName { get; set; }
}

/// <summary>线索分页筛选条件。</summary>
public class LeadQuery : PagedQuery
{
    public string? Keyword { get; set; }
    public LeadStatus? Status { get; set; }
    public LeadSource? Source { get; set; }
    public int? OwnerId { get; set; }
}

/// <summary>线索列表与详情返回模型，Converted 状态会带上转化后的商机信息。</summary>
public class LeadDto
{
    public int Id { get; set; }
    public string LeadNo { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public LeadSource Source { get; set; }
    public decimal EstimatedAmount { get; set; }
    public int OwnerId { get; set; }
    public string OwnerName { get; set; } = string.Empty;
    public LeadStatus Status { get; set; }
    public string? Remark { get; set; }
    public DateTime? ConvertedAt { get; set; }
    public int? OpportunityId { get; set; }
    public string? OpportunityNo { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>新增/编辑线索请求。</summary>
public class SaveLeadRequest
{
    [Required(ErrorMessage = "请输入线索名称")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "线索名称长度需为 2-150 个字符")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "请输入客户/公司名称")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "客户/公司名称长度需为 2-150 个字符")]
    public string CompanyName { get; set; } = string.Empty;

    [StringLength(50, ErrorMessage = "联系人不能超过 50 个字符")]
    public string? ContactName { get; set; }

    [StringLength(30, ErrorMessage = "联系电话不能超过 30 个字符")]
    public string? ContactPhone { get; set; }

    [Required(ErrorMessage = "请选择线索来源")]
    public LeadSource? Source { get; set; }

    [Range(0, 999999999999.99, ErrorMessage = "预估金额需在 0 到 999999999999.99 之间")]
    public decimal EstimatedAmount { get; set; }

    public int? OwnerId { get; set; }

    /// <summary>仅支持 NEW / FOLLOWING / INVALID；CONVERTED 只能通过“转商机”接口进入。</summary>
    public LeadStatus? Status { get; set; }

    [StringLength(500, ErrorMessage = "备注不能超过 500 个字符")]
    public string? Remark { get; set; }
}

/// <summary>线索转商机请求：可覆盖商机标题、关联客户、预估金额与预计成交日期。</summary>
public class ConvertLeadRequest
{
    [StringLength(150, MinimumLength = 2, ErrorMessage = "商机标题长度需为 2-150 个字符")]
    public string? Title { get; set; }

    public int? CustomerId { get; set; }

    [Range(0.01, 999999999999.99, ErrorMessage = "预估金额必须大于 0")]
    public decimal? EstimatedAmount { get; set; }

    public DateTime? ExpectedCloseDate { get; set; }
}

/// <summary>商机分页筛选条件。</summary>
public class OpportunityQuery : PagedQuery
{
    public string? Keyword { get; set; }
    public OpportunityStage? Stage { get; set; }
    public int? OwnerId { get; set; }
}

/// <summary>商机列表与详情返回模型。</summary>
public class OpportunityDto
{
    public int Id { get; set; }
    public string OppNo { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int? LeadId { get; set; }
    public string? LeadName { get; set; }
    public int? CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public string CompanyName { get; set; } = string.Empty;
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public decimal EstimatedAmount { get; set; }
    public OpportunityStage Stage { get; set; }
    public int OwnerId { get; set; }
    public string OwnerName { get; set; } = string.Empty;
    public DateTime? ExpectedCloseDate { get; set; }
    public DateTime? WonAt { get; set; }
    public int? OrderId { get; set; }
    public string? OrderNo { get; set; }
    public string? Remark { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    /// <summary>当前阶段允许流转到的下一阶段集合，前端据此渲染可选目标阶段。</summary>
    public List<OpportunityStage> AllowedNextStages { get; set; } = new();
}

/// <summary>新增商机请求（由线索转化时使用另一接口，本请求仅用于直接创建）。</summary>
public class SaveOpportunityRequest
{
    [Required(ErrorMessage = "请输入商机标题")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "商机标题长度需为 2-150 个字符")]
    public string Title { get; set; } = string.Empty;

    public int? CustomerId { get; set; }

    [StringLength(150, ErrorMessage = "客户/公司名称不能超过 150 个字符")]
    public string? CompanyName { get; set; }

    [StringLength(50, ErrorMessage = "联系人不能超过 50 个字符")]
    public string? ContactName { get; set; }

    [StringLength(30, ErrorMessage = "联系电话不能超过 30 个字符")]
    public string? ContactPhone { get; set; }

    [Range(0.01, 999999999999.99, ErrorMessage = "预估金额必须大于 0")]
    public decimal EstimatedAmount { get; set; }

    public int? OwnerId { get; set; }
    public DateTime? ExpectedCloseDate { get; set; }

    [StringLength(500, ErrorMessage = "备注不能超过 500 个字符")]
    public string? Remark { get; set; }
}

/// <summary>更新商机阶段请求。</summary>
public class UpdateOpportunityStageRequest
{
    [Required(ErrorMessage = "请选择目标阶段")]
    public OpportunityStage? Stage { get; set; }

    [StringLength(500, ErrorMessage = "阶段说明不能超过 500 个字符")]
    public string? Remark { get; set; }
}

/// <summary>可关联到订单的商机选项（未输单且尚未关联订单）。</summary>
public class OpportunityOptionDto
{
    public int Id { get; set; }
    public string OppNo { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public int? CustomerId { get; set; }
    public decimal EstimatedAmount { get; set; }
    public OpportunityStage Stage { get; set; }
    public DateTime? ExpectedCloseDate { get; set; }
    public int? OrderId { get; set; }
}

/// <summary>绩效核算权重（百分比）：线索 10%、商机 20%、成交订单数 15%、成交金额 55%。</summary>
public class PerformanceWeightsDto
{
    public decimal Lead { get; set; }
    public decimal Opportunity { get; set; }
    public decimal OrderCount { get; set; }
    public decimal OrderAmount { get; set; }
}

/// <summary>单个员工某月的绩效自动核算结果。</summary>
public class PerformanceItemDto
{
    public int TargetId { get; set; }
    public int UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string RealName { get; set; } = string.Empty;
    public string? DeptName { get; set; }
    public string Month { get; set; } = string.Empty;

    public int LeadTargetCount { get; set; }
    public int LeadActualCount { get; set; }
    public decimal LeadRate { get; set; }

    public int OpportunityTargetCount { get; set; }
    public int OpportunityActualCount { get; set; }
    public decimal OpportunityRate { get; set; }

    public int OrderTargetCount { get; set; }
    public int OrderActualCount { get; set; }
    public decimal OrderCountRate { get; set; }

    public decimal OrderTargetAmount { get; set; }
    public decimal OrderActualAmount { get; set; }
    public decimal OrderAmountRate { get; set; }

    /// <summary>当月赢单商机数量与预估金额，仅作经营参考，不计入四项考核权重。</summary>
    public int WonOpportunityCount { get; set; }
    public decimal WonOpportunityAmount { get; set; }

    /// <summary>综合达成率（百分比，可超过 100）。</summary>
    public decimal CompositeRate { get; set; }
    public decimal Score { get; set; }
    public string Grade { get; set; } = "D";

    public decimal CommissionRate { get; set; }
    public decimal BonusBase { get; set; }
    /// <summary>奖金发放系数 = min(综合达成率 / 100, 2)，即绩效奖金最高为基数的 200%。</summary>
    public decimal BonusMultiplier { get; set; }
    public decimal CommissionAmount { get; set; }
    public decimal PerformanceBonus { get; set; }
    public decimal TotalPayable { get; set; }
    public string? TargetRemark { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>尚未录入当月指标的用户，便于管理员快速补录。</summary>
public class UnconfiguredUserDto
{
    public int UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string RealName { get; set; } = string.Empty;
    public string? DeptName { get; set; }
}

/// <summary>绩效核算汇总指标。</summary>
public class PerformanceTotalsDto
{
    public int TargetUserCount { get; set; }
    public int CompletedOrderCount { get; set; }
    public decimal CompletedOrderAmount { get; set; }
    public decimal TotalCommission { get; set; }
    public decimal TotalBonus { get; set; }
    public decimal TotalPayable { get; set; }
    public decimal AvgScore { get; set; }
}

/// <summary>某月绩效核算总览：当前登录人无全员查看权限时仅返回本人数据。</summary>
public class PerformanceSummaryDto
{
    public string Month { get; set; } = string.Empty;
    public string MonthStart { get; set; } = string.Empty;
    public string MonthEnd { get; set; } = string.Empty;
    public bool ViewAll { get; set; }
    public PerformanceWeightsDto Weights { get; set; } = new();
    public List<PerformanceItemDto> Items { get; set; } = new();
    public List<UnconfiguredUserDto> UnconfiguredUsers { get; set; } = new();
    public PerformanceTotalsDto Totals { get; set; } = new();
    public DateTime GeneratedAt { get; set; }
}

/// <summary>绩效明细：核算结果 + 当月实际贡献的线索、商机与已完成订单，便于逐项核对。</summary>
public class PerformanceDetailDto
{
    public PerformanceItemDto Item { get; set; } = new();
    public PerformanceWeightsDto Weights { get; set; } = new();
    public List<LeadDto> Leads { get; set; } = new();
    public List<OpportunityDto> Opportunities { get; set; } = new();
    public List<OrderDto> Orders { get; set; } = new();
    public DateTime GeneratedAt { get; set; }
}

/// <summary>新增/调整月度绩效指标请求。</summary>
public class SavePerformanceTargetRequest
{
    [Required(ErrorMessage = "请选择考核月份")]
    [RegularExpression(@"^\d{4}-(0[1-9]|1[0-2])$", ErrorMessage = "考核月份格式需为 YYYY-MM")]
    public string Month { get; set; } = string.Empty;

    [Required(ErrorMessage = "请选择员工")]
    public int? UserId { get; set; }

    [Range(1, 1000000, ErrorMessage = "线索目标需在 1 到 1000000 之间")]
    public int LeadTargetCount { get; set; }

    [Range(1, 1000000, ErrorMessage = "商机目标需在 1 到 1000000 之间")]
    public int OpportunityTargetCount { get; set; }

    [Range(1, 1000000, ErrorMessage = "成交订单目标需在 1 到 1000000 之间")]
    public int OrderTargetCount { get; set; }

    [Range(0.01, 999999999999.99, ErrorMessage = "成交金额目标必须大于 0")]
    public decimal OrderTargetAmount { get; set; }

    [Range(0, 100, ErrorMessage = "提成比例需在 0 到 100 之间")]
    public decimal CommissionRate { get; set; }

    [Range(0, 999999999999.99, ErrorMessage = "绩效奖金基数不能为负数")]
    public decimal BonusBase { get; set; }

    [StringLength(200, ErrorMessage = "备注不能超过 200 个字符")]
    public string? Remark { get; set; }
}
