import { get, post, put } from './http'
import type { LoginResponse, UserProfile } from '@/types'

/** 登录并获取 JWT 与当前用户资料。 */
export function loginApi(data: { username: string; password: string }): Promise<LoginResponse> {
  return post<LoginResponse>('/auth/login', data)
}

/** 读取当前登录用户的最新资料与权限码。 */
export function getProfileApi(): Promise<UserProfile> {
  return get<UserProfile>('/auth/profile')
}

/** 修改当前用户密码。 */
export function changePasswordApi(data: { oldPassword: string; newPassword: string }): Promise<null> {
  return put<null>('/auth/password', data)
}
