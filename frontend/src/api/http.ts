import axios, { AxiosError, type AxiosResponse } from 'axios'
import { ElMessage } from 'element-plus'
import type { ApiResponse } from '@/types'
import { PROFILE_KEY, TOKEN_KEY } from '@/utils/storage'

/** 业务错误对象：携带后端统一响应中的业务码，调用方通常只需处理 Promise 拒绝。 */
export class ApiError extends Error {
  code: number

  constructor(code: number, message: string) {
    super(message)
    this.name = 'ApiError'
    this.code = code
  }
}

const http = axios.create({
  baseURL: '/api',
  timeout: 30000
})

let redirectingToLogin = false

/** 清理本地登录态并跳转登录页；用一次性标记避免并发 401 触发多次提示与跳转。 */
function handleUnauthorized() {
  localStorage.removeItem(TOKEN_KEY)
  localStorage.removeItem(PROFILE_KEY)
  if (redirectingToLogin) return
  if (window.location.pathname.startsWith('/login')) return
  redirectingToLogin = true
  ElMessage.warning('登录状态已失效，请重新登录')
  const redirect = encodeURIComponent(window.location.pathname + window.location.search)
  window.setTimeout(() => {
    window.location.href = `/login?redirect=${redirect}`
  }, 300)
}

// 请求拦截：自动注入 Bearer Token。
http.interceptors.request.use((config) => {
  const token = localStorage.getItem(TOKEN_KEY)
  if (token) {
    config.headers.Authorization = `Bearer ${token}`
  }
  return config
})

// 响应拦截：统一解包业务码；业务错误自动弹出提示，401 清理登录态。
http.interceptors.response.use(
  (response: AxiosResponse) => {
    if (response.config.responseType === 'blob') return response
    const payload = response.data as ApiResponse<unknown> | undefined
    if (payload && typeof payload.code === 'number') {
      if (payload.code === 200) return response
      const message = payload.message || '请求失败'
      if (payload.code === 401) {
        handleUnauthorized()
      } else {
        ElMessage.error(message)
      }
      return Promise.reject(new ApiError(payload.code, message))
    }
    return response
  },
  (error: AxiosError<ApiResponse<unknown>>) => {
    if (axios.isCancel(error)) return Promise.reject(error)
    const status = error.response?.status
    const backendMessage = error.response?.data && typeof error.response.data === 'object' ? error.response.data.message : undefined
    const message = backendMessage || (status === 403
      ? '无权限执行此操作'
      : status === 401
        ? '未登录或登录状态已过期'
        : status
          ? `请求失败（HTTP ${status}）`
          : '网络连接异常，请检查后端服务是否可用')
    if (status === 401) {
      handleUnauthorized()
    } else {
      ElMessage.error(message)
    }
    return Promise.reject(new ApiError(status ?? 0, message))
  }
)

/** 过滤空字符串、null、undefined 查询参数，避免把空筛选项传给后端。 */
function cleanParams(params?: object): Record<string, unknown> | undefined {
  if (!params) return undefined
  const result: Record<string, unknown> = {}
  Object.entries(params).forEach(([key, value]) => {
    if (value !== undefined && value !== null && value !== '') result[key] = value
  })
  return result
}

/** GET 请求并返回统一响应中的 data。 */
export async function get<T>(url: string, params?: object): Promise<T> {
  const response = await http.get<ApiResponse<T>>(url, { params: cleanParams(params) })
  return response.data.data
}

/** POST 请求并返回统一响应中的 data。 */
export async function post<T>(url: string, data?: unknown): Promise<T> {
  const response = await http.post<ApiResponse<T>>(url, data)
  return response.data.data
}

/** PUT 请求并返回统一响应中的 data。 */
export async function put<T>(url: string, data?: unknown): Promise<T> {
  const response = await http.put<ApiResponse<T>>(url, data)
  return response.data.data
}

/** DELETE 请求并返回统一响应中的 data。 */
export async function remove<T>(url: string): Promise<T> {
  const response = await http.delete<ApiResponse<T>>(url)
  return response.data.data
}

/** 以 Blob 下载后端文件（例如 CSV 导出），自动解析 Content-Disposition 文件名。 */
export async function downloadFile(url: string, params: object | undefined, fallbackName: string): Promise<void> {
  const response = await http.get<Blob>(url, { params: cleanParams(params), responseType: 'blob' })
  const disposition = String(response.headers['content-disposition'] || '')
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition)
  const filename = match ? decodeURIComponent(match[1]) : fallbackName
  const blobUrl = URL.createObjectURL(response.data)
  const link = document.createElement('a')
  link.href = blobUrl
  link.download = filename
  document.body.appendChild(link)
  link.click()
  document.body.removeChild(link)
  URL.revokeObjectURL(blobUrl)
}

export default http
