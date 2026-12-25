namespace EnterpriseServicePlatform.Domain.Enums;

/// <summary>业务单据状态机：草稿 → 待审核 → 处理中 → 已完成，审核可驳回。</summary>
public enum DocumentStatus
{
    DRAFT,
    PENDING_AUDIT,
    PROCESSING,
    COMPLETED,
    REJECTED
}

/// <summary>业务单据类型，对应不同的下游请求服务。</summary>
public enum BusinessType
{
    PURCHASE,
    SETTLEMENT,
    DATA_SYNC,
    CUSTOMER_CHANGE,
    BASE_DATA
}

/// <summary>单据流转动作，用于审批历史留痕。</summary>
public enum DocumentAction
{
    SUBMIT,
    APPROVE,
    REJECT,
    COMPLETE
}

/// <summary>客户订单状态：待处理 → 处理中 → 已完成，可在完结前取消。</summary>
public enum OrderStatus
{
    PENDING,
    PROCESSING,
    COMPLETED,
    CANCELLED
}

/// <summary>客户等级，用于分级授信与筛选。</summary>
public enum CustomerLevel
{
    VIP,
    NORMAL,
    POTENTIAL
}

/// <summary>权限点类型：菜单或按钮。</summary>
public enum PermissionType
{
    MENU,
    BUTTON
}

/// <summary>服务节点类型，与后端实际巡检的目标一一对应。</summary>
public enum NodeType
{
    CORE_API,
    GATEWAY,
    SYNC_WORKER,
    MYSQL,
    CACHE
}

/// <summary>服务节点健康状态。</summary>
public enum NodeHealthStatus
{
    HEALTHY,
    DEGRADED,
    DOWN
}

/// <summary>数据同步任务最近一次执行状态。</summary>
public enum SyncTaskStatus
{
    IDLE,
    RUNNING,
    SUCCESS,
    FAILED
}

/// <summary>定时调度任务最近一次执行状态。</summary>
public enum JobLastStatus
{
    IDLE,
    SUCCESS,
    FAILED
}

/// <summary>定时任务执行日志状态。</summary>
public enum JobLogStatus
{
    SUCCESS,
    FAILED
}

/// <summary>任务触发方式：调度器自动触发或人工立即触发。</summary>
public enum TriggerType
{
    AUTO,
    MANUAL
}

/// <summary>线索来源渠道。</summary>
public enum LeadSource
{
    PHONE,
    WEBSITE,
    REFERRAL,
    EXHIBITION,
    ADS,
    OTHER
}

/// <summary>线索状态：新建/跟进中可编辑与转商机，CONVERTED 与 INVALID 为终态。</summary>
public enum LeadStatus
{
    NEW,
    FOLLOWING,
    CONVERTED,
    INVALID
}

/// <summary>商机阶段：需求确认 → 方案报价 → 商务谈判 → 赢单/输单，输单可重新激活。</summary>
public enum OpportunityStage
{
    QUALIFICATION,
    PROPOSAL,
    NEGOTIATION,
    WON,
    LOST
}
