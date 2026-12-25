import { get, post, put } from './http'
import type {
  OpportunityItem,
  OpportunityOption,
  OpportunityStage,
  PageResult,
  SaveOpportunityPayload
} from '@/types'

export interface OpportunityQueryParams {
  page?: number
  pageSize?: number
  keyword?: string
  stage?: OpportunityStage | ''
  ownerId?: number | ''
}

/** 分页查询商机。 */
export function getOpportunitiesApi(params: OpportunityQueryParams): Promise<PageResult<OpportunityItem>> {
  return get<PageResult<OpportunityItem>>('/opportunities', params)
}

/** 读取商机详情。 */
export function getOpportunityApi(id: number): Promise<OpportunityItem> {
  return get<OpportunityItem>(`/opportunities/${id}`)
}

/** 返回可关联订单的商机下拉选项（未输单且尚未转订单）。 */
export function getOpportunityOptionsApi(): Promise<OpportunityOption[]> {
  return get<OpportunityOption[]>('/opportunities/options')
}

/** 直接创建商机。 */
export function createOpportunityApi(data: SaveOpportunityPayload): Promise<OpportunityItem> {
  return post<OpportunityItem>('/opportunities', data)
}

/** 编辑未转订单商机的基础信息。 */
export function updateOpportunityApi(id: number, data: SaveOpportunityPayload): Promise<OpportunityItem> {
  return put<OpportunityItem>(`/opportunities/${id}`, data)
}

/** 推进商机阶段。 */
export function changeOpportunityStageApi(id: number, stage: OpportunityStage, remark?: string): Promise<OpportunityItem> {
  return post<OpportunityItem>(`/opportunities/${id}/stage`, { stage, remark: remark || null })
}
