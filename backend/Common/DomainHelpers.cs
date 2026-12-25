using EnterpriseServicePlatform.Domain.Enums;

namespace EnterpriseServicePlatform.Common;

/// <summary>当前操作人信息，由控制器从 JWT Claims 提取后传入业务服务。</summary>
public record OperatorInfo(int Id, string Name, string Username);

/// <summary>业务枚举的中文文案映射，用于导出 CSV 与服务端错误提示。</summary>
public static class BusinessLabels
{
    public static string BusinessType(BusinessType type) => type switch
    {
        Domain.Enums.BusinessType.PURCHASE => "采购业务",
        Domain.Enums.BusinessType.SETTLEMENT => "订单结算",
        Domain.Enums.BusinessType.DATA_SYNC => "数据同步",
        Domain.Enums.BusinessType.CUSTOMER_CHANGE => "客户变更",
        Domain.Enums.BusinessType.BASE_DATA => "基础数据",
        _ => type.ToString()
    };

    public static string DocumentStatus(DocumentStatus status) => status switch
    {
        Domain.Enums.DocumentStatus.DRAFT => "草稿",
        Domain.Enums.DocumentStatus.PENDING_AUDIT => "待审核",
        Domain.Enums.DocumentStatus.PROCESSING => "处理中",
        Domain.Enums.DocumentStatus.COMPLETED => "已完成",
        Domain.Enums.DocumentStatus.REJECTED => "已驳回",
        _ => status.ToString()
    };

    public static string OrderStatus(OrderStatus status) => status switch
    {
        Domain.Enums.OrderStatus.PENDING => "待处理",
        Domain.Enums.OrderStatus.PROCESSING => "处理中",
        Domain.Enums.OrderStatus.COMPLETED => "已完成",
        Domain.Enums.OrderStatus.CANCELLED => "已取消",
        _ => status.ToString()
    };

    /// <summary>线索状态中文文案。</summary>
    public static string LeadStatus(LeadStatus status) => status switch
    {
        Domain.Enums.LeadStatus.NEW => "新建",
        Domain.Enums.LeadStatus.FOLLOWING => "跟进中",
        Domain.Enums.LeadStatus.CONVERTED => "已转商机",
        Domain.Enums.LeadStatus.INVALID => "无效",
        _ => status.ToString()
    };

    /// <summary>商机阶段中文文案，用于阶段流转校验错误提示与备注记录。</summary>
    public static string OpportunityStage(OpportunityStage stage) => stage switch
    {
        Domain.Enums.OpportunityStage.QUALIFICATION => "需求确认",
        Domain.Enums.OpportunityStage.PROPOSAL => "方案报价",
        Domain.Enums.OpportunityStage.NEGOTIATION => "商务谈判",
        Domain.Enums.OpportunityStage.WON => "赢单",
        Domain.Enums.OpportunityStage.LOST => "输单",
        _ => stage.ToString()
    };

    /// <summary>根据业务类型返回默认下游请求服务名。</summary>
    public static string DefaultRequestService(BusinessType type) => type switch
    {
        Domain.Enums.BusinessType.PURCHASE => "PurchaseService",
        Domain.Enums.BusinessType.SETTLEMENT => "SettlementService",
        Domain.Enums.BusinessType.DATA_SYNC => "SyncWorker",
        Domain.Enums.BusinessType.CUSTOMER_CHANGE => "CustomerService",
        Domain.Enums.BusinessType.BASE_DATA => "BaseDataService",
        _ => "BaseDataService"
    };
}
