<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref } from 'vue'
import { ElMessage, ElMessageBox, type ElTree, type FormInstance, type FormRules } from 'element-plus'
import {
  createRoleApi,
  deleteRoleApi,
  getPermissionTreeApi,
  getRolesApi,
  updateRoleApi,
  updateRolePermissionsApi
} from '@/api/system'
import { useUserStore } from '@/stores/user'
import type { DataScope, PermissionNode, RoleItem } from '@/types'
import { formatDateTime } from '@/utils/format'

// 角色权限配置：角色 CRUD、权限树分配与数据范围配置；保存后后端立即清除权限缓存，无需用户重新登录即可生效。
const userStore = useUserStore()

const dataScopeOptions: Array<{ value: DataScope; label: string; desc: string }> = [
  { value: 'ALL', label: '全部数据', desc: '老板/管理员：可查看全部部门数据' },
  { value: 'DEPT_AND_CHILDREN', label: '本部门及下级', desc: '总监/销售主管：按所在部门向下覆盖全部子部门' },
  { value: 'DEPT', label: '本部门', desc: '仅所在部门的数据' },
  { value: 'SELF', label: '仅本人', desc: '销售人员：只能查看和维护本人负责的数据' }
]

/** 数据范围中文名称。 */
function dataScopeLabel(scope: DataScope | undefined): string {
  return dataScopeOptions.find((item) => item.value === scope)?.label ?? '仅本人'
}

/** 数据范围标签颜色。 */
function dataScopeTagType(scope: DataScope | undefined): 'danger' | 'warning' | 'success' | 'info' {
  if (scope === 'ALL') return 'danger'
  if (scope === 'DEPT_AND_CHILDREN') return 'warning'
  if (scope === 'DEPT') return 'success'
  return 'info'
}

const roles = ref<RoleItem[]>([])
const permissionTree = ref<PermissionNode[]>([])
const loading = ref(false)

/** 收集权限树全部叶子节点 ID（叶子即实际可分配的菜单/按钮权限点）。 */
function collectLeafIds(nodes: PermissionNode[]): number[] {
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

/** 收集权限树全部节点 ID。 */
function collectAllIds(nodes: PermissionNode[]): number[] {
  const result: number[] = []
  const walk = (list: PermissionNode[]) => {
    list.forEach((node) => {
      result.push(node.id)
      if (node.children.length > 0) walk(node.children)
    })
  }
  walk(nodes)
  return result
}

const leafPermissionIds = computed(() => collectLeafIds(permissionTree.value))
const totalPermissionCount = computed(() => collectAllIds(permissionTree.value).length)

/** 加载角色列表与权限树。 */
async function loadAll() {
  loading.value = true
  try {
    const [roleList, tree] = await Promise.all([getRolesApi(), getPermissionTreeApi()])
    roles.value = roleList
    permissionTree.value = tree
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    loading.value = false
  }
}

async function loadRoles() {
  try {
    roles.value = await getRolesApi()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  }
}

// ---------- 角色新增/编辑 ----------
const roleDialogVisible = ref(false)
const roleDialogMode = ref<'create' | 'edit'>('create')
const editingRoleId = ref<number | null>(null)
const editingRoleCode = ref('')
const roleSubmitting = ref(false)
const roleFormRef = ref<FormInstance>()
const roleForm = reactive<{
  code: string
  name: string
  description: string
  dataScope: DataScope
  status: number
}>({
  code: '',
  name: '',
  description: '',
  dataScope: 'SELF',
  status: 1
})

const roleRules: FormRules = {
  code: [
    { required: true, message: '请输入角色编码', trigger: 'blur' },
    { pattern: /^[A-Z][A-Z0-9_]{1,29}$/, message: '角色编码需为 2-30 位大写字母、数字或下划线，且以字母开头', trigger: 'blur' }
  ],
  name: [
    { required: true, message: '请输入角色名称', trigger: 'blur' },
    { min: 2, max: 50, message: '角色名称长度需为 2-50 个字符', trigger: 'blur' }
  ]
}

const isEditingAdminRole = computed(() => roleDialogMode.value === 'edit' && editingRoleCode.value === 'ADMIN')

/** 打开新增角色对话框。 */
async function openRoleCreate() {
  roleDialogMode.value = 'create'
  editingRoleId.value = null
  editingRoleCode.value = ''
  roleForm.code = ''
  roleForm.name = ''
  roleForm.description = ''
  roleForm.dataScope = 'SELF'
  roleForm.status = 1
  roleDialogVisible.value = true
  await nextTick()
  roleFormRef.value?.clearValidate()
}

/** 角色编码输入时自动转大写并过滤非法字符，减少提交后校验失败。 */
function handleRoleCodeInput(value: string) {
  roleForm.code = value.toUpperCase().replace(/[^A-Z0-9_]/g, '')
}

/** 打开编辑角色对话框。 */
async function openRoleEdit(row: RoleItem) {
  roleDialogMode.value = 'edit'
  editingRoleId.value = row.id
  editingRoleCode.value = row.code
  roleForm.code = row.code
  roleForm.name = row.name
  roleForm.description = row.description ?? ''
  roleForm.dataScope = row.dataScope ?? 'SELF'
  roleForm.status = row.status
  roleDialogVisible.value = true
  await nextTick()
  roleFormRef.value?.clearValidate()
}

/** 提交角色新增/编辑。 */
async function submitRoleForm() {
  if (!roleFormRef.value) return
  const valid = await roleFormRef.value.validate().catch(() => false)
  if (!valid) return
  roleSubmitting.value = true
  try {
    const payload = {
      code: roleDialogMode.value === 'create' ? roleForm.code.trim().toUpperCase() : undefined,
      name: roleForm.name.trim(),
      description: roleForm.description.trim() || null,
      dataScope: isEditingAdminRole.value ? 'ALL' as DataScope : roleForm.dataScope,
      status: isEditingAdminRole.value ? 1 : roleForm.status
    }
    if (roleDialogMode.value === 'create') {
      const created = await createRoleApi(payload)
      ElMessage.success(`角色“${created.name}”已创建，请为其配置权限`)
    } else if (editingRoleId.value) {
      const updated = await updateRoleApi(editingRoleId.value, payload)
      ElMessage.success(`角色“${updated.name}”已更新`)
    }
    roleDialogVisible.value = false
    await loadRoles()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    roleSubmitting.value = false
  }
}

/** 删除角色（已分配用户或超级管理员角色会被后端拒绝）。 */
async function handleRoleDelete(row: RoleItem) {
  try {
    await ElMessageBox.confirm(`确认删除角色“${row.name}（${row.code}）”吗？已分配给用户的角色无法删除。`, '删除角色', {
      confirmButtonText: '确认删除',
      cancelButtonText: '取消',
      type: 'warning'
    })
  } catch {
    return
  }
  try {
    await deleteRoleApi(row.id)
    ElMessage.success('角色已删除')
    await loadRoles()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  }
}

// ---------- 权限树配置 ----------
const permDialogVisible = ref(false)
const permRole = ref<RoleItem | null>(null)
const permSubmitting = ref(false)
const permTreeRef = ref<InstanceType<typeof ElTree> | null>(null)

/** 打开角色权限配置对话框；树渲染完成（@opened）后再回显勾选，避免 ref 尚未挂载。 */
function openPermissions(row: RoleItem) {
  if (row.code === 'ADMIN') return
  permRole.value = row
  permDialogVisible.value = true
}

/** 权限对话框完全打开后，仅勾选叶子权限点；父级菜单由 el-tree 自动计算半选状态。 */
function initPermissionTree() {
  const role = permRole.value
  if (!role || !permTreeRef.value) return
  const leafSet = new Set(leafPermissionIds.value)
  const checkedLeaves = role.permissionIds.filter((id) => leafSet.has(id))
  permTreeRef.value.setCheckedKeys(checkedLeaves)
}

/** 一键全选所有叶子权限点。 */
function checkAllPermissions() {
  permTreeRef.value?.setCheckedKeys(leafPermissionIds.value)
}

/** 一键清空权限勾选。 */
function clearAllPermissions() {
  permTreeRef.value?.setCheckedKeys([])
}

/** 收集全选与半选节点（父级菜单一并保存），提交角色权限配置。 */
async function submitPermissions() {
  const role = permRole.value
  if (!role || !permTreeRef.value) return
  const checked = (permTreeRef.value.getCheckedKeys(false) as Array<string | number>).map(Number)
  const halfChecked = (permTreeRef.value.getHalfCheckedKeys() as Array<string | number>).map(Number)
  const permissionIds = Array.from(new Set([...checked, ...halfChecked]))
  permSubmitting.value = true
  try {
    const updated = await updateRolePermissionsApi(role.id, permissionIds)
    const index = roles.value.findIndex((item) => item.id === role.id)
    if (index >= 0) roles.value[index] = updated
    permDialogVisible.value = false
    ElMessage.success(`角色“${updated.name}”权限已更新并立即生效（共 ${updated.permissionCount} 个权限点）`)
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    permSubmitting.value = false
  }
}

onMounted(() => {
  void loadAll()
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>角色权限配置</h2>
        <p>角色以权限码关联菜单与按钮权限点，并配置数据范围（老板全部、总监/主管本部门及下级、销售仅本人）；保存后立即清除缓存，对应用户无需重新登录即可生效。</p>
      </div>
      <div class="page-actions">
        <el-button :loading="loading" @click="loadAll"><el-icon><Refresh /></el-icon>刷新</el-button>
        <el-button v-if="userStore.can('sys:role:manage')" type="primary" @click="openRoleCreate">
          <el-icon><Plus /></el-icon>新建角色
        </el-button>
      </div>
    </div>

    <div class="panel">
      <div class="panel-head">
        <h3 class="panel-title"><span class="title-bar"></span>角色列表<span class="panel-sub">（共 {{ roles.length }} 个角色 · 权限点 {{ totalPermissionCount }} 个）</span></h3>
        <span class="panel-sub">超级管理员固定拥有全部权限，不可停用、删除或修改权限集合</span>
      </div>

      <el-table v-loading="loading" :data="roles" style="width: 100%" empty-text="暂无角色">
        <el-table-column label="角色" min-width="200">
          <template #default="{ row }">
            <div class="role-cell">
              <div class="role-avatar" :class="{ admin: row.code === 'ADMIN' }">
                <el-icon><component :is="row.code === 'ADMIN' ? 'Medal' : 'UserFilled'" /></el-icon>
              </div>
              <div>
                <div class="cell-main">{{ row.name }}<el-tag v-if="row.code === 'ADMIN'" size="small" type="danger" effect="light" class="builtin-tag">内置</el-tag></div>
                <div class="cell-sub mono">{{ row.code }}</div>
              </div>
            </div>
          </template>
        </el-table-column>
        <el-table-column label="角色描述" min-width="220" show-overflow-tooltip>
          <template #default="{ row }">{{ row.description || '暂无描述' }}</template>
        </el-table-column>
        <el-table-column label="数据范围" width="136" align="center">
          <template #default="{ row }">
            <el-tag :type="dataScopeTagType(row.dataScope)" size="small" effect="light">{{ dataScopeLabel(row.dataScope) }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="用户数" width="90" align="center">
          <template #default="{ row }"><span class="count-num">{{ row.userCount }}</span></template>
        </el-table-column>
        <el-table-column label="权限配置" width="150">
          <template #default="{ row }">
            <div class="perm-count"><strong>{{ row.permissionCount }}</strong> / {{ totalPermissionCount }} 个权限点</div>
            <el-progress
              :percentage="totalPermissionCount > 0 ? Math.round((row.permissionCount / totalPermissionCount) * 100) : 0"
              :stroke-width="5"
              :show-text="false"
              :color="row.code === 'ADMIN' ? '#f59e0b' : '#3b82f6'"
            />
          </template>
        </el-table-column>
        <el-table-column label="状态" width="90">
          <template #default="{ row }">
            <el-tag :type="row.status === 1 ? 'success' : 'info'" size="small" effect="light">{{ row.status === 1 ? '启用' : '停用' }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="创建时间" width="150">
          <template #default="{ row }">{{ formatDateTime(row.createdAt) }}</template>
        </el-table-column>
        <el-table-column label="操作" width="212" fixed="right">
          <template #default="{ row }">
            <div class="table-actions">
              <el-tooltip v-if="userStore.can('sys:role:manage')" :disabled="row.code !== 'ADMIN'" content="超级管理员固定拥有全部权限" placement="top">
                <span>
                  <el-button link type="primary" size="small" :disabled="row.code === 'ADMIN'" @click="openPermissions(row)">配置权限</el-button>
                </span>
              </el-tooltip>
              <el-button v-if="userStore.can('sys:role:manage')" link type="primary" size="small" @click="openRoleEdit(row)">编辑</el-button>
              <el-tooltip v-if="userStore.can('sys:role:manage')" :disabled="row.code !== 'ADMIN'" content="超级管理员角色不可删除" placement="top">
                <span>
                  <el-button link type="danger" size="small" :disabled="row.code === 'ADMIN'" @click="handleRoleDelete(row)">删除</el-button>
                </span>
              </el-tooltip>
            </div>
          </template>
        </el-table-column>
      </el-table>
    </div>

    <!-- 角色新增/编辑 -->
    <el-dialog v-model="roleDialogVisible" :title="roleDialogMode === 'create' ? '新建角色' : '编辑角色'" width="560px" append-to-body :close-on-click-modal="false">
      <el-form ref="roleFormRef" :model="roleForm" :rules="roleRules" label-position="top">
        <div class="form-grid">
          <el-form-item label="角色编码" prop="code">
            <el-input
              v-model="roleForm.code"
              :disabled="roleDialogMode === 'edit'"
              maxlength="30"
              placeholder="如：SALES_MANAGER"
              @input="handleRoleCodeInput"
            />
            <div class="form-hint">仅支持大写字母、数字、下划线，创建后不可修改。</div>
          </el-form-item>
          <el-form-item label="角色名称" prop="name">
            <el-input v-model="roleForm.name" maxlength="50" placeholder="请输入角色名称" />
          </el-form-item>
        </div>
        <el-form-item label="角色描述（选填）">
          <el-input v-model="roleForm.description" type="textarea" :rows="3" maxlength="200" show-word-limit placeholder="说明该角色的职责与权限边界" />
        </el-form-item>
        <el-form-item label="数据范围">
          <el-select v-model="roleForm.dataScope" :disabled="isEditingAdminRole" placeholder="请选择数据范围" style="width: 100%">
            <el-option v-for="item in dataScopeOptions" :key="item.value" :label="`${item.label}（${item.value}）`" :value="item.value">
              <div class="scope-option">
                <span>{{ item.label }}</span>
                <span class="scope-desc">{{ item.desc }}</span>
              </div>
            </el-option>
          </el-select>
          <div class="form-hint">
            实际可见范围 = 数据范围 × 用户所在部门：总监/销售主管挂在对应业务中心或销售组上，即可自动覆盖下级团队；超级管理员固定为全部数据。
          </div>
        </el-form-item>
        <el-form-item label="角色状态">
          <el-radio-group v-model="roleForm.status" :disabled="isEditingAdminRole">
            <el-radio-button :value="1">启用</el-radio-button>
            <el-radio-button :value="0">停用</el-radio-button>
          </el-radio-group>
          <div v-if="isEditingAdminRole" class="form-hint">超级管理员角色固定为启用状态。</div>
          <div v-else class="form-hint">停用后，归属于该角色的所有用户权限立即失效（登录态也会被拒绝）。</div>
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="roleDialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="roleSubmitting" @click="submitRoleForm">{{ roleDialogMode === 'create' ? '创建角色' : '保存修改' }}</el-button>
      </template>
    </el-dialog>

    <!-- 权限树配置 -->
    <el-dialog
      v-model="permDialogVisible"
      :title="`配置权限 · ${permRole?.name ?? ''}`"
      width="620px"
      append-to-body
      :close-on-click-modal="false"
      @opened="initPermissionTree"
    >
      <div class="perm-banner">
        <div class="perm-banner-left">
          <span class="mono perm-role-code">{{ permRole?.code }}</span>
          <span class="perm-role-desc">{{ permRole?.description || '暂无角色描述' }}</span>
        </div>
        <div class="perm-tools">
          <el-button size="small" plain @click="checkAllPermissions">全选</el-button>
          <el-button size="small" plain @click="clearAllPermissions">清空</el-button>
        </div>
      </div>

      <div class="perm-tree-wrap">
        <el-tree
          ref="permTreeRef"
          class="perm-tree"
          :data="permissionTree"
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
      <div class="perm-hint">
        <el-icon><InfoFilled /></el-icon>
        <span>勾选父级菜单会同时选中其全部下级权限点；只勾选部分子权限时，父级菜单会以半选状态自动保存。保存后立即生效。</span>
      </div>
      <template #footer>
        <el-button @click="permDialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="permSubmitting" @click="submitPermissions">保存权限配置</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.scope-option {
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding: 4px 0;
}

.scope-desc {
  font-size: 11px;
  color: #94a3b8;
}

.role-cell {
  display: flex;
  align-items: center;
  gap: 10px;
}

.role-avatar {
  width: 34px;
  height: 34px;
  border-radius: 10px;
  display: flex;
  align-items: center;
  justify-content: center;
  background: #eff6ff;
  color: #2563eb;
  font-size: 17px;
  flex-shrink: 0;
}

.role-avatar.admin {
  background: #fff7ed;
  color: #ea580c;
}

.builtin-tag {
  margin-left: 6px;
  vertical-align: 1px;
}

.count-num {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: 28px;
  height: 24px;
  padding: 0 7px;
  border-radius: 7px;
  background: #f1f5f9;
  color: #334155;
  font-weight: 650;
  font-variant-numeric: tabular-nums;
}

.perm-count {
  font-size: 12px;
  color: #64748b;
  margin-bottom: 5px;
}

.perm-count strong {
  color: #0f172a;
  font-weight: 650;
}

.form-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0 16px;
}

.form-hint {
  margin-top: 4px;
  font-size: 12px;
  line-height: 1.5;
  color: #94a3b8;
}

.perm-banner {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 11px 13px;
  margin-bottom: 12px;
  border-radius: 10px;
  background: #f8fafc;
  border: 1px solid #e8eef6;
}

.perm-banner-left {
  display: flex;
  flex-direction: column;
  gap: 3px;
  min-width: 0;
}

.perm-role-code {
  color: #1d4ed8;
  font-weight: 700;
}

.perm-role-desc {
  font-size: 12px;
  color: #64748b;
  line-height: 1.45;
}

.perm-tools {
  display: flex;
  gap: 4px;
  flex-shrink: 0;
}

.perm-tree-wrap {
  max-height: min(430px, 42vh);
  overflow-y: auto;
  padding: 8px 10px;
  border-radius: 10px;
  border: 1px solid #e6ebf2;
  background: #fcfdff;
}

.perm-tree {
  background: transparent;
}

.perm-tree :deep(.el-tree-node__content) {
  height: 36px;
  border-radius: 7px;
}

.perm-node {
  display: inline-flex;
  align-items: center;
  gap: 7px;
  min-width: 0;
}

.perm-name {
  font-size: 13px;
  color: #1e293b;
}

.perm-code {
  font-size: 11px;
  color: #94a3b8;
}

.perm-hint {
  display: flex;
  align-items: flex-start;
  gap: 6px;
  margin-top: 11px;
  font-size: 12px;
  line-height: 1.55;
  color: #94a3b8;
}

.perm-hint .el-icon {
  margin-top: 2px;
  flex-shrink: 0;
}

@media (max-width: 640px) {
  .form-grid {
    grid-template-columns: 1fr;
  }
}
</style>
