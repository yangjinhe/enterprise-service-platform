import { get, post, put } from './http'
import type {
  ConvertLeadPayload,
  LeadItem,
  LeadSource,
  LeadStatus,
  OpportunityItem,
  PageResult,
  SaveLeadPayload
} from '@/types'

export interface LeadQueryParams {
  page?: number
  pageSize?: number
  keyword?: string
  status?: LeadStatus | ''
  source?: LeadSource | ''
  ownerId?: number | ''
}

/** 分页查询线索。 */
export function getLeadsApi(params: LeadQueryParams): Promise<PageResult<LeadItem>> {
  return get<PageResult<LeadItem>>('/leads', params)
}

/** 新增线索。 */
export function createLeadApi(data: SaveLeadPayload): Promise<LeadItem> {
  return post<LeadItem>('/leads', data)
}

/** 编辑新建/跟进中的线索。 */
export function updateLeadApi(id: number, data: SaveLeadPayload): Promise<LeadItem> {
  return put<LeadItem>(`/leads/${id}`, data)
}

/** 线索转商机，返回新建的商机。 */
export function convertLeadApi(id: number, data: ConvertLeadPayload): Promise<OpportunityItem> {
  return post<OpportunityItem>(`/leads/${id}/convert`, data)
}
