using EnterpriseServicePlatform.Domain.Enums;

namespace EnterpriseServicePlatform.Domain.Entities;

/// <summary>销售线索：录入后归属到具体销售，可跟进、标记无效或转为商机，是绩效“新增线索数”的数据来源。</summary>
public class BizLead
{
    public int Id { get; set; }
    public string LeadNo { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public LeadSource Source { get; set; } = LeadSource.OTHER;
    public decimal EstimatedAmount { get; set; }
    public int OwnerId { get; set; }
    /// <summary>归属部门快照，用于数据范围过滤。</summary>
    public int? OwnerDeptId { get; set; }
    public LeadStatus Status { get; set; } = LeadStatus.NEW;
    public string? Remark { get; set; }
    public DateTime? ConvertedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public BizOpportunity? Opportunity { get; set; }
}

/// <summary>销售商机：由线索转化或直接创建，推进到赢单后可转为订单；成交金额与订单完成共同驱动绩效核算。</summary>
public class BizOpportunity
{
    public int Id { get; set; }
    public string OppNo { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int? LeadId { get; set; }
    public int? CustomerId { get; set; }
    public string CompanyName { get; set; } = string.Empty;
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public decimal EstimatedAmount { get; set; }
    public OpportunityStage Stage { get; set; } = OpportunityStage.QUALIFICATION;
    public int OwnerId { get; set; }
    /// <summary>归属部门快照，用于数据范围过滤；线索转商机、商机转订单时沿链继承。</summary>
    public int? OwnerDeptId { get; set; }
    public DateTime? ExpectedCloseDate { get; set; }
    public DateTime? WonAt { get; set; }
    /// <summary>转为订单后的订单 ID（不做外键约束，避免与订单表的商机外键形成环）。</summary>
    public int? OrderId { get; set; }
    public string? Remark { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public BizLead? Lead { get; set; }
    public BizCustomer? Customer { get; set; }
}

/// <summary>月度绩效指标：按“月份 + 员工”唯一，月初录入后由线索、商机、完成订单实时驱动核算。</summary>
public class PerfMonthlyTarget
{
    public int Id { get; set; }
    public string Month { get; set; } = string.Empty;
    public int UserId { get; set; }
    public int LeadTargetCount { get; set; }
    public int OpportunityTargetCount { get; set; }
    public int OrderTargetCount { get; set; }
    public decimal OrderTargetAmount { get; set; }
    /// <summary>销售提成比例，按百分比存储（例如 3.00 表示成交金额的 3%）。</summary>
    public decimal CommissionRate { get; set; }
    public decimal BonusBase { get; set; }
    public string? Remark { get; set; }
    public int CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public SysUser? User { get; set; }
}
