import { get, post, put } from './http'
import type {
  PerformanceDetail,
  PerformanceItem,
  PerformanceSummary,
  SavePerformanceTargetPayload
} from '@/types'

/** 查询指定月份的绩效汇总；普通员工仅返回本人数据。 */
export function getPerformanceSummaryApi(month?: string): Promise<PerformanceSummary> {
  return get<PerformanceSummary>('/performance/summary', { month })
}

/** 查询某员工某月的绩效明细及贡献明细。 */
export function getPerformanceDetailApi(month: string, userId?: number): Promise<PerformanceDetail> {
  return get<PerformanceDetail>('/performance/detail', { month, userId })
}

/** 录入月度绩效指标。 */
export function createPerformanceTargetApi(data: SavePerformanceTargetPayload): Promise<PerformanceItem> {
  return post<PerformanceItem>('/performance/targets', data)
}

/** 调整已录入的月度绩效指标。 */
export function updatePerformanceTargetApi(id: number, data: SavePerformanceTargetPayload): Promise<PerformanceItem> {
  return put<PerformanceItem>(`/performance/targets/${id}`, data)
}
