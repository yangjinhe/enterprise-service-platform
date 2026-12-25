import { get, post, put, remove } from './http'
import type {
  CreateUserPayload,
  DepartmentItem,
  OperationLogItem,
  PageResult,
  PermissionNode,
  RoleItem,
  SaveDepartmentPayload,
  SaveRolePayload,
  UpdateUserPermissionsPayload,
  UpdateUserPayload,
  UserItem,
  UserPermissionConfig
} from '@/types'

export interface UserQueryParams {
  page?: number
  pageSize?: number
  keyword?: string
  deptId?: number | ''
  status?: number | ''
  roleId?: number | ''
}

export interface OperationLogQueryParams {
  page?: number
  pageSize?: number
  username?: string
  module?: string
  isSuccess?: boolean | ''
  startDate?: string
  endDate?: string
}

/** 获取全部部门（按排序号）。 */
export function getDepartmentsApi(): Promise<DepartmentItem[]> {
  return get<DepartmentItem[]>('/sys/departments')
}

/** 新增部门。 */
export function createDepartmentApi(data: SaveDepartmentPayload): Promise<DepartmentItem> {
  return post<DepartmentItem>('/sys/departments', data)
}

/** 修改部门。 */
export function updateDepartmentApi(id: number, data: SaveDepartmentPayload): Promise<DepartmentItem> {
  return put<DepartmentItem>(`/sys/departments/${id}`, data)
}

/** 删除部门。 */
export function deleteDepartmentApi(id: number): Promise<null> {
  return remove<null>(`/sys/departments/${id}`)
}

/** 分页查询系统用户。 */
export function getUsersApi(params: UserQueryParams): Promise<PageResult<UserItem>> {
  return get<PageResult<UserItem>>('/sys/users', params)
}

/** 新增系统用户。 */
export function createUserApi(data: CreateUserPayload): Promise<UserItem> {
  return post<UserItem>('/sys/users', data)
}

/** 修改系统用户。 */
export function updateUserApi(id: number, data: UpdateUserPayload): Promise<UserItem> {
  return put<UserItem>(`/sys/users/${id}`, data)
}

/** 删除系统用户。 */
export function deleteUserApi(id: number): Promise<null> {
  return remove<null>(`/sys/users/${id}`)
}

/** 重置用户密码为默认密码 123456。 */
export function resetUserPasswordApi(id: number): Promise<null> {
  return post<null>(`/sys/users/${id}/reset-password`)
}

/** 获取用户菜单权限配置（角色继承 + 个人覆盖）。 */
export function getUserPermissionsApi(id: number): Promise<UserPermissionConfig> {
  return get<UserPermissionConfig>(`/sys/users/${id}/permissions`)
}

/** 保存用户个人菜单权限覆盖。 */
export function updateUserPermissionsApi(id: number, data: UpdateUserPermissionsPayload): Promise<UserPermissionConfig> {
  return put<UserPermissionConfig>(`/sys/users/${id}/permissions`, data)
}

/** 获取用户管理使用的完整权限树。 */
export function getUserPermissionTreeApi(): Promise<PermissionNode[]> {
  return get<PermissionNode[]>('/sys/users/permission-tree')
}

/** 获取全部角色（含权限 ID 集合）。 */
export function getRolesApi(): Promise<RoleItem[]> {
  return get<RoleItem[]>('/sys/roles')
}

/** 新增角色。 */
export function createRoleApi(data: SaveRolePayload): Promise<RoleItem> {
  return post<RoleItem>('/sys/roles', data)
}

/** 修改角色。 */
export function updateRoleApi(id: number, data: SaveRolePayload): Promise<RoleItem> {
  return put<RoleItem>(`/sys/roles/${id}`, data)
}

/** 删除角色。 */
export function deleteRoleApi(id: number): Promise<null> {
  return remove<null>(`/sys/roles/${id}`)
}

/** 获取完整权限树。 */
export function getPermissionTreeApi(): Promise<PermissionNode[]> {
  return get<PermissionNode[]>('/sys/roles/permissions/tree')
}

/** 覆盖保存角色权限集合。 */
export function updateRolePermissionsApi(id: number, permissionIds: number[]): Promise<RoleItem> {
  return put<RoleItem>(`/sys/roles/${id}/permissions`, { permissionIds })
}

/** 分页查询系统操作日志。 */
export function getOperationLogsApi(params: OperationLogQueryParams): Promise<PageResult<OperationLogItem>> {
  return get<PageResult<OperationLogItem>>('/sys/operation-logs', params)
}
