using EnterpriseServicePlatform.Domain.Enums;

namespace EnterpriseServicePlatform.Domain.Entities;

/// <summary>客户档案，CreditLimit 为授信额度，订单创建时据此校验可用额度。</summary>
public class BizCustomer
{
    public int Id { get; set; }
    public string CustomerCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public CustomerLevel Level { get; set; } = CustomerLevel.NORMAL;
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public decimal CreditLimit { get; set; }
    public int Status { get; set; } = 1;
    /// <summary>客户归属销售与归属部门快照，用于数据范围过滤。</summary>
    public int? OwnerId { get; set; }
    public int? OwnerDeptId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public List<BizOrder> Orders { get; set; } = new();
}

/// <summary>客户订单，完成后会在同一事务内自动生成结算单据。</summary>
public class BizOrder
{
    public int Id { get; set; }
    public string OrderNo { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public string Title { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.PENDING;
    public int OwnerId { get; set; }
    /// <summary>订单归属部门快照，用于数据范围过滤（负责人调岗后历史数据仍归原部门）。</summary>
    public int? OwnerDeptId { get; set; }
    public DateTime? DeliveryDate { get; set; }
    public string? Remark { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    /// <summary>关联商机（可空）；订单创建时挂接商机会自动把商机推进为赢单。</summary>
    public int? OpportunityId { get; set; }

    public BizCustomer? Customer { get; set; }
    public BizOpportunity? Opportunity { get; set; }
}

/// <summary>核心业务单据（审批流主体），PayloadJson 保存业务扩展载荷。</summary>
public class BizDocument
{
    public int Id { get; set; }
    public string DocNo { get; set; } = string.Empty;
    public BusinessType BusinessType { get; set; }
    public string Title { get; set; } = string.Empty;
    public int ApplicantId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    /// <summary>单据归属部门快照；由订单自动生成的结算单继承订单归属部门。</summary>
    public int? ApplicantDeptId { get; set; }
    public string RequestService { get; set; } = string.Empty;
    public decimal? Amount { get; set; }
    public int? RefOrderId { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.DRAFT;
    public string PayloadJson { get; set; } = "{}";
    public DateTime? SubmittedAt { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public BizOrder? RefOrder { get; set; }
    public List<BizDocumentAudit> Audits { get; set; } = new();
}

/// <summary>单据审批流转记录，与状态变更处于同一数据库事务。</summary>
public class BizDocumentAudit
{
    public long Id { get; set; }
    public int DocumentId { get; set; }
    public int OperatorId { get; set; }
    public string OperatorName { get; set; } = string.Empty;
    public DocumentStatus? FromStatus { get; set; }
    public DocumentStatus ToStatus { get; set; }
    public DocumentAction Action { get; set; }
    public string? Comment { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public BizDocument? Document { get; set; }
}
