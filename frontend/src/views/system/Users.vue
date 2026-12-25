<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref } from 'vue'
import { ElMessage, ElMessageBox, type ElTree, type FormInstance, type FormRules } from 'element-plus'
import {
  createDepartmentApi,
  createUserApi,
  deleteDepartmentApi,
  deleteUserApi,
  getDepartmentsApi,
  getRolesApi,
  getUserPermissionTreeApi,
  getUserPermissionsApi,
  getUsersApi,
  resetUserPasswordApi,
  updateDepartmentApi,
  updateUserPermissionsApi,
  updateUserApi
} from '@/api/system'
import { useUserStore } from '@/stores/user'
import type {
  DataScope,
  DepartmentItem,
  DepartmentType,
  PermissionNode,
  RoleItem,
  UserItem,
  UserPermissionConfig
} from '@/types'
import { formatDateTime } from '@/utils/format'

// 组织与用户：左侧组织树（部门增删改），右侧用户分页列表（CRUD、角色分配、启停、重置密码）。
interface DeptTreeNode extends DepartmentItem {
  children: DeptTreeNode[]
  totalUserCount: number
}

const userStore = useUserStore()

// ---------- 组织架构树 ----------
const depts = ref<DepartmentItem[]>([])
const deptTree = ref<DeptTreeNode[]>([])
const deptLoading = ref(false)
const treeKey = ref(0)
const expandedKeys = ref<number[]>([])

// ---------- 用户列表 ----------
const users = ref<UserItem[]>([])
const roles = ref<RoleItem[]>([])
const total = ref(0)
const page = ref(1)
const pageSize = ref(10)
const loading = ref(false)
const updatingUserId = ref<number | null>(null)
const filters = reactive<{
  keyword: string
  deptId: number | ''
  status: number | ''
  roleId: number | ''
}>({
  keyword: '',
  deptId: '',
  status: '',
  roleId: ''
})

const canManageUser = computed(() => userStore.can('sys:user:manage'))
const canManageDept = computed(() => userStore.can('sys:dept:manage'))
const totalDeptUsers = computed(() => depts.value.reduce((sum, dept) => sum + dept.userCount, 0))

const deptTypeOptions: Array<{ value: DepartmentType; label: string }> = [
  { value: 'COMPANY', label: '总公司' },
  { value: 'BUSINESS_CENTER', label: '业务中心' },
  { value: 'SALES_TEAM', label: '销售团队' },
  { value: 'DEPARTMENT', label: '普通部门' }
]

/** 组织节点类型中文名。 */
function deptTypeLabel(type: DepartmentType | undefined): string {
  return deptTypeOptions.find((item) => item.value === type)?.label ?? '普通部门'
}

const dataScopeLabels: Record<DataScope, string> = {
  ALL: '全部数据',
  DEPT_AND_CHILDREN: '本部门及下级',
  DEPT: '本部门',
  SELF: '仅本人'
}

/** 数据范围中文名。 */
function dataScopeLabel(scope: DataScope | undefined): string {
  return scope ? dataScopeLabels[scope] : '仅本人'
}

/** 根据用户所属角色取数据范围（用于列表展示）。 */
function userRoleScope(row: UserItem): DataScope {
  return roles.value.find((role) => role.id === row.roleId)?.dataScope ?? 'SELF'
}

/** 把扁平部门列表构建为带汇总人数的树，供组织树和树形下拉复用。 */
function buildDeptTree(list: DepartmentItem[]): DeptTreeNode[] {
  const map = new Map<number, DeptTreeNode>()
  list.forEach((dept) => map.set(dept.id, { ...dept, children: [], totalUserCount: dept.userCount }))
  const roots: DeptTreeNode[] = []
  map.forEach((node) => {
    const parent = node.parentId ? map.get(node.parentId) : undefined
    if (parent) parent.children.push(node)
    else roots.push(node)
  })
  /** 递归汇总本部门及所有下级部门的用户数。 */
  const accumulate = (node: DeptTreeNode): number => {
    node.children.sort((a, b) => a.sortOrder - b.sortOrder || a.id - b.id)
    node.totalUserCount = node.userCount + node.children.reduce((sum, child) => sum + accumulate(child), 0)
    return node.totalUserCount
  }
  roots.sort((a, b) => a.sortOrder - b.sortOrder || a.id - b.id).forEach(accumulate)
  return roots
}

/** 加载部门列表并重建组织树；默认展开全部部门节点。 */
async function loadDepts() {
  deptLoading.value = true
  try {
    depts.value = await getDepartmentsApi()
    deptTree.value = buildDeptTree(depts.value)
    expandedKeys.value = depts.value.map((dept) => dept.id)
    treeKey.value += 1
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    deptLoading.value = false
  }
}

/** 判断 candidateId 是否位于 ancestorId 的子树中（用于禁用会形成环的上级部门选项）。 */
function isDescendantOf(candidateId: number, ancestorId: number): boolean {
  let cursor: number | null | undefined = candidateId
  const visited = new Set<number>()
  while (cursor && !visited.has(cursor)) {
    if (cursor === ancestorId) return true
    visited.add(cursor)
    cursor = depts.value.find((dept) => dept.id === cursor)?.parentId
  }
  return false
}

/** 加载用户分页数据。 */
async function loadUsers() {
  loading.value = true
  try {
    const result = await getUsersApi({
      page: page.value,
      pageSize: pageSize.value,
      keyword: filters.keyword.trim(),
      deptId: filters.deptId,
      status: filters.status,
      roleId: filters.roleId
    })
    users.value = result.items
    total.value = result.total
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    loading.value = false
  }
}

/** 加载角色下拉选项（当前用户需具备角色查看权限，失败时静默留空）。 */
async function loadRoles() {
  try {
    roles.value = await getRolesApi()
  } catch {
    roles.value = []
  }
}

function handleSearch() {
  page.value = 1
  void loadUsers()
}

function handleReset() {
  filters.keyword = ''
  filters.deptId = ''
  filters.status = ''
  filters.roleId = ''
  page.value = 1
  void loadUsers()
}

/** 点击组织树节点：按该部门（含全部下级部门）筛选用户。 */
function handleDeptClick(data: DeptTreeNode) {
  filters.deptId = data.id
  page.value = 1
  void loadUsers()
}

/** 选择“全部组织”：清空部门筛选。 */
function selectAllDepts() {
  filters.deptId = ''
  page.value = 1
  void loadUsers()
}

// ---------- 部门新增/编辑 ----------
const deptDialogVisible = ref(false)
const deptDialogMode = ref<'create' | 'edit'>('create')
const editingDeptId = ref<number | null>(null)
const deptSubmitting = ref(false)
const deptFormRef = ref<FormInstance>()
const deptForm = reactive<{
  parentId: number | undefined | null
  name: string
  leader: string
  type: DepartmentType
  sortOrder: number
  status: number
}>({
  parentId: null,
  name: '',
  leader: '',
  type: 'DEPARTMENT',
  sortOrder: 0,
  status: 1
})

const deptRules: FormRules = {
  name: [
    { required: true, message: '请输入部门名称', trigger: 'blur' },
    { min: 2, max: 100, message: '部门名称长度需为 2-100 个字符', trigger: 'blur' }
  ]
}

// 编辑部门时禁用自身及其后代节点作为上级部门，从交互层面避免循环层级（后端仍会强制校验）。
const deptSelectProps = computed(() => ({
  label: 'name',
  children: 'children',
  disabled: (data: DeptTreeNode) => deptDialogMode.value === 'edit'
    && editingDeptId.value !== null
    && (data.id === editingDeptId.value || isDescendantOf(data.id, editingDeptId.value))
}))

/** 打开新增部门对话框；parentId 为空时创建顶级部门。 */
async function openDeptCreate(parentId: number | null) {
  deptDialogMode.value = 'create'
  editingDeptId.value = null
  deptForm.parentId = parentId
  deptForm.name = ''
  deptForm.leader = ''
  deptForm.type = parentId === null ? 'COMPANY' : 'DEPARTMENT'
  deptForm.sortOrder = 0
  deptForm.status = 1
  deptDialogVisible.value = true
  await nextTick()
  deptFormRef.value?.clearValidate()
}

/** 打开编辑部门对话框。 */
async function openDeptEdit(data: DeptTreeNode) {
  deptDialogMode.value = 'edit'
  editingDeptId.value = data.id
  deptForm.parentId = data.parentId
  deptForm.name = data.name
  deptForm.leader = data.leader ?? ''
  deptForm.type = data.type ?? 'DEPARTMENT'
  deptForm.sortOrder = data.sortOrder
  deptForm.status = data.status
  deptDialogVisible.value = true
  await nextTick()
  deptFormRef.value?.clearValidate()
}

/** 提交部门新增/编辑。 */
async function submitDeptForm() {
  if (!deptFormRef.value) return
  const valid = await deptFormRef.value.validate().catch(() => false)
  if (!valid) return
  deptSubmitting.value = true
  try {
    const payload = {
      parentId: typeof deptForm.parentId === 'number' ? deptForm.parentId : null,
      name: deptForm.name.trim(),
      leader: deptForm.leader.trim() || null,
      type: deptForm.type,
      sortOrder: deptForm.sortOrder,
      status: deptForm.status
    }
    if (deptDialogMode.value === 'create') {
      const created = await createDepartmentApi(payload)
      ElMessage.success(`部门“${created.name}”已创建`)
    } else if (editingDeptId.value) {
      const updated = await updateDepartmentApi(editingDeptId.value, payload)
      ElMessage.success(`部门“${updated.name}”已更新`)
    }
    deptDialogVisible.value = false
    await Promise.all([loadDepts(), loadUsers()])
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    deptSubmitting.value = false
  }
}

/** 删除部门（存在子部门或用户时会被后端拒绝并提示原因）。 */
async function handleDeptDelete(data: DeptTreeNode) {
  try {
    await ElMessageBox.confirm(`确认删除部门“${data.name}”吗？存在子部门或已分配用户时无法删除。`, '删除部门', {
      confirmButtonText: '确认删除',
      cancelButtonText: '取消',
      type: 'warning'
    })
  } catch {
    return
  }
  try {
    await deleteDepartmentApi(data.id)
    ElMessage.success('部门已删除')
    if (filters.deptId === data.id) filters.deptId = ''
    await Promise.all([loadDepts(), loadUsers()])
  } catch {
    // 错误提示由 Axios 拦截器处理。
  }
}

// ---------- 用户新增/编辑 ----------
const userDialogVisible = ref(false)
const userDialogMode = ref<'create' | 'edit'>('create')
const editingUserId = ref<number | null>(null)
const userSubmitting = ref(false)
const userFormRef = ref<FormInstance>()
const userForm = reactive<{
  username: string
  realName: string
  deptId: number | undefined | null
  roleId: number | undefined
  email: string
  phone: string
  password: string
  status: number
}>({
  username: '',
  realName: '',
  deptId: null,
  roleId: undefined,
  email: '',
  phone: '',
  password: '',
  status: 1
})

const isEditingSelf = computed(() => userDialogMode.value === 'edit' && editingUserId.value === userStore.profile?.id)

const userRules: FormRules = {
  username: [
    { required: true, message: '请输入用户名', trigger: 'blur' },
    { pattern: /^[a-zA-Z0-9_]{3,32}$/, message: '用户名需为 3-32 位字母、数字或下划线', trigger: 'blur' }
  ],
  realName: [
    { required: true, message: '请输入姓名', trigger: 'blur' },
    { min: 2, max: 50, message: '姓名长度需为 2-50 个字符', trigger: 'blur' }
  ],
  roleId: [{ required: true, message: '请选择角色', trigger: 'change' }],
  email: [{ type: 'email', message: '邮箱格式不正确', trigger: 'blur' }],
  password: [
    {
      validator: (_rule, value, callback) => {
        if (userDialogMode.value === 'edit') return callback()
        const text = String(value ?? '').trim()
        if (text && (text.length < 6 || text.length > 64)) callback(new Error('密码长度需为 6-64 位'))
        else callback()
      },
      trigger: 'blur'
    }
  ]
}

const userDeptSelectProps = { label: 'name', children: 'children' }

/** 打开新增用户对话框。 */
async function openUserCreate() {
  userDialogMode.value = 'create'
  editingUserId.value = null
  userForm.username = ''
  userForm.realName = ''
  userForm.deptId = filters.deptId === '' ? null : filters.deptId
  userForm.roleId = roles.value.find((role) => role.code === 'SALES')?.id
    ?? roles.value.find((role) => role.code === 'OPERATOR')?.id
  userForm.email = ''
  userForm.phone = ''
  userForm.password = ''
  userForm.status = 1
  userDialogVisible.value = true
  await nextTick()
  userFormRef.value?.clearValidate()
}

/** 打开编辑用户对话框并回填当前行数据。 */
async function openUserEdit(row: UserItem) {
  userDialogMode.value = 'edit'
  editingUserId.value = row.id
  userForm.username = row.username
  userForm.realName = row.realName
  userForm.deptId = row.deptId
  userForm.roleId = row.roleId
  userForm.email = row.email ?? ''
  userForm.phone = row.phone ?? ''
  userForm.password = ''
  userForm.status = row.status
  userDialogVisible.value = true
  await nextTick()
  userFormRef.value?.clearValidate()
}

/** 提交新增/编辑用户。 */
async function submitUserForm() {
  if (!userFormRef.value) return
  const valid = await userFormRef.value.validate().catch(() => false)
  if (!valid) return
  userSubmitting.value = true
  try {
    const deptId = typeof userForm.deptId === 'number' ? userForm.deptId : null
    if (userDialogMode.value === 'create') {
      const created = await createUserApi({
        username: userForm.username.trim(),
        password: userForm.password.trim() || undefined,
        realName: userForm.realName.trim(),
        deptId,
        email: userForm.email.trim() || null,
        phone: userForm.phone.trim() || null,
        roleId: userForm.roleId ?? null,
        status: userForm.status
      })
      ElMessage.success(`用户“${created.username}”已创建${userForm.password.trim() ? '' : '，初始密码为 123456'}`)
    } else if (editingUserId.value) {
      const updated = await updateUserApi(editingUserId.value, {
        realName: userForm.realName.trim(),
        deptId,
        email: userForm.email.trim() || null,
        phone: userForm.phone.trim() || null,
        roleId: userForm.roleId ?? null,
        status: userForm.status
      })
      ElMessage.success(`用户“${updated.username}”已更新`)
    }
    userDialogVisible.value = false
    await Promise.all([loadUsers(), loadDepts()])
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    userSubmitting.value = false
  }
}

/** 表格内快速启停账号；失败时回滚开关状态。 */
async function handleToggleUser(row: UserItem) {
  if (!canManageUser.value || updatingUserId.value !== null || row.id === userStore.profile?.id) return
  updatingUserId.value = row.id
  try {
    const updated = await updateUserApi(row.id, {
      realName: row.realName,
      deptId: row.deptId,
      email: row.email,
      phone: row.phone,
      roleId: row.roleId,
      status: row.status
    })
    Object.assign(row, updated)
    ElMessage.success(row.status === 1 ? `账号“${row.username}”已启用` : `账号“${row.username}”已禁用，登录态立即失效`)
  } catch {
    row.status = row.status === 1 ? 0 : 1
  } finally {
    updatingUserId.value = null
  }
}

/** 重置用户密码为 123456。 */
async function handleResetPassword(row: UserItem) {
  try {
    await ElMessageBox.confirm(`确认将用户“${row.username}（${row.realName}）”的密码重置为默认密码 123456 吗？`, '重置密码', {
      confirmButtonText: '确认重置',
      cancelButtonText: '取消',
      type: 'warning'
    })
  } catch {
    return
  }
  try {
    await resetUserPasswordApi(row.id)
    ElMessage.success(`密码已重置为 123456，请通知 ${row.realName} 及时修改`)
  } catch {
    // 错误提示由 Axios 拦截器处理。
  }
}

/** 删除用户。 */
async function handleDeleteUser(row: UserItem) {
  try {
    await ElMessageBox.confirm(`确认删除用户“${row.username}（${row.realName}）”吗？删除后不可恢复。`, '删除用户', {
      confirmButtonText: '确认删除',
      cancelButtonText: '取消',
      type: 'warning'
    })
  } catch {
    return
  }
  try {
    await deleteUserApi(row.id)
    ElMessage.success('用户已删除')
    if (users.value.length === 1 && page.value > 1) page.value -= 1
    await Promise.all([loadUsers(), loadDepts()])
  } catch {
    // 错误提示由 Axios 拦截器处理。
  }
}

// ---------- 个人菜单权限配置 ----------
const permDialogVisible = ref(false)
const permLoading = ref(false)
const permSubmitting = ref(false)
const permUser = ref<UserItem | null>(null)
const permConfig = ref<UserPermissionConfig | null>(null)
const permTree = ref<PermissionNode[]>([])
const permTreeRef = ref<InstanceType<typeof ElTree> | null>(null)

/** 收集权限树全部叶子节点 ID（菜单/按钮页面的实际权限点）。 */
function collectLeafPermissionIds(nodes: PermissionNode[]): number[] {
  const result: number[] = []
  const walk = (list: PermissionNode[]) => {
    list.forEach((node) => {
      if (node.children.length === 0) result.push(node.id)
      else walk(node.children)
    })
  }
  walk(nodes)
  return result
}

const permLeafIds = computed(() => new Set(collectLeafPermissionIds(permTree.value)))

/** 计算角色继承 + 个人覆盖后的有效权限 ID 集合。 */
function effectivePermissionIds(config: UserPermissionConfig): number[] {
  const result = new Set(config.rolePermissionIds)
  config.denyPermissionIds.forEach((id) => result.delete(id))
  config.allowPermissionIds.forEach((id) => result.add(id))
  return Array.from(result)
}

/** 打开个人菜单权限配置对话框。 */
async function openUserPermissions(row: UserItem) {
  permUser.value = row
  permConfig.value = null
  permDialogVisible.value = true
  permLoading.value = true
  try {
    const [tree, config] = await Promise.all([
      permTree.value.length > 0 ? Promise.resolve(permTree.value) : getUserPermissionTreeApi(),
      getUserPermissionsApi(row.id)
    ])
    permTree.value = tree
    permConfig.value = config
    await nextTick()
    initUserPermissionTree()
  } catch {
    permDialogVisible.value = false
  } finally {
    permLoading.value = false
  }
}

/** 对话框打开后按“角色权限 ± 个人覆盖”的叶子节点回显勾选状态。 */
function initUserPermissionTree() {
  const config = permConfig.value
  if (!config || !permTreeRef.value) return
  const checkedLeaves = effectivePermissionIds(config).filter((id) => permLeafIds.value.has(id))
  permTreeRef.value.setCheckedKeys(checkedLeaves)
}

/** 保存个人权限覆盖：与角色权限相比的新增项记 ALLOW，被取消项记 DENY。 */
async function submitUserPermissions() {
  const config = permConfig.value
  const user = permUser.value
  const tree = permTreeRef.value
  if (!config || !user || !tree) return
  const checked = (tree.getCheckedKeys(false) as Array<string | number>).map(Number)
  const halfChecked = (tree.getHalfCheckedKeys() as Array<string | number>).map(Number)
  const effective = new Set([...checked, ...halfChecked])
  const roleIds = new Set(config.rolePermissionIds)
  const allowPermissionIds = [...effective].filter((id) => !roleIds.has(id))
  const denyPermissionIds = config.rolePermissionIds.filter((id) => !effective.has(id))
  permSubmitting.value = true
  try {
    await updateUserPermissionsApi(user.id, { allowPermissionIds, denyPermissionIds })
    ElMessage.success(`用户“${user.realName}”的菜单权限已更新并立即生效`)
    permDialogVisible.value = false
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    permSubmitting.value = false
  }
}

/** 根据角色编码返回标签颜色，内置角色更醒目。 */
function roleTagType(code: string | null): 'danger' | 'warning' | 'success' | 'info' {
  if (code === 'ADMIN' || code === 'BOSS') return 'danger'
  if (code === 'DIRECTOR' || code === 'AUDITOR') return 'warning'
  if (code === 'SALES_SUPERVISOR' || code === 'OPERATOR') return 'success'
  return 'info'
}

onMounted(() => {
  void Promise.allSettled([loadDepts(), loadRoles(), loadUsers()])
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>组织与用户</h2>
        <p>维护树形组织架构与系统账号，分配角色、启停账号与重置密码；禁用账号或停用角色后其登录态立即失效。</p>
      </div>
    </div>

    <div class="users-layout">
      <!-- 左侧组织树 -->
      <aside class="panel dept-panel">
        <div class="panel-head dept-head">
          <h3 class="panel-title"><span class="title-bar"></span>组织架构</h3>
          <el-button v-if="canManageDept" type="primary" plain size="small" @click="openDeptCreate(null)">
            <el-icon><Plus /></el-icon>新增部门
          </el-button>
        </div>

        <button type="button" class="dept-all" :class="{ active: filters.deptId === '' }" @click="selectAllDepts">
          <span class="all-left"><el-icon><Grid /></el-icon>全部组织</span>
          <span class="dept-count">{{ totalDeptUsers }}</span>
        </button>

        <div v-loading="deptLoading" class="dept-tree-wrap">
          <el-tree
            v-if="deptTree.length > 0"
            :key="treeKey"
            class="dept-tree"
            :data="deptTree"
            node-key="id"
            :props="{ label: 'name', children: 'children' }"
            :default-expanded-keys="expandedKeys"
            :expand-on-click-node="false"
            :highlight-current="false"
            @node-click="handleDeptClick"
          >
            <template #default="{ data }">
              <div class="dept-node" :class="{ active: filters.deptId === data.id }">
                <span class="dept-label">
                  <el-icon><OfficeBuilding /></el-icon>
                  <span class="dept-name" :title="data.name">{{ data.name }}</span>
                  <span v-if="data.type && data.type !== 'DEPARTMENT'" class="dept-type-tag">{{ deptTypeLabel(data.type) }}</span>
                  <span class="dept-count">{{ data.totalUserCount }}</span>
                </span>
                <span v-if="canManageDept" class="dept-actions">
                  <el-tooltip content="新增子部门" placement="top">
                    <button type="button" @click.stop="openDeptCreate(data.id)"><el-icon><Plus /></el-icon></button>
                  </el-tooltip>
                  <el-tooltip content="编辑部门" placement="top">
                    <button type="button" @click.stop="openDeptEdit(data)"><el-icon><EditPen /></el-icon></button>
                  </el-tooltip>
                  <el-tooltip content="删除部门" placement="top">
                    <button type="button" class="danger" @click.stop="handleDeptDelete(data)"><el-icon><Delete /></el-icon></button>
                  </el-tooltip>
                </span>
              </div>
            </template>
          </el-tree>
          <div v-else-if="!deptLoading" class="empty-tip">暂无部门，点击右上角新增</div>
        </div>
        <div class="dept-tip">
          <el-icon><InfoFilled /></el-icon>
          <span>点击部门筛选用户，自动包含全部下级部门；悬停节点可维护部门。</span>
        </div>
      </aside>

      <!-- 右侧用户列表 -->
      <section class="panel user-panel">
        <div class="panel-head">
          <h3 class="panel-title"><span class="title-bar"></span>用户列表<span class="panel-sub">（共 {{ total }} 人{{ filters.deptId !== '' ? ' · 已按部门筛选' : '' }}）</span></h3>
          <div class="page-actions">
            <el-button :loading="loading" @click="loadUsers"><el-icon><Refresh /></el-icon>刷新</el-button>
            <el-button v-if="canManageUser" type="primary" @click="openUserCreate"><el-icon><Plus /></el-icon>新建用户</el-button>
          </div>
        </div>

        <div class="filter-bar user-filter">
          <el-input v-model="filters.keyword" class="w-220" placeholder="姓名 / 用户名 / 邮箱" clearable @keyup.enter="handleSearch">
            <template #prefix><el-icon><Search /></el-icon></template>
          </el-input>
          <el-select v-model="filters.roleId" class="w-140" placeholder="所属角色" clearable>
            <el-option v-for="role in roles" :key="role.id" :label="role.name" :value="role.id" />
          </el-select>
          <el-select v-model="filters.status" class="w-120" placeholder="账号状态" clearable>
            <el-option label="启用" :value="1" />
            <el-option label="禁用" :value="0" />
          </el-select>
          <el-button type="primary" @click="handleSearch"><el-icon><Search /></el-icon>查询</el-button>
          <el-button @click="handleReset">重置</el-button>
        </div>

        <el-table v-loading="loading" :data="users" style="width: 100%" empty-text="没有符合条件的用户">
          <el-table-column label="用户" width="170">
            <template #default="{ row }">
              <div class="user-cell">
                <div class="table-avatar">{{ (row.realName || row.username).slice(0, 1) }}</div>
                <div class="user-cell-text">
                  <div class="cell-main">{{ row.realName }}<span v-if="row.id === userStore.profile?.id" class="self-tag">当前账号</span></div>
                  <div class="cell-sub mono">{{ row.username }}</div>
                </div>
              </div>
            </template>
          </el-table-column>
          <el-table-column label="部门" width="102">
            <template #default="{ row }">{{ row.deptName || '未分配' }}</template>
          </el-table-column>
          <el-table-column label="角色" width="108">
            <template #default="{ row }">
              <el-tag :type="roleTagType(row.roleCode)" size="small" effect="light">{{ row.roleName || '—' }}</el-tag>
            </template>
          </el-table-column>
          <el-table-column label="数据范围" width="112">
            <template #default="{ row }">
              <el-tag size="small" effect="plain" :type="userRoleScope(row) === 'ALL' ? 'danger' : userRoleScope(row) === 'SELF' ? 'info' : 'warning'">
                {{ dataScopeLabel(userRoleScope(row)) }}
              </el-tag>
            </template>
          </el-table-column>
          <el-table-column label="联系方式" min-width="146">
            <template #default="{ row }">
              <div class="contact-line">{{ row.email || '未填写邮箱' }}</div>
              <div class="cell-sub">{{ row.phone || '未填写手机' }}</div>
            </template>
          </el-table-column>
          <el-table-column label="状态" width="80">
            <template #default="{ row }">
              <el-switch
                v-model="row.status"
                :active-value="1"
                :inactive-value="0"
                :loading="updatingUserId === row.id"
                :disabled="!canManageUser || row.id === userStore.profile?.id || (updatingUserId !== null && updatingUserId !== row.id)"
                inline-prompt
                active-text="启用"
                inactive-text="禁用"
                style="--el-switch-on-color: #16a34a"
                @change="handleToggleUser(row)"
              />
            </template>
          </el-table-column>
          <el-table-column label="最后登录" width="146">
            <template #default="{ row }">
              <span v-if="row.lastLoginAt">{{ formatDateTime(row.lastLoginAt) }}</span>
              <span v-else class="muted">从未登录</span>
            </template>
          </el-table-column>
          <el-table-column label="操作" width="258">
            <template #default="{ row }">
              <div class="table-actions">
                <el-button v-if="canManageUser" link type="primary" size="small" @click="openUserPermissions(row)">菜单权限</el-button>
                <el-button v-if="canManageUser" link type="primary" size="small" @click="openUserEdit(row)">编辑</el-button>
                <el-button v-if="canManageUser" link type="warning" size="small" @click="handleResetPassword(row)">重置密码</el-button>
                <el-tooltip v-if="canManageUser" :disabled="row.id !== userStore.profile?.id" content="不能删除当前登录账号" placement="top">
                  <span>
                    <el-button link type="danger" size="small" :disabled="row.id === userStore.profile?.id" @click="handleDeleteUser(row)">删除</el-button>
                  </span>
                </el-tooltip>
              </div>
            </template>
          </el-table-column>
        </el-table>

        <div class="pager">
          <el-pagination
            v-model:current-page="page"
            v-model:page-size="pageSize"
            :total="total"
            :page-sizes="[10, 20, 50]"
            layout="total, sizes, prev, pager, next, jumper"
            background
            @current-change="loadUsers"
            @size-change="() => { page = 1; loadUsers() }"
          />
        </div>
      </section>
    </div>

    <!-- 部门新增/编辑对话框 -->
    <el-dialog v-model="deptDialogVisible" :title="deptDialogMode === 'create' ? '新增部门' : '编辑部门'" width="540px" append-to-body :close-on-click-modal="false">
      <el-form ref="deptFormRef" :model="deptForm" :rules="deptRules" label-position="top">
        <el-form-item label="上级部门">
          <el-tree-select
            v-model="deptForm.parentId"
            :data="deptTree"
            :props="deptSelectProps"
            node-key="id"
            check-strictly
            :render-after-expand="false"
            default-expand-all
            clearable
            placeholder="不选择则创建为顶级部门"
            style="width: 100%"
          />
        </el-form-item>
        <div class="form-grid">
          <el-form-item label="部门名称" prop="name">
            <el-input v-model="deptForm.name" maxlength="100" placeholder="请输入部门名称" />
          </el-form-item>
          <el-form-item label="组织类型">
            <el-select v-model="deptForm.type" placeholder="请选择组织类型" style="width: 100%">
              <el-option v-for="item in deptTypeOptions" :key="item.value" :label="`${item.label}（${item.value}）`" :value="item.value" />
            </el-select>
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item label="负责人（选填）">
            <el-input v-model="deptForm.leader" maxlength="50" placeholder="部门负责人姓名" />
          </el-form-item>
          <el-form-item label="排序号">
            <el-input-number v-model="deptForm.sortOrder" :min="0" :max="9999" controls-position="right" style="width: 100%" />
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item label="部门状态">
            <el-radio-group v-model="deptForm.status">
              <el-radio-button :value="1">启用</el-radio-button>
              <el-radio-button :value="0">停用</el-radio-button>
            </el-radio-group>
          </el-form-item>
        </div>
      </el-form>
      <template #footer>
        <el-button @click="deptDialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="deptSubmitting" @click="submitDeptForm">{{ deptDialogMode === 'create' ? '创建部门' : '保存修改' }}</el-button>
      </template>
    </el-dialog>

    <!-- 用户新增/编辑对话框 -->
    <el-dialog v-model="userDialogVisible" :title="userDialogMode === 'create' ? '新建用户' : '编辑用户'" width="620px" append-to-body :close-on-click-modal="false">
      <el-form ref="userFormRef" :model="userForm" :rules="userRules" label-position="top">
        <div v-if="isEditingSelf" class="self-tip">
          <el-icon><InfoFilled /></el-icon>
          <span>正在编辑当前登录账号：不能禁用自己，也不能修改自己的角色，避免误操作导致无法管理系统。</span>
        </div>
        <div class="form-grid">
          <el-form-item label="用户名" prop="username">
            <el-input v-model="userForm.username" :disabled="userDialogMode === 'edit'" maxlength="32" placeholder="3-32 位字母、数字或下划线" />
          </el-form-item>
          <el-form-item label="姓名" prop="realName">
            <el-input v-model="userForm.realName" maxlength="50" placeholder="请输入真实姓名" />
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item label="所属部门">
            <el-tree-select
              v-model="userForm.deptId"
              :data="deptTree"
              :props="userDeptSelectProps"
              node-key="id"
              check-strictly
              :render-after-expand="false"
              default-expand-all
              clearable
              placeholder="选择所属部门（选填）"
              style="width: 100%"
            />
          </el-form-item>
          <el-form-item label="角色" prop="roleId">
            <el-select v-model="userForm.roleId" :disabled="isEditingSelf" placeholder="请选择角色" style="width: 100%">
              <el-option
                v-for="role in roles"
                :key="role.id"
                :label="`${role.name}（${role.code}）`"
                :value="role.id"
                :disabled="role.status === 0 && role.id !== userForm.roleId"
              />
            </el-select>
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item label="邮箱（选填）" prop="email">
            <el-input v-model="userForm.email" maxlength="100" placeholder="name@example.com" />
          </el-form-item>
          <el-form-item label="手机号（选填）">
            <el-input v-model="userForm.phone" maxlength="30" placeholder="联系电话" />
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item v-if="userDialogMode === 'create'" label="初始密码（选填）" prop="password">
            <el-input v-model="userForm.password" type="password" show-password maxlength="64" placeholder="留空则使用默认密码 123456" autocomplete="new-password" />
          </el-form-item>
          <el-form-item label="账号状态">
            <el-radio-group v-model="userForm.status" :disabled="isEditingSelf">
              <el-radio-button :value="1">启用</el-radio-button>
              <el-radio-button :value="0">禁用</el-radio-button>
            </el-radio-group>
          </el-form-item>
        </div>
      </el-form>
      <template #footer>
        <el-button @click="userDialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="userSubmitting" @click="submitUserForm">{{ userDialogMode === 'create' ? '创建用户' : '保存修改' }}</el-button>
      </template>
    </el-dialog>

    <!-- 个人菜单权限配置 -->
    <el-dialog
      v-model="permDialogVisible"
      :title="`菜单权限 · ${permUser?.realName ?? ''}（${permUser?.username ?? ''}）`"
      width="640px"
      append-to-body
      :close-on-click-modal="false"
      @opened="initUserPermissionTree"
    >
      <div v-loading="permLoading" class="perm-banner">
        <div class="perm-role-line">
          <span>所属角色：<el-tag size="small" effect="light">{{ permConfig?.roleName || '—' }}（{{ permConfig?.roleCode || '—' }}）</el-tag></span>
          <span>数据范围：<el-tag size="small" effect="plain" type="warning">{{ dataScopeLabel(permConfig?.roleDataScope) }}</el-tag></span>
        </div>
        <div class="perm-tip">
          默认继承角色权限；勾选/取消即可为当前用户单独追加或移除菜单与按钮权限，保存后立即生效。数据范围由角色与所属部门决定。
        </div>
      </div>
      <div class="perm-tree-wrap">
        <el-tree
          ref="permTreeRef"
          class="perm-tree"
          :data="permTree"
          node-key="id"
          show-checkbox
          default-expand-all
          :props="{ label: 'name', children: 'children' }"
        >
          <template #default="{ data }">
            <span class="perm-node">
              <span class="perm-name">{{ data.name }}</span>
              <el-tag size="small" :type="data.type === 'MENU' ? 'primary' : 'info'" effect="plain">{{ data.type === 'MENU' ? '菜单' : '按钮' }}</el-tag>
              <span class="mono perm-code">{{ data.code }}</span>
            </span>
          </template>
        </el-tree>
      </div>
      <template #footer>
        <el-button @click="permDialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="permSubmitting" :disabled="permLoading" @click="submitUserPermissions">保存菜单权限</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.users-layout {
  display: grid;
  grid-template-columns: 276px minmax(0, 1fr);
  gap: 16px;
  align-items: start;
}

.dept-panel {
  min-width: 0;
}

.dept-head {
  margin-bottom: 10px;
}

.dept-head .el-button {
  padding: 6px 9px;
}

.dept-all {
  width: 100%;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  height: 38px;
  padding: 0 11px;
  margin-bottom: 6px;
  border: 1px solid transparent;
  border-radius: 8px;
  background: transparent;
  color: #475569;
  font-size: 13px;
  font-family: inherit;
  font-weight: 500;
  cursor: pointer;
  transition: all 0.15s;
}

.dept-all:hover {
  background: #f8fafc;
}

.dept-all.active {
  background: #eff6ff;
  color: #1d4ed8;
  border-color: #bfdbfe;
  font-weight: 600;
}

.all-left {
  display: inline-flex;
  align-items: center;
  gap: 8px;
}

.dept-tree-wrap {
  min-height: 150px;
  max-height: 480px;
  overflow-y: auto;
}

.dept-tree {
  background: transparent;
  --el-tree-node-hover-bg-color: transparent;
}

.dept-tree :deep(.el-tree-node__content) {
  height: 38px;
  padding-right: 0;
  margin: 1px 0;
  border-radius: 8px;
}

.dept-tree :deep(.el-tree-node__expand-icon) {
  color: #94a3b8;
  padding: 4px;
}

.dept-node {
  flex: 1;
  min-width: 0;
  height: 34px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 6px;
  padding: 0 7px 0 6px;
  border-radius: 8px;
  color: #475569;
  font-size: 13px;
  transition: background 0.15s;
}

.dept-node:hover {
  background: #f8fafc;
}

.dept-node.active {
  background: #eff6ff;
  color: #1d4ed8;
  font-weight: 600;
}

.dept-label {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
}

.dept-label .el-icon {
  color: #94a3b8;
  font-size: 15px;
  flex-shrink: 0;
}

.dept-node.active .dept-label .el-icon {
  color: #2563eb;
}

.dept-name {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.dept-count {
  flex-shrink: 0;
  min-width: 20px;
  height: 18px;
  line-height: 18px;
  padding: 0 5px;
  text-align: center;
  border-radius: 999px;
  background: #f1f5f9;
  color: #64748b;
  font-size: 11px;
  font-weight: 500;
  font-variant-numeric: tabular-nums;
}

.dept-node.active .dept-count {
  background: #dbeafe;
  color: #1d4ed8;
}

.dept-actions {
  display: none;
  align-items: center;
  gap: 1px;
  flex-shrink: 0;
}

.dept-node:hover .dept-actions {
  display: inline-flex;
}

.dept-actions button {
  width: 22px;
  height: 22px;
  padding: 0;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  border: none;
  border-radius: 6px;
  background: transparent;
  color: #64748b;
  cursor: pointer;
  font-size: 13px;
}

.dept-actions button:hover {
  background: #e2e8f0;
  color: #2563eb;
}

.dept-actions button.danger:hover {
  background: #fee2e2;
  color: #dc2626;
}

.dept-tip {
  display: flex;
  align-items: flex-start;
  gap: 6px;
  margin-top: 12px;
  padding-top: 12px;
  border-top: 1px dashed #e2e8f0;
  font-size: 11.5px;
  line-height: 1.6;
  color: #94a3b8;
}

.dept-tip .el-icon {
  margin-top: 2px;
  flex-shrink: 0;
}

.user-panel {
  min-width: 0;
}

.user-filter {
  margin-bottom: 14px;
}

.user-cell {
  display: flex;
  align-items: center;
  gap: 9px;
}

.user-cell-text {
  min-width: 0;
}

.user-cell-text .cell-main {
  display: flex;
  align-items: center;
  gap: 6px;
  white-space: nowrap;
}

.table-avatar {
  width: 32px;
  height: 32px;
  border-radius: 50%;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
  font-size: 12.5px;
  font-weight: 650;
  color: #2563eb;
  background: #e0edff;
}

.self-tag {
  flex-shrink: 0;
  padding: 1px 5px;
  border-radius: 4px;
  font-size: 10px;
  font-weight: 500;
  color: #2563eb;
  background: #eff6ff;
  vertical-align: 1px;
}

.contact-line {
  color: #475569;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  max-width: 220px;
}

.self-tip {
  display: flex;
  align-items: flex-start;
  gap: 7px;
  padding: 10px 12px;
  margin-bottom: 14px;
  border-radius: 9px;
  background: #fffbeb;
  border: 1px solid #fde68a;
  color: #92400e;
  font-size: 12.5px;
  line-height: 1.6;
}

.self-tip .el-icon {
  margin-top: 2px;
  flex-shrink: 0;
}

.form-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0 16px;
}

.dept-type-tag {
  flex-shrink: 0;
  padding: 1px 5px;
  border-radius: 4px;
  background: #eff6ff;
  color: #2563eb;
  font-size: 10px;
  line-height: 16px;
}

.perm-banner {
  display: flex;
  flex-direction: column;
  gap: 8px;
  padding: 10px 12px;
  margin-bottom: 12px;
  border-radius: 9px;
  background: #f8fafc;
  border: 1px solid #e2e8f0;
}

.perm-role-line {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 14px;
  font-size: 12.5px;
  color: #475569;
}

.perm-tip {
  font-size: 12px;
  line-height: 1.6;
  color: #64748b;
}

.perm-tree-wrap {
  max-height: 420px;
  overflow-y: auto;
  padding: 6px 4px;
  border: 1px solid #e2e8f0;
  border-radius: 9px;
}

.perm-tree {
  background: transparent;
}

.perm-node {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  font-size: 13px;
}

.perm-code {
  color: #94a3b8;
  font-size: 11px;
}

@media (max-width: 1560px) {
  .users-layout {
    grid-template-columns: 1fr;
  }
  .dept-tree-wrap {
    max-height: 280px;
  }
}

@media (max-width: 640px) {
  .form-grid {
    grid-template-columns: 1fr;
  }
}
</style>
