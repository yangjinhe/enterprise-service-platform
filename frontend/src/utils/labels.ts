import type {
  BusinessType,
  CustomerLevel,
  DocumentAction,
  DocumentStatus,
  JobLastStatus,
  JobLogStatus,
  LeadSource,
  LeadStatus,
  NodeHealthStatus,
  NodeType,
  OpportunityStage,
  OrderStatus,
  SyncTaskStatus,
  TriggerType
} from '@/types'

export type TagType = 'primary' | 'success' | 'info' | 'warning' | 'danger'

// 业务枚举的中文文案、标签颜色与下拉选项，集中维护以保证各页面展示一致。
export const BUSINESS_TYPE_LABELS: Record<BusinessType, string> = {
  PURCHASE: '采购业务',
  SETTLEMENT: '订单结算',
  DATA_SYNC: '数据同步',
  CUSTOMER_CHANGE: '客户变更',
  BASE_DATA: '基础数据'
}

export const BUSINESS_TYPE_OPTIONS = (Object.keys(BUSINESS_TYPE_LABELS) as BusinessType[]).map((value) => ({
  value,
  label: BUSINESS_TYPE_LABELS[value]
}))

/** 根据业务类型返回默认下游请求服务名称，与后端种子保持一致。 */
export const DEFAULT_REQUEST_SERVICE: Record<BusinessType, string> = {
  PURCHASE: 'PurchaseService',
  SETTLEMENT: 'SettlementService',
  DATA_SYNC: 'SyncWorker',
  CUSTOMER_CHANGE: 'CustomerService',
  BASE_DATA: 'BaseDataService'
}

export const DOC_STATUS_LABELS: Record<DocumentStatus, string> = {
  DRAFT: '草稿',
  PENDING_AUDIT: '待审核',
  PROCESSING: '处理中',
  COMPLETED: '已完成',
  REJECTED: '已驳回'
}

export const DOC_STATUS_TAG: Record<DocumentStatus, TagType> = {
  DRAFT: 'info',
  PENDING_AUDIT: 'warning',
  PROCESSING: 'primary',
  COMPLETED: 'success',
  REJECTED: 'danger'
}

export const DOC_STATUS_OPTIONS = (Object.keys(DOC_STATUS_LABELS) as DocumentStatus[]).map((value) => ({
  value,
  label: DOC_STATUS_LABELS[value]
}))

export const DOC_ACTION_LABELS: Record<DocumentAction, string> = {
  SUBMIT: '提交审核',
  APPROVE: '审核通过',
  REJECT: '审核驳回',
  COMPLETE: '确认办结'
}

export const ORDER_STATUS_LABELS: Record<OrderStatus, string> = {
  PENDING: '待处理',
  PROCESSING: '处理中',
  COMPLETED: '已完成',
  CANCELLED: '已取消'
}

export const ORDER_STATUS_TAG: Record<OrderStatus, TagType> = {
  PENDING: 'info',
  PROCESSING: 'primary',
  COMPLETED: 'success',
  CANCELLED: 'danger'
}

export const ORDER_STATUS_OPTIONS = (Object.keys(ORDER_STATUS_LABELS) as OrderStatus[]).map((value) => ({
  value,
  label: ORDER_STATUS_LABELS[value]
}))

export const CUSTOMER_LEVEL_LABELS: Record<CustomerLevel, string> = {
  VIP: 'VIP 客户',
  NORMAL: '普通客户',
  POTENTIAL: '潜力客户'
}

export const CUSTOMER_LEVEL_TAG: Record<CustomerLevel, TagType> = {
  VIP: 'danger',
  NORMAL: 'primary',
  POTENTIAL: 'warning'
}

export const CUSTOMER_LEVEL_OPTIONS = (Object.keys(CUSTOMER_LEVEL_LABELS) as CustomerLevel[]).map((value) => ({
  value,
  label: CUSTOMER_LEVEL_LABELS[value]
}))

export const NODE_TYPE_LABELS: Record<NodeType, string> = {
  GATEWAY: 'API 网关',
  CORE_API: '核心业务服务',
  SYNC_WORKER: '同步工作节点',
  MYSQL: 'MySQL 数据库',
  CACHE: '内存权限缓存'
}

export const NODE_HEALTH_LABELS: Record<NodeHealthStatus, string> = {
  HEALTHY: '正常',
  DEGRADED: '降级',
  DOWN: '离线'
}

export const NODE_HEALTH_TAG: Record<NodeHealthStatus, TagType> = {
  HEALTHY: 'success',
  DEGRADED: 'warning',
  DOWN: 'danger'
}

export const SYNC_STATUS_LABELS: Record<SyncTaskStatus, string> = {
  IDLE: '待执行',
  RUNNING: '执行中',
  SUCCESS: '成功',
  FAILED: '失败'
}

export const SYNC_STATUS_TAG: Record<SyncTaskStatus, TagType> = {
  IDLE: 'info',
  RUNNING: 'primary',
  SUCCESS: 'success',
  FAILED: 'danger'
}

export const JOB_STATUS_LABELS: Record<JobLastStatus, string> = {
  IDLE: '未执行',
  SUCCESS: '成功',
  FAILED: '失败'
}

export const JOB_STATUS_TAG: Record<JobLastStatus, TagType> = {
  IDLE: 'info',
  SUCCESS: 'success',
  FAILED: 'danger'
}

export const JOB_LOG_STATUS_LABELS: Record<JobLogStatus, string> = {
  SUCCESS: '成功',
  FAILED: '失败'
}

export const TRIGGER_TYPE_LABELS: Record<TriggerType, string> = {
  AUTO: '自动调度',
  MANUAL: '人工触发'
}

/** 后端已注册的定时任务处理器选项。 */
export const JOB_HANDLER_OPTIONS = [
  { value: 'NodeHealthCheckHandler', label: '节点健康巡检（NodeHealthCheckHandler）' },
  { value: 'OrderTimeoutCheckHandler', label: '订单超时巡检（OrderTimeoutCheckHandler）' },
  { value: 'ApiLogCleanupHandler', label: 'API 日志清理（ApiLogCleanupHandler）' }
]

export const OPERATION_LOG_MODULES = ['认证', '业务单据', '客户管理', '订单管理', '线索管理', '商机管理', '绩效管理', '数据同步', '服务节点', '任务调度', '组织管理', '用户管理', '角色权限']

// ---------- 线索、商机与绩效 ----------
export const LEAD_SOURCE_LABELS: Record<LeadSource, string> = {
  PHONE: '电话咨询',
  WEBSITE: '官网留资',
  REFERRAL: '老客户转介绍',
  EXHIBITION: '展会活动',
  ADS: '广告投放',
  OTHER: '其他渠道'
}

export const LEAD_SOURCE_OPTIONS = (Object.keys(LEAD_SOURCE_LABELS) as LeadSource[]).map((value) => ({
  value,
  label: LEAD_SOURCE_LABELS[value]
}))

export const LEAD_STATUS_LABELS: Record<LeadStatus, string> = {
  NEW: '新建',
  FOLLOWING: '跟进中',
  CONVERTED: '已转商机',
  INVALID: '无效'
}

export const LEAD_STATUS_TAG: Record<LeadStatus, TagType> = {
  NEW: 'primary',
  FOLLOWING: 'warning',
  CONVERTED: 'success',
  INVALID: 'info'
}

export const LEAD_STATUS_OPTIONS = (Object.keys(LEAD_STATUS_LABELS) as LeadStatus[]).map((value) => ({
  value,
  label: LEAD_STATUS_LABELS[value]
}))

export const OPPORTUNITY_STAGE_LABELS: Record<OpportunityStage, string> = {
  QUALIFICATION: '需求确认',
  PROPOSAL: '方案报价',
  NEGOTIATION: '商务谈判',
  WON: '赢单',
  LOST: '输单'
}

export const OPPORTUNITY_STAGE_TAG: Record<OpportunityStage, TagType> = {
  QUALIFICATION: 'info',
  PROPOSAL: 'primary',
  NEGOTIATION: 'warning',
  WON: 'success',
  LOST: 'danger'
}

export const OPPORTUNITY_STAGE_OPTIONS = (Object.keys(OPPORTUNITY_STAGE_LABELS) as OpportunityStage[]).map((value) => ({
  value,
  label: OPPORTUNITY_STAGE_LABELS[value]
}))

/** 绩效等级对应标签颜色：S 金色、A 绿色、B 蓝色、C 橙色、D 红色。 */
export function performanceGradeTag(grade: string): TagType {
  if (grade === 'S') return 'warning'
  if (grade === 'A') return 'success'
  if (grade === 'B') return 'primary'
  if (grade === 'C') return 'warning'
  return 'danger'
}
