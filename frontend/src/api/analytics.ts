import { get } from './http'
import type { AnalyticsSummary } from '@/types'

/** 获取近 days 天的业务分析聚合结果。 */
export function getAnalyticsSummaryApi(days: number): Promise<AnalyticsSummary> {
  return get<AnalyticsSummary>('/analytics/summary', { days })
}
