import { downloadFile, get, post, put, remove } from './http'
import type {
  AuditDocumentPayload,
  BusinessType,
  DocumentItem,
  DocumentStatus,
  PageResult,
  SaveDocumentPayload
} from '@/types'

export interface DocumentQueryParams {
  page?: number
  pageSize?: number
  docNo?: string
  businessType?: BusinessType | ''
  status?: DocumentStatus | ''
}

/** 按条件分页查询业务单据。 */
export function getDocumentsApi(params: DocumentQueryParams): Promise<PageResult<DocumentItem>> {
  return get<PageResult<DocumentItem>>('/documents', params)
}

/** 获取单据详情（含审批流与 JSON 载荷）。 */
export function getDocumentApi(id: number): Promise<DocumentItem> {
  return get<DocumentItem>(`/documents/${id}`)
}

/** 新建草稿单据。 */
export function createDocumentApi(data: SaveDocumentPayload): Promise<DocumentItem> {
  return post<DocumentItem>('/documents', data)
}

/** 修改草稿/已驳回单据。 */
export function updateDocumentApi(id: number, data: SaveDocumentPayload): Promise<DocumentItem> {
  return put<DocumentItem>(`/documents/${id}`, data)
}

/** 删除草稿/已驳回单据。 */
export function deleteDocumentApi(id: number): Promise<null> {
  return remove<null>(`/documents/${id}`)
}

/** 提交单据进入待审核。 */
export function submitDocumentApi(id: number, comment?: string): Promise<DocumentItem> {
  return post<DocumentItem>(`/documents/${id}/submit`, { comment: comment || null })
}

/** 审核待审核单据（通过/驳回，可直接办结）。 */
export function auditDocumentApi(id: number, data: AuditDocumentPayload): Promise<DocumentItem> {
  return post<DocumentItem>(`/documents/${id}/audit`, data)
}

/** 确认办结处理中的单据。 */
export function completeDocumentApi(id: number, comment?: string): Promise<DocumentItem> {
  return post<DocumentItem>(`/documents/${id}/complete`, { comment: comment || null })
}

/** 按当前筛选条件导出 CSV 文件。 */
export function exportDocumentsApi(params: DocumentQueryParams): Promise<void> {
  const { page: _page, pageSize: _pageSize, ...filters } = params
  return downloadFile('/documents/export', filters, `business_documents_${Date.now()}.csv`)
}
