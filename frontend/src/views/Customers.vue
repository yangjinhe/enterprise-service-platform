<script setup lang="ts">
import { nextTick, onMounted, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage, ElMessageBox, type FormInstance, type FormRules } from 'element-plus'
import {
  createCustomerApi,
  deleteCustomerApi,
  getCustomersApi,
  updateCustomerApi
} from '@/api/customers'
import { useUserStore } from '@/stores/user'
import type { CustomerItem, CustomerLevel } from '@/types'
import {
  CUSTOMER_LEVEL_LABELS,
  CUSTOMER_LEVEL_OPTIONS,
  CUSTOMER_LEVEL_TAG,
  type TagType
} from '@/utils/labels'
import { formatDate, formatMoney } from '@/utils/format'

// 客户管理：客户档案 CRUD、授信额度与占用展示、启停切换、历史订单联动跳转。
const router = useRouter()
const userStore = useUserStore()

const loading = ref(false)
const customers = ref<CustomerItem[]>([])
const total = ref(0)
const page = ref(1)
const pageSize = ref(10)
const statusUpdatingId = ref<number | null>(null)
const filters = reactive<{ keyword: string; level: CustomerLevel | ''; status: number | '' }>({
  keyword: '',
  level: '',
  status: ''
})

// ---------- 新增/编辑对话框 ----------
const dialogVisible = ref(false)
const dialogMode = ref<'create' | 'edit'>('create')
const editingId = ref<number | null>(null)
const submitting = ref(false)
const formRef = ref<FormInstance>()
const form = reactive<{
  customerCode: string
  name: string
  level: CustomerLevel
  contactName: string
  contactPhone: string
  creditLimit: number
  status: number
}>({
  customerCode: '',
  name: '',
  level: 'NORMAL',
  contactName: '',
  contactPhone: '',
  creditLimit: 100000,
  status: 1
})

const rules: FormRules = {
  customerCode: [
    {
      validator: (_rule, value, callback) => {
        const text = String(value ?? '').trim()
        if (text && !/^[A-Za-z0-9_-]{2,50}$/.test(text)) callback(new Error('客户编号需为 2-50 位字母、数字、下划线或连字符'))
        else callback()
      },
      trigger: 'blur'
    }
  ],
  name: [
    { required: true, message: '请输入客户名称', trigger: 'blur' },
    { min: 2, max: 150, message: '客户名称长度需为 2-150 个字符', trigger: 'blur' }
  ],
  level: [{ required: true, message: '请选择客户等级', trigger: 'change' }],
  contactPhone: [
    {
      validator: (_rule, value, callback) => {
        const text = String(value ?? '').trim()
        if (text && !/^[0-9+\-\s]{5,30}$/.test(text)) callback(new Error('联系电话格式不正确'))
        else callback()
      },
      trigger: 'blur'
    }
  ],
  creditLimit: [{ required: true, message: '请输入授信额度', trigger: 'change' }]
}

/** 加载客户分页数据。 */
async function loadCustomers() {
  loading.value = true
  try {
    const result = await getCustomersApi({
      page: page.value,
      pageSize: pageSize.value,
      keyword: filters.keyword.trim(),
      level: filters.level,
      status: filters.status
    })
    customers.value = result.items
    total.value = result.total
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    loading.value = false
  }
}

function handleSearch() {
  page.value = 1
  void loadCustomers()
}

function handleReset() {
  filters.keyword = ''
  filters.level = ''
  filters.status = ''
  page.value = 1
  void loadCustomers()
}

/** 打开新增客户对话框。 */
async function openCreate() {
  dialogMode.value = 'create'
  editingId.value = null
  form.customerCode = ''
  form.name = ''
  form.level = 'NORMAL'
  form.contactName = ''
  form.contactPhone = ''
  form.creditLimit = 100000
  form.status = 1
  dialogVisible.value = true
  await nextTick()
  formRef.value?.clearValidate()
}

/** 打开编辑对话框并回填当前行数据。 */
async function openEdit(row: CustomerItem) {
  dialogMode.value = 'edit'
  editingId.value = row.id
  form.customerCode = row.customerCode
  form.name = row.name
  form.level = row.level
  form.contactName = row.contactName ?? ''
  form.contactPhone = row.contactPhone ?? ''
  form.creditLimit = Number(row.creditLimit)
  form.status = row.status
  dialogVisible.value = true
  await nextTick()
  formRef.value?.clearValidate()
}

/** 校验并保存客户。 */
async function submitForm() {
  if (!formRef.value) return
  const valid = await formRef.value.validate().catch(() => false)
  if (!valid) return
  submitting.value = true
  try {
    const payload = {
      customerCode: form.customerCode.trim() || undefined,
      name: form.name.trim(),
      level: form.level,
      contactName: form.contactName.trim() || null,
      contactPhone: form.contactPhone.trim() || null,
      creditLimit: form.creditLimit,
      status: form.status
    }
    if (dialogMode.value === 'create') {
      const created = await createCustomerApi(payload)
      ElMessage.success(`客户“${created.name}”已创建，编号 ${created.customerCode}`)
    } else if (editingId.value) {
      const updated = await updateCustomerApi(editingId.value, payload)
      ElMessage.success(`客户“${updated.name}”已更新`)
    }
    dialogVisible.value = false
    await loadCustomers()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    submitting.value = false
  }
}

/** 表格内快速切换合作状态；失败时回滚开关状态。 */
async function toggleStatus(row: CustomerItem) {
  if (!userStore.can('biz:customer:edit') || statusUpdatingId.value !== null) return
  statusUpdatingId.value = row.id
  try {
    await updateCustomerApi(row.id, {
      name: row.name,
      level: row.level,
      contactName: row.contactName,
      contactPhone: row.contactPhone,
      creditLimit: Number(row.creditLimit),
      status: row.status
    })
    ElMessage.success(row.status === 1 ? '客户已恢复合作' : '客户已停用')
    await loadCustomers()
  } catch {
    // 接口失败说明状态未变更，恢复开关原值。
    row.status = row.status === 1 ? 0 : 1
  } finally {
    statusUpdatingId.value = null
  }
}

/** 删除客户（仅无关联订单的客户可删除）。 */
async function handleDelete(row: CustomerItem) {
  try {
    await ElMessageBox.confirm(`确认删除客户“${row.name}”（${row.customerCode}）吗？删除后不可恢复。`, '删除客户', {
      confirmButtonText: '确认删除',
      cancelButtonText: '取消',
      type: 'warning'
    })
  } catch {
    return
  }
  try {
    await deleteCustomerApi(row.id)
    ElMessage.success('客户已删除')
    if (customers.value.length === 1 && page.value > 1) page.value -= 1
    await loadCustomers()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  }
}

/** 跳转到订单管理并按当前客户筛选。 */
function viewOrders(row: CustomerItem) {
  void router.push({ path: '/orders', query: { customerId: String(row.id) } })
}

/** 授信占用比例（0-100），用于表格内的细进度条。 */
function usagePercent(row: CustomerItem): number {
  const limit = Number(row.creditLimit)
  if (limit <= 0) return 0
  return Math.min(100, Math.round((Number(row.activeOrderAmount) / limit) * 100))
}

function levelLabel(level: CustomerLevel): string {
  return CUSTOMER_LEVEL_LABELS[level]
}

function levelTag(level: CustomerLevel): TagType {
  return CUSTOMER_LEVEL_TAG[level]
}

onMounted(() => {
  void loadCustomers()
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>客户管理</h2>
        <p>统一维护客户档案与授信额度，实时汇总历史订单与额度占用；创建订单时后端将自动校验可用授信。</p>
      </div>
      <div class="page-actions">
        <el-button v-if="userStore.can('biz:customer:create')" type="primary" @click="openCreate">
          <el-icon><Plus /></el-icon>新建客户
        </el-button>
      </div>
    </div>

    <div class="panel">
      <div class="filter-bar">
        <el-input v-model="filters.keyword" class="search-input" placeholder="客户名称 / 编号 / 联系人" clearable @keyup.enter="handleSearch">
          <template #prefix><el-icon><Search /></el-icon></template>
        </el-input>
        <el-select v-model="filters.level" class="w-140" placeholder="客户等级" clearable>
          <el-option v-for="item in CUSTOMER_LEVEL_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
        </el-select>
        <el-select v-model="filters.status" class="w-140" placeholder="合作状态" clearable>
          <el-option label="合作中" :value="1" />
          <el-option label="已停用" :value="0" />
        </el-select>
        <el-button type="primary" @click="handleSearch"><el-icon><Search /></el-icon>查询</el-button>
        <el-button @click="handleReset">重置</el-button>
        <div class="grow"></div>
        <span class="muted total-tip">共 {{ total }} 家客户</span>
      </div>
    </div>

    <div class="panel">
      <div class="panel-head">
        <h3 class="panel-title"><span class="title-bar"></span>客户档案<span class="panel-sub">（授信占用随进行中订单实时变化）</span></h3>
      </div>
      <el-table v-loading="loading" :data="customers" style="width: 100%" empty-text="没有符合条件的客户">
        <el-table-column label="客户编号" width="112">
          <template #default="{ row }"><span class="mono code-text">{{ row.customerCode }}</span></template>
        </el-table-column>
        <el-table-column label="客户名称" min-width="210">
          <template #default="{ row }">
            <div class="cell-main">{{ row.name }}</div>
            <div class="cell-sub">创建于 {{ formatDate(row.createdAt) }}</div>
          </template>
        </el-table-column>
        <el-table-column label="等级" width="104">
          <template #default="{ row }">
            <el-tag :type="levelTag(row.level)" size="small" effect="light">{{ levelLabel(row.level) }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="联系人" width="130">
          <template #default="{ row }">
            <div>{{ row.contactName || '—' }}</div>
            <div class="cell-sub">{{ row.contactPhone || '未登记电话' }}</div>
          </template>
        </el-table-column>
        <el-table-column label="授信额度" min-width="200">
          <template #default="{ row }">
            <div class="credit-top">
              <span class="credit-main">{{ formatMoney(row.creditLimit) }}</span>
              <span class="credit-percent">{{ usagePercent(row) }}% 占用</span>
            </div>
            <el-progress :percentage="usagePercent(row)" :stroke-width="5" :show-text="false" :color="usagePercent(row) > 80 ? '#f59e0b' : '#3b82f6'" />
            <div class="cell-sub">已占用 {{ formatMoney(row.activeOrderAmount) }} · 可用 {{ formatMoney(row.availableCredit) }}</div>
          </template>
        </el-table-column>
        <el-table-column label="历史订单" width="152">
          <template #default="{ row }">
            <div class="order-stat"><strong>{{ row.orderCount }}</strong> 单</div>
            <div class="cell-sub">累计 {{ formatMoney(row.totalOrderAmount) }}</div>
          </template>
        </el-table-column>
        <el-table-column label="合作状态" width="112">
          <template #default="{ row }">
            <el-switch
              v-model="row.status"
              :active-value="1"
              :inactive-value="0"
              :loading="statusUpdatingId === row.id"
              :disabled="!userStore.can('biz:customer:edit') || (statusUpdatingId !== null && statusUpdatingId !== row.id)"
              inline-prompt
              active-text="合作"
              inactive-text="停用"
              style="--el-switch-on-color: #16a34a"
              @change="toggleStatus(row)"
            />
          </template>
        </el-table-column>
        <el-table-column label="操作" width="196" fixed="right">
          <template #default="{ row }">
            <div class="table-actions">
              <el-button v-if="userStore.can('biz:order:view')" link type="primary" size="small" @click="viewOrders(row)">查看订单</el-button>
              <el-button v-if="userStore.can('biz:customer:edit')" link type="primary" size="small" @click="openEdit(row)">编辑</el-button>
              <el-tooltip v-if="userStore.can('biz:customer:delete')" :disabled="row.orderCount === 0" content="该客户存在关联订单，无法删除" placement="top">
                <span>
                  <el-button link type="danger" size="small" :disabled="row.orderCount > 0" @click="handleDelete(row)">删除</el-button>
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
          @current-change="loadCustomers"
          @size-change="() => { page = 1; loadCustomers() }"
        />
      </div>
    </div>

    <el-dialog v-model="dialogVisible" :title="dialogMode === 'create' ? '新建客户' : '编辑客户'" width="620px" append-to-body :close-on-click-modal="false">
      <el-form ref="formRef" :model="form" :rules="rules" label-position="top">
        <div class="form-grid">
          <el-form-item label="客户编号" prop="customerCode">
            <el-input v-model="form.customerCode" :disabled="dialogMode === 'edit'" maxlength="50" placeholder="留空自动生成，如 CUS-009" />
          </el-form-item>
          <el-form-item label="客户等级" prop="level">
            <el-select v-model="form.level" style="width: 100%">
              <el-option v-for="item in CUSTOMER_LEVEL_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
            </el-select>
          </el-form-item>
        </div>
        <el-form-item label="客户名称" prop="name">
          <el-input v-model="form.name" maxlength="150" placeholder="请输入客户企业全称" />
        </el-form-item>
        <div class="form-grid">
          <el-form-item label="联系人">
            <el-input v-model="form.contactName" maxlength="50" placeholder="联系人姓名" />
          </el-form-item>
          <el-form-item label="联系电话" prop="contactPhone">
            <el-input v-model="form.contactPhone" maxlength="30" placeholder="手机号或座机号" />
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item label="授信额度（元）" prop="creditLimit">
            <el-input-number v-model="form.creditLimit" :min="0" :max="999999999999.99" :precision="2" :controls="false" style="width: 100%" />
            <div v-if="dialogMode === 'edit'" class="form-hint">授信额度不可低于当前进行中订单已占用额度。</div>
          </el-form-item>
          <el-form-item label="合作状态">
            <el-radio-group v-model="form.status">
              <el-radio-button :value="1">合作中</el-radio-button>
              <el-radio-button :value="0">已停用</el-radio-button>
            </el-radio-group>
            <div class="form-hint">存在进行中订单的客户不可停用。</div>
          </el-form-item>
        </div>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="submitting" @click="submitForm">{{ dialogMode === 'create' ? '创建客户' : '保存修改' }}</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.total-tip {
  font-size: 12.5px;
}

.code-text {
  color: #475569;
  font-weight: 600;
}

.credit-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  margin-bottom: 5px;
}

.credit-main {
  font-weight: 650;
  color: #1e293b;
  font-variant-numeric: tabular-nums;
}

.credit-percent {
  font-size: 11.5px;
  color: #64748b;
}

.order-stat {
  font-size: 12.5px;
  color: #64748b;
}

.order-stat strong {
  font-size: 15px;
  color: #0f172a;
  font-weight: 700;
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

@media (max-width: 640px) {
  .form-grid {
    grid-template-columns: 1fr;
  }
}
</style>
