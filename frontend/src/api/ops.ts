import { get, post, put } from './http'
import type {
  ApiMetrics,
  JobItem,
  JobLogItem,
  JobTriggerResult,
  OpsApiLogItem,
  PageResult,
  SaveJobPayload,
  ServiceNode,
  SyncTask
} from '@/types'

export interface ApiLogQueryParams {
  page?: number
  pageSize?: number
  path?: string
  method?: string
  statusGroup?: string
  minElapsedMs?: number | ''
}

/** 分页查询 API 调用明细。 */
export function getApiLogsApi(params: ApiLogQueryParams): Promise<PageResult<OpsApiLogItem>> {
  return get<PageResult<OpsApiLogItem>>('/ops/api-logs', params)
}

/** 获取 API 接口监控总览指标。 */
export function getApiMetricsApi(): Promise<ApiMetrics> {
  return get<ApiMetrics>('/ops/api-metrics')
}

/** 获取服务节点状态（读取最近一次巡检结果）。 */
export function getNodesApi(): Promise<ServiceNode[]> {
  return get<ServiceNode[]>('/ops/nodes')
}

/** 触发全部服务节点立即巡检并返回最新指标。 */
export function checkNodesApi(): Promise<ServiceNode[]> {
  return post<ServiceNode[]>('/ops/nodes/check')
}

/** 获取数据同步任务列表。 */
export function getSyncTasksApi(): Promise<SyncTask[]> {
  return get<SyncTask[]>('/ops/sync-tasks')
}

/** 立即执行指定同步任务。 */
export function runSyncTaskApi(id: number): Promise<SyncTask> {
  return post<SyncTask>(`/ops/sync-tasks/${id}/run`)
}

/** 获取全部定时任务。 */
export function getJobsApi(): Promise<JobItem[]> {
  return get<JobItem[]>('/ops/jobs')
}

/** 新增定时任务。 */
export function createJobApi(data: SaveJobPayload): Promise<JobItem> {
  return post<JobItem>('/ops/jobs', data)
}

/** 编辑定时任务。 */
export function updateJobApi(id: number, data: SaveJobPayload): Promise<JobItem> {
  return put<JobItem>(`/ops/jobs/${id}`, data)
}

/** 切换任务启停状态。 */
export function toggleJobApi(id: number): Promise<JobItem> {
  return post<JobItem>(`/ops/jobs/${id}/toggle`)
}

/** 立即触发一次任务（MANUAL）。 */
export function triggerJobApi(id: number): Promise<JobTriggerResult> {
  return post<JobTriggerResult>(`/ops/jobs/${id}/trigger`)
}

/** 分页查询任务执行日志。 */
export function getJobLogsApi(id: number, page = 1, pageSize = 10): Promise<PageResult<JobLogItem>> {
  return get<PageResult<JobLogItem>>(`/ops/jobs/${id}/logs`, { page, pageSize })
}
