import { get } from './http'
import type { CommonUserOption } from '@/types'

/** 获取启用中的用户下拉选项（线索/商机归属、绩效指标选择员工共用）。 */
export function getCommonUsersApi(): Promise<CommonUserOption[]> {
  return get<CommonUserOption[]>('/common/users')
}
