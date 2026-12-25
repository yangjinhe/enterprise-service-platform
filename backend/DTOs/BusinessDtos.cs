using System.ComponentModel.DataAnnotations;
using EnterpriseServicePlatform.Domain.Enums;

namespace EnterpriseServicePlatform.DTOs;

/// <summary>业务单据列表/详情返回模型，Audits 仅详情接口填充。</summary>
public class DocumentDto
{
    public int Id { get; set; }
    public string DocNo { get; set; } = string.Empty;
    public BusinessType BusinessType { get; set; }
    public string Title { get; set; } = string.Empty;
    public int ApplicantId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string RequestService { get; set; } = string.Empty;
    public decimal? Amount { get; set; }
    public int? RefOrderId { get; set; }
    public string? RefOrderNo { get; set; }
    public DocumentStatus Status { get; set; }
    public string? PayloadJson { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<DocumentAuditDto> Audits { get; set; } = new();
}

/// <summary>单据审批流转历史。</summary>
public class DocumentAuditDto
{
    public long Id { get; set; }
    public int OperatorId { get; set; }
    public string OperatorName { get; set; } = string.Empty;
    public DocumentStatus? FromStatus { get; set; }
    public DocumentStatus ToStatus { get; set; }
    public DocumentAction Action { get; set; }
    public string? Comment { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>新增或修改业务单据的请求体。</summary>
public class SaveDocumentRequest
{
    [Required(ErrorMessage = "请选择业务类型")]
    public BusinessType? BusinessType { get; set; }

    [Required(ErrorMessage = "请输入单据标题")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "标题长度需为 2-200 个字符")]
    public string Title { get; set; } = string.Empty;

    [StringLength(100, ErrorMessage = "请求服务名称不能超过 100 个字符")]
    public string? RequestService { get; set; }

    public decimal? Amount { get; set; }
    public int? RefOrderId { get; set; }
    public string? PayloadJson { get; set; }
}

/// <summary>提交/办结单据时可选附带的意见。</summary>
public class DocumentCommentRequest
{
    [StringLength(500, ErrorMessage = "意见不能超过 500 个字符")]
    public string? Comment { get; set; }
}

/// <summary>审核单据请求：通过可直达处理中或直接办结，驳回必须填写原因。</summary>
public class AuditDocumentRequest
{
    public bool Approve { get; set; }

    [StringLength(500, ErrorMessage = "审核意见不能超过 500 个字符")]
    public string? Comment { get; set; }

    public bool CompleteDirectly { get; set; }
}

/// <summary>客户档案返回模型，附带历史订单与授信占用统计。</summary>
public class CustomerDto
{
    public int Id { get; set; }
    public string CustomerCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public CustomerLevel Level { get; set; }
    public string? ContactName { get; set; }
    public string? ContactPhone { get; set; }
    public decimal CreditLimit { get; set; }
    public int Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public int OrderCount { get; set; }
    public decimal TotalOrderAmount { get; set; }
    public decimal ActiveOrderAmount { get; set; }
    public decimal AvailableCredit { get; set; }
}

/// <summary>客户下拉选项，包含实时可用授信额度。</summary>
public class CustomerOptionDto
{
    public int Id { get; set; }
    public string CustomerCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public CustomerLevel Level { get; set; }
    public decimal CreditLimit { get; set; }
    public decimal ActiveOrderAmount { get; set; }
    public decimal AvailableCredit { get; set; }
    public int Status { get; set; }
}

/// <summary>客户列表筛选与分页条件。</summary>
public class CustomerQuery : PagedQuery
{
    public string? Keyword { get; set; }
    public CustomerLevel? Level { get; set; }
    public int? Status { get; set; }
}

/// <summary>新增/修改客户请求。</summary>
public class SaveCustomerRequest
{
    [StringLength(50, ErrorMessage = "客户编号不能超过 50 个字符")]
    public string? CustomerCode { get; set; }

    [Required(ErrorMessage = "请输入客户名称")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "客户名称长度需为 2-150 个字符")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "请选择客户等级")]
    public CustomerLevel? Level { get; set; }

    [StringLength(50, ErrorMessage = "联系人不能超过 50 个字符")]
    public string? ContactName { get; set; }

    [StringLength(30, ErrorMessage = "联系电话不能超过 30 个字符")]
    public string? ContactPhone { get; set; }

    public decimal CreditLimit { get; set; }
    public int? Status { get; set; }
}

/// <summary>订单列表返回模型，附带客户、负责人和结算单信息。</summary>
public class OrderDto
{
    public int Id { get; set; }
    public string OrderNo { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public OrderStatus Status { get; set; }
    public int OwnerId { get; set; }
    public string OwnerName { get; set; } = string.Empty;
    public DateTime? DeliveryDate { get; set; }
    public string? Remark { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int? SettlementDocId { get; set; }
    public string? SettlementDocNo { get; set; }
    public DocumentStatus? SettlementDocStatus { get; set; }
    public int? OpportunityId { get; set; }
    public string? OpportunityNo { get; set; }
    public string? OpportunityTitle { get; set; }
}

/// <summary>订单列表筛选与分页条件。</summary>
public class OrderQuery : PagedQuery
{
    public string? Keyword { get; set; }
    public OrderStatus? Status { get; set; }
    public int? CustomerId { get; set; }
}

/// <summary>新增/修改订单请求。</summary>
public class SaveOrderRequest
{
    [Required(ErrorMessage = "请选择客户")]
    public int? CustomerId { get; set; }

    [Required(ErrorMessage = "请输入订单标题")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "订单标题长度需为 2-200 个字符")]
    public string Title { get; set; } = string.Empty;

    public decimal Amount { get; set; }
    public DateTime? DeliveryDate { get; set; }

    /// <summary>关联商机 ID（选填）；关联后商机会被推进为赢单，并记录反向订单号。</summary>
    public int? OpportunityId { get; set; }

    [StringLength(500, ErrorMessage = "备注不能超过 500 个字符")]
    public string? Remark { get; set; }
}

/// <summary>订单状态流转请求。</summary>
public class UpdateOrderStatusRequest
{
    [Required(ErrorMessage = "请选择目标状态")]
    public OrderStatus? Status { get; set; }

    [StringLength(200, ErrorMessage = "备注不能超过 200 个字符")]
    public string? Remark { get; set; }
}

/// <summary>业务类型分布项。</summary>
public class TypeDistributionItemDto
{
    public BusinessType Type { get; set; }
    public int Count { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>数据分析趋势点：订单金额、订单数与单据量。</summary>
public class AnalyticsTrendPointDto
{
    public string Date { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public decimal OrderAmount { get; set; }
    public int OrderCount { get; set; }
    public int DocumentCount { get; set; }
}

/// <summary>Top 5 客户成交额。</summary>
public class TopCustomerDto
{
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public int OrderCount { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>业务数据分析聚合返回模型。</summary>
public class AnalyticsSummaryDto
{
    public int Days { get; set; }
    public string StartDate { get; set; } = string.Empty;
    public string EndDate { get; set; } = string.Empty;
    public int TotalDocumentCount { get; set; }
    public decimal TotalOrderAmount { get; set; }
    public int PendingAuditCount { get; set; }
    public int CompletedDocumentCount { get; set; }
    public int ApprovedCount { get; set; }
    public int RejectedCount { get; set; }
    public decimal ApprovalRate { get; set; }
    public decimal AvgProcessHours { get; set; }
    public List<TypeDistributionItemDto> TypeDistribution { get; set; } = new();
    public List<AnalyticsTrendPointDto> Trend { get; set; } = new();
    public List<TopCustomerDto> TopCustomers { get; set; } = new();
}
