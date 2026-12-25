// 与后端 DTO 对应的 TypeScript 类型定义，枚举值以字符串形式传输。
export interface ApiResponse<T> {
  code: number
  message: string
  data: T
}

export interface PageResult<T> {
  items: T[]
  total: number
  page: number
  pageSize: number
}

export type BusinessType = 'PURCHASE' | 'SETTLEMENT' | 'DATA_SYNC' | 'CUSTOMER_CHANGE' | 'BASE_DATA'
export type DocumentStatus = 'DRAFT' | 'PENDING_AUDIT' | 'PROCESSING' | 'COMPLETED' | 'REJECTED'
export type DocumentAction = 'SUBMIT' | 'APPROVE' | 'REJECT' | 'COMPLETE'
export type OrderStatus = 'PENDING' | 'PROCESSING' | 'COMPLETED' | 'CANCELLED'
export type CustomerLevel = 'VIP' | 'NORMAL' | 'POTENTIAL'
export type NodeType = 'CORE_API' | 'GATEWAY' | 'SYNC_WORKER' | 'MYSQL' | 'CACHE'
export type NodeHealthStatus = 'HEALTHY' | 'DEGRADED' | 'DOWN'
export type SyncTaskStatus = 'IDLE' | 'RUNNING' | 'SUCCESS' | 'FAILED'
export type JobLastStatus = 'IDLE' | 'SUCCESS' | 'FAILED'
export type JobLogStatus = 'SUCCESS' | 'FAILED'
export type TriggerType = 'AUTO' | 'MANUAL'
export type PermissionType = 'MENU' | 'BUTTON'
export type PermissionEffect = 'ALLOW' | 'DENY'
export type DepartmentType = 'COMPANY' | 'BUSINESS_CENTER' | 'SALES_TEAM' | 'DEPARTMENT'
export type DataScope = 'ALL' | 'DEPT_AND_CHILDREN' | 'DEPT' | 'SELF'
export type LeadSource = 'PHONE' | 'WEBSITE' | 'REFERRAL' | 'EXHIBITION' | 'ADS' | 'OTHER'
export type LeadStatus = 'NEW' | 'FOLLOWING' | 'CONVERTED' | 'INVALID'
export type OpportunityStage = 'QUALIFICATION' | 'PROPOSAL' | 'NEGOTIATION' | 'WON' | 'LOST'

export interface UserProfile {
  id: number
  username: string
  realName: string
  deptId: number | null
  deptName: string | null
  roleId: number
  roleCode: string
  roleName: string
  email: string | null
  phone: string | null
  permissions: string[]
}

export interface LoginResponse {
  token: string
  expiresAt: string
  user: UserProfile
}

export interface DashboardOverview {
  todayDocCount: number
  yesterdayDocCount: number
  docChangePercent: number
  docTrend: number[]
  apiTotalRequests: number
  apiSuccessRate: number
  apiTrend: number[]
  activeUsers: number
  peakActiveUsers: number
  activeUserTrend: number[]
  avgElapsedMs: number
  p95ElapsedMs: number
  avgElapsedTrend: number[]
  pendingAuditCount: number
  healthyNodes: number
  totalNodes: number
  generatedAt: string
}

export interface TrendPoint {
  date: string
  label: string
  docCount: number
  apiCount: number
}

export interface DocumentAudit {
  id: number
  operatorId: number
  operatorName: string
  fromStatus: DocumentStatus | null
  toStatus: DocumentStatus
  action: DocumentAction
  comment: string | null
  createdAt: string
}

export interface DocumentItem {
  id: number
  docNo: string
  businessType: BusinessType
  title: string
  applicantId: number
  applicantName: string
  requestService: string
  amount: number | null
  refOrderId: number | null
  refOrderNo: string | null
  status: DocumentStatus
  payloadJson: string | null
  submittedAt: string | null
  updatedAt: string
  createdAt: string
  audits: DocumentAudit[]
}

export interface SaveDocumentPayload {
  businessType: BusinessType
  title: string
  requestService?: string
  amount?: number | null
  refOrderId?: number | null
  payloadJson?: string
}

export interface AuditDocumentPayload {
  approve: boolean
  comment?: string
  completeDirectly?: boolean
}

export interface CustomerItem {
  id: number
  customerCode: string
  name: string
  level: CustomerLevel
  contactName: string | null
  contactPhone: string | null
  creditLimit: number
  status: number
  createdAt: string
  orderCount: number
  totalOrderAmount: number
  activeOrderAmount: number
  availableCredit: number
}

export interface CustomerOption {
  id: number
  customerCode: string
  name: string
  level: CustomerLevel
  creditLimit: number
  activeOrderAmount: number
  availableCredit: number
  status: number
}

export interface SaveCustomerPayload {
  customerCode?: string
  name: string
  level: CustomerLevel
  contactName?: string | null
  contactPhone?: string | null
  creditLimit: number
  status?: number
}

export interface OrderItem {
  id: number
  orderNo: string
  customerId: number
  customerName: string
  customerCode: string
  title: string
  amount: number
  status: OrderStatus
  ownerId: number
  ownerName: string
  deliveryDate: string | null
  remark: string | null
  createdAt: string
  updatedAt: string
  settlementDocId: number | null
  settlementDocNo: string | null
  settlementDocStatus: DocumentStatus | null
  opportunityId: number | null
  opportunityNo: string | null
  opportunityTitle: string | null
}

export interface SaveOrderPayload {
  customerId: number | null
  title: string
  amount: number
  deliveryDate?: string | null
  remark?: string | null
  opportunityId?: number | null
}

export interface CommonUserOption {
  id: number
  username: string
  realName: string
  deptName: string | null
}

export interface LeadItem {
  id: number
  leadNo: string
  name: string
  companyName: string
  contactName: string | null
  contactPhone: string | null
  source: LeadSource
  estimatedAmount: number
  ownerId: number
  ownerName: string
  status: LeadStatus
  remark: string | null
  convertedAt: string | null
  opportunityId: number | null
  opportunityNo: string | null
  createdAt: string
  updatedAt: string
}

export interface SaveLeadPayload {
  name: string
  companyName: string
  contactName?: string | null
  contactPhone?: string | null
  source: LeadSource | ''
  estimatedAmount: number
  ownerId?: number | null
  status?: LeadStatus
  remark?: string | null
}

export interface ConvertLeadPayload {
  title?: string
  customerId?: number | null
  estimatedAmount?: number | null
  expectedCloseDate?: string | null
}

export interface OpportunityItem {
  id: number
  oppNo: string
  title: string
  leadId: number | null
  leadName: string | null
  customerId: number | null
  customerName: string | null
  companyName: string
  contactName: string | null
  contactPhone: string | null
  estimatedAmount: number
  stage: OpportunityStage
  ownerId: number
  ownerName: string
  expectedCloseDate: string | null
  wonAt: string | null
  orderId: number | null
  orderNo: string | null
  remark: string | null
  createdAt: string
  updatedAt: string
  allowedNextStages: OpportunityStage[]
}

export interface OpportunityOption {
  id: number
  oppNo: string
  title: string
  companyName: string
  customerId: number | null
  estimatedAmount: number
  stage: OpportunityStage
  expectedCloseDate: string | null
  orderId: number | null
}

export interface SaveOpportunityPayload {
  title: string
  customerId?: number | null
  companyName?: string | null
  contactName?: string | null
  contactPhone?: string | null
  estimatedAmount: number
  ownerId?: number | null
  expectedCloseDate?: string | null
  remark?: string | null
}

export interface PerformanceWeights {
  lead: number
  opportunity: number
  orderCount: number
  orderAmount: number
}

export interface PerformanceItem {
  targetId: number
  userId: number
  username: string
  realName: string
  deptName: string | null
  month: string
  leadTargetCount: number
  leadActualCount: number
  leadRate: number
  opportunityTargetCount: number
  opportunityActualCount: number
  opportunityRate: number
  orderTargetCount: number
  orderActualCount: number
  orderCountRate: number
  orderTargetAmount: number
  orderActualAmount: number
  orderAmountRate: number
  wonOpportunityCount: number
  wonOpportunityAmount: number
  compositeRate: number
  score: number
  grade: string
  commissionRate: number
  bonusBase: number
  bonusMultiplier: number
  commissionAmount: number
  performanceBonus: number
  totalPayable: number
  targetRemark: string | null
  updatedAt: string
}

export interface UnconfiguredUser {
  userId: number
  username: string
  realName: string
  deptName: string | null
}

export interface PerformanceTotals {
  targetUserCount: number
  completedOrderCount: number
  completedOrderAmount: number
  totalCommission: number
  totalBonus: number
  totalPayable: number
  avgScore: number
}

export interface PerformanceSummary {
  month: string
  monthStart: string
  monthEnd: string
  viewAll: boolean
  weights: PerformanceWeights
  items: PerformanceItem[]
  unconfiguredUsers: UnconfiguredUser[]
  totals: PerformanceTotals
  generatedAt: string
}

export interface PerformanceDetail {
  item: PerformanceItem
  weights: PerformanceWeights
  leads: LeadItem[]
  opportunities: OpportunityItem[]
  orders: OrderItem[]
  generatedAt: string
}

export interface SavePerformanceTargetPayload {
  month: string
  userId: number | null
  leadTargetCount: number
  opportunityTargetCount: number
  orderTargetCount: number
  orderTargetAmount: number
  commissionRate: number
  bonusBase: number
  remark?: string | null
}

export interface TypeDistributionItem {
  type: BusinessType
  count: number
  amount: number
}

export interface AnalyticsTrendPoint {
  date: string
  label: string
  orderAmount: number
  orderCount: number
  documentCount: number
}

export interface TopCustomer {
  customerId: number
  customerName: string
  orderCount: number
  amount: number
}

export interface AnalyticsSummary {
  days: number
  startDate: string
  endDate: string
  totalDocumentCount: number
  totalOrderAmount: number
  pendingAuditCount: number
  completedDocumentCount: number
  approvedCount: number
  rejectedCount: number
  approvalRate: number
  avgProcessHours: number
  typeDistribution: TypeDistributionItem[]
  trend: AnalyticsTrendPoint[]
  topCustomers: TopCustomer[]
}

export interface OpsApiLogItem {
  id: number
  method: string
  path: string
  statusCode: number
  elapsedMs: number
  clientIp: string | null
  userId: number | null
  userName: string | null
  traceId: string | null
  createdAt: string
}

export interface SlowEndpoint {
  method: string
  path: string
  requestCount: number
  avgElapsedMs: number
  maxElapsedMs: number
  errorCount: number
  errorRate: number
}

export interface StatusDistributionItem {
  statusCode: number
  count: number
}

export interface ApiMetrics {
  totalRequests: number
  successRate: number
  errorRate: number
  avgElapsedMs: number
  p95ElapsedMs: number
  slowEndpoints: SlowEndpoint[]
  statusDistribution: StatusDistributionItem[]
}

export interface ServiceNode {
  id: number
  nodeName: string
  nodeType: NodeType
  endpoint: string
  status: NodeHealthStatus
  cpuPercent: number
  memoryMb: number
  activeConnections: number
  extraMetricLabel: string | null
  lastHeartbeatAt: string
}

export interface SyncTask {
  id: number
  taskCode: string
  name: string
  sourceTarget: string
  lastStatus: SyncTaskStatus
  processedCount: number
  durationMs: number
  lastRunAt: string | null
  lastMessage: string | null
}

export interface JobItem {
  id: number
  jobCode: string
  name: string
  handlerKey: string
  intervalSeconds: number
  isEnabled: boolean
  lastRunAt: string | null
  nextRunAt: string | null
  lastStatus: JobLastStatus
  description: string | null
}

export interface SaveJobPayload {
  name: string
  handlerKey: string
  intervalSeconds: number
  isEnabled: boolean
  description?: string | null
}

export interface JobLogItem {
  id: number
  jobId: number
  triggerType: TriggerType
  status: JobLogStatus
  durationMs: number
  outputMessage: string
  executedAt: string
}

export interface JobTriggerResult {
  job: JobItem
  log: JobLogItem
}

export interface DepartmentItem {
  id: number
  parentId: number | null
  name: string
  leader: string | null
  leaderUserId: number | null
  type: DepartmentType
  path: string
  sortOrder: number
  status: number
  createdAt: string
  userCount: number
}

export interface SaveDepartmentPayload {
  parentId?: number | null
  name: string
  leader?: string | null
  leaderUserId?: number | null
  type?: DepartmentType
  sortOrder: number
  status: number
}

export interface UserItem {
  id: number
  username: string
  realName: string
  deptId: number | null
  deptName: string | null
  roleId: number
  roleCode: string | null
  roleName: string | null
  email: string | null
  phone: string | null
  status: number
  lastLoginAt: string | null
  createdAt: string
}

export interface CreateUserPayload {
  username: string
  password?: string
  realName: string
  deptId?: number | null
  email?: string | null
  phone?: string | null
  roleId: number | null
  status: number
}

export interface UpdateUserPayload {
  realName: string
  deptId?: number | null
  email?: string | null
  phone?: string | null
  roleId: number | null
  status: number
}

export interface RoleItem {
  id: number
  code: string
  name: string
  description: string | null
  dataScope: DataScope
  status: number
  createdAt: string
  userCount: number
  permissionCount: number
  permissionIds: number[]
}

export interface SaveRolePayload {
  code?: string
  name: string
  description?: string | null
  dataScope?: DataScope
  status: number
}

export interface UserPermissionConfig {
  userId: number
  username: string
  realName: string
  roleId: number
  roleName: string
  roleCode: string
  roleDataScope: DataScope
  rolePermissionIds: number[]
  allowPermissionIds: number[]
  denyPermissionIds: number[]
}

export interface UpdateUserPermissionsPayload {
  allowPermissionIds: number[]
  denyPermissionIds: number[]
}

export interface PermissionNode {
  id: number
  parentId: number | null
  code: string
  name: string
  type: PermissionType
  routePath: string | null
  sortOrder: number
  children: PermissionNode[]
}

export interface OperationLogItem {
  id: number
  userId: number | null
  username: string
  module: string
  action: string
  httpMethod: string
  requestPath: string
  requestSummary: string | null
  clientIp: string | null
  isSuccess: boolean
  errorMsg: string | null
  elapsedMs: number
  createdAt: string
}
