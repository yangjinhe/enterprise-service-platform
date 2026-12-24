import { get, post, put } from './http'
import type { OrderItem, OrderStatus, PageResult, SaveOrderPayload } from '@/types'

export interface OrderQueryParams {
  page?: number
  pageSize?: number
  keyword?: string
  status?: OrderStatus | ''
  customerId?: number | ''
}

/** 分页查询订单。 */
export function getOrdersApi(params: OrderQueryParams): Promise<PageResult<OrderItem>> {
  return get<PageResult<OrderItem>>('/orders', params)
}

/** 读取单个订单详情。 */
export function getOrderApi(id: number): Promise<OrderItem> {
  return get<OrderItem>(`/orders/${id}`)
}

/** 新增订单。 */
export function createOrderApi(data: SaveOrderPayload): Promise<OrderItem> {
  return post<OrderItem>('/orders', data)
}

/** 修改待处理/处理中订单。 */
export function updateOrderApi(id: number, data: SaveOrderPayload): Promise<OrderItem> {
  return put<OrderItem>(`/orders/${id}`, data)
}

/** 流转订单状态（完成时自动生成结算单）。 */
export function changeOrderStatusApi(id: number, status: OrderStatus, remark?: string): Promise<OrderItem> {
  return post<OrderItem>(`/orders/${id}/status`, { status, remark: remark || null })
}

/** 为已完成订单手动发起结算单。 */
export function createSettlementApi(id: number): Promise<OrderItem> {
  return post<OrderItem>(`/orders/${id}/create-settlement`)
}
