import { get } from './http'
import type { DashboardOverview, ServiceNode, TrendPoint } from '@/types'

/** 获取工作台 KPI 总览。 */
export function getOverviewApi(): Promise<DashboardOverview> {
  return get<DashboardOverview>('/dashboard/overview')
}

/** 获取近 N 天业务量与 API 调用量趋势。 */
export function getTrendsApi(days = 14): Promise<TrendPoint[]> {
  return get<TrendPoint[]>('/dashboard/trends', { days })
}

/** 获取服务节点状态列表。 */
export function getDashboardNodesApi(): Promise<ServiceNode[]> {
  return get<ServiceNode[]>('/dashboard/nodes')
}
