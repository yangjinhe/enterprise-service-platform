import { get, post, put, remove } from './http'
import type { CustomerItem, CustomerLevel, CustomerOption, PageResult, SaveCustomerPayload } from '@/types'

export interface CustomerQueryParams {
  page?: number
  pageSize?: number
  keyword?: string
  level?: CustomerLevel | ''
  status?: number | ''
}

/** 分页查询客户及订单/授信汇总。 */
export function getCustomersApi(params: CustomerQueryParams): Promise<PageResult<CustomerItem>> {
  return get<PageResult<CustomerItem>>('/customers', params)
}

/** 获取客户下拉选项（包含停用客户及实时可用额度）。 */
export function getCustomerOptionsApi(): Promise<CustomerOption[]> {
  return get<CustomerOption[]>('/customers/options')
}

/** 新增客户。 */
export function createCustomerApi(data: SaveCustomerPayload): Promise<CustomerItem> {
  return post<CustomerItem>('/customers', data)
}

/** 修改客户。 */
export function updateCustomerApi(id: number, data: SaveCustomerPayload): Promise<CustomerItem> {
  return put<CustomerItem>(`/customers/${id}`, data)
}

/** 删除无关联订单的客户。 */
export function deleteCustomerApi(id: number): Promise<null> {
  return remove<null>(`/customers/${id}`)
}
