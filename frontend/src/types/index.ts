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
}

export interface SaveOrderPayload {
  customerId: number | null
  title: string
  amount: number
  deliveryDate?: string | null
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
  sortOrder: number
  status: number
  createdAt: string
  userCount: number
}

export interface SaveDepartmentPayload {
  parentId?: number | null
  name: string
  leader?: string | null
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
  status: number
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
