<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage, ElMessageBox, type FormInstance, type FormRules } from 'element-plus'
import { getCustomerOptionsApi } from '@/api/customers'
import { getOpportunityApi, getOpportunityOptionsApi } from '@/api/opportunities'
import {
  changeOrderStatusApi,
  createOrderApi,
  createSettlementApi,
  getOrdersApi,
  updateOrderApi
} from '@/api/orders'
import { useUserStore } from '@/stores/user'
import { useNarrowScreen } from '@/composables/useViewport'
import type { CustomerOption, OpportunityItem, OpportunityOption, OrderItem, OrderStatus } from '@/types'
import {
  DOC_STATUS_LABELS,
  DOC_STATUS_TAG,
  ORDER_STATUS_LABELS,
  ORDER_STATUS_OPTIONS,
  ORDER_STATUS_TAG,
  type TagType
} from '@/utils/labels'
import { formatDate, formatMoney } from '@/utils/format'

// 订单管理：按客户与状态筛选订单，支持新建/编辑、状态流转、自动/手动生成结算单。
const route = useRoute()
const router = useRouter()
const userStore = useUserStore()
// 较窄视口（小于 1440px）隐藏次要列，保证金额、状态与操作列完整可见。
const isNarrow = useNarrowScreen(1440)

const loading = ref(false)
const orders = ref<OrderItem[]>([])
const total = ref(0)
const page = ref(1)
const pageSize = ref(10)
const actionLoadingId = ref<number | null>(null)
const customerOptions = ref<CustomerOption[]>([])
const opportunityOptions = ref<OpportunityOption[]>([])
const filters = reactive<{ keyword: string; status: OrderStatus | ''; customerId: number | '' }>({
  keyword: '',
  status: '',
  customerId: ''
})

// ---------- 新增/编辑订单对话框 ----------
const dialogVisible = ref(false)
const dialogMode = ref<'create' | 'edit'>('create')
const editingOrder = ref<OrderItem | null>(null)
const submitting = ref(false)
const formRef = ref<FormInstance>()
const form = reactive<{
  customerId: number | undefined
  title: string
  amount: number | undefined
  deliveryDate: string
  remark: string
  opportunityId: number | undefined
}>({
  customerId: undefined,
  title: '',
  amount: undefined,
  deliveryDate: '',
  remark: '',
  opportunityId: undefined
})

const rules: FormRules = {
  customerId: [{ required: true, message: '请选择客户', trigger: 'change' }],
  title: [
    { required: true, message: '请输入订单标题', trigger: 'blur' },
    { min: 2, max: 200, message: '订单标题长度需为 2-200 个字符', trigger: 'blur' }
  ],
  amount: [
    {
      validator: (_rule, value, callback) => {
        if (value === undefined || value === null || value === '') callback(new Error('请输入订单金额'))
        else if (Number(value) <= 0) callback(new Error('订单金额必须大于 0'))
        else callback()
      },
      trigger: 'change'
    }
  ]
}

// 下拉选项：可关联商机为“未输单且未转订单”；编辑已关联商机的订单时补充当前商机，避免下拉只显示 ID。
const opportunitySelectOptions = computed<OpportunityOption[]>(() => {
  const list = [...opportunityOptions.value]
  const editing = editingOrder.value
  if (editing?.opportunityId && !list.some((item) => item.id === editing.opportunityId)) {
    list.unshift({
      id: editing.opportunityId,
      oppNo: editing.opportunityNo ?? '',
      title: editing.opportunityTitle ?? '',
      companyName: editing.customerName,
      customerId: editing.customerId,
      estimatedAmount: Number(editing.amount),
      stage: 'WON',
      expectedCloseDate: null,
      orderId: editing.id
    })
  }
  return list
})

/** 选择关联商机后，若订单标题/金额/客户尚未填写则用商机信息自动带出，减少重复录入。 */
function handleOpportunityChange(value: number | undefined) {
  const opportunity = opportunitySelectOptions.value.find((item) => item.id === value)
  if (!opportunity) return
  if (!form.title.trim()) form.title = opportunity.title
  if (form.amount === undefined || form.amount === null) form.amount = Number(opportunity.estimatedAmount)
  if (!form.customerId && opportunity.customerId) form.customerId = opportunity.customerId
}

// 当前选中客户的授信信息；编辑订单时若未更换客户，需要把本单已占用的额度加回“可用额度”。
const selectedCustomer = computed(() => customerOptions.value.find((item) => item.id === form.customerId) ?? null)
const availableForOrder = computed(() => {
  const customer = selectedCustomer.value
  if (!customer) return 0
  let available = Number(customer.availableCredit)
  const editing = editingOrder.value
  if (editing && editing.customerId === customer.id && (editing.status === 'PENDING' || editing.status === 'PROCESSING')) {
    available += Number(editing.amount)
  }
  return available
})
const creditExceeded = computed(() => {
  if (!selectedCustomer.value || form.amount === undefined || form.amount === null) return false
  return Number(form.amount) > availableForOrder.value
})

/** 加载订单分页数据。 */
async function loadOrders() {
  loading.value = true
  try {
    const result = await getOrdersApi({
      page: page.value,
      pageSize: pageSize.value,
      keyword: filters.keyword.trim(),
      status: filters.status,
      customerId: filters.customerId
    })
    orders.value = result.items
    total.value = result.total
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    loading.value = false
  }
}

/** 加载客户下拉选项（包含实时授信占用）。 */
async function loadCustomerOptions() {
  try {
    customerOptions.value = await getCustomerOptionsApi()
  } catch {
    customerOptions.value = []
  }
}

/** 加载可关联商机选项（当前用户需有商机查看权限，失败时静默留空）。 */
async function loadOpportunityOptions() {
  if (!userStore.can('biz:opportunity:view')) {
    opportunityOptions.value = []
    return
  }
  try {
    opportunityOptions.value = await getOpportunityOptionsApi()
  } catch {
    opportunityOptions.value = []
  }
}

function handleSearch() {
  page.value = 1
  void loadOrders()
}

/** 重置筛选；若地址栏带有 customerId 则清空 query，由 watch 统一触发加载。 */
function handleReset() {
  const hasQuery = Boolean(route.query.customerId || route.query.keyword || route.query.opportunityId)
  filters.keyword = ''
  filters.status = ''
  filters.customerId = ''
  page.value = 1
  if (hasQuery) {
    void router.replace({ path: '/orders' })
  } else {
    void loadOrders()
  }
}

/** 打开新建订单对话框；传入商机时预填标题、金额、客户与关联商机（商机页“转订单”）。 */
async function openCreate(prefill?: OpportunityItem) {
  dialogMode.value = 'create'
  editingOrder.value = null
  form.customerId = prefill?.customerId ?? undefined
  form.title = prefill?.title ?? ''
  form.amount = prefill ? Number(prefill.estimatedAmount) : undefined
  form.deliveryDate = ''
  form.remark = ''
  form.opportunityId = prefill?.id
  dialogVisible.value = true
  await nextTick()
  formRef.value?.clearValidate()
  void loadCustomerOptions()
  void loadOpportunityOptions()
}

/** 打开编辑订单对话框并回填当前行数据。 */
async function openEdit(row: OrderItem) {
  dialogMode.value = 'edit'
  editingOrder.value = row
  form.customerId = row.customerId
  form.title = row.title
  form.amount = Number(row.amount)
  form.deliveryDate = row.deliveryDate ? row.deliveryDate.slice(0, 10) : ''
  form.remark = row.remark ?? ''
  form.opportunityId = row.opportunityId ?? undefined
  dialogVisible.value = true
  await nextTick()
  formRef.value?.clearValidate()
  void loadCustomerOptions()
  void loadOpportunityOptions()
}

/** 校验并提交订单表单。 */
async function submitForm() {
  if (!formRef.value) return
  const valid = await formRef.value.validate().catch(() => false)
  if (!valid) return
  submitting.value = true
  try {
    const payload = {
      customerId: form.customerId ?? null,
      title: form.title.trim(),
      amount: Number(form.amount ?? 0),
      deliveryDate: form.deliveryDate || null,
      remark: form.remark.trim() || null,
      opportunityId: form.opportunityId ?? null
    }
    if (dialogMode.value === 'create') {
      const created = await createOrderApi(payload)
      ElMessage.success(`订单 ${created.orderNo} 已创建`)
    } else if (editingOrder.value) {
      const updated = await updateOrderApi(editingOrder.value.id, payload)
      ElMessage.success(`订单 ${updated.orderNo} 已更新`)
    }
    dialogVisible.value = false
    await Promise.all([loadOrders(), loadCustomerOptions()])
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    submitting.value = false
  }
}

/** 订单状态流转通用处理：确认后调用接口并按结果提示。 */
async function changeStatus(row: OrderItem, target: OrderStatus, confirmText: string, title: string, remark?: string) {
  try {
    await ElMessageBox.confirm(confirmText, title, {
      confirmButtonText: '确认',
      cancelButtonText: '取消',
      type: target === 'CANCELLED' ? 'warning' : 'info'
    })
  } catch {
    return
  }
  actionLoadingId.value = row.id
  try {
    const updated = await changeOrderStatusApi(row.id, target, remark)
    if (target === 'COMPLETED') {
      ElMessage.success(updated.settlementDocNo
        ? `订单已完成，已自动生成结算单 ${updated.settlementDocNo}`
        : '订单已完成')
    } else if (target === 'PROCESSING') {
      ElMessage.success(`订单 ${updated.orderNo} 已开始处理`)
    } else {
      ElMessage.success(`订单 ${updated.orderNo} 已取消`)
    }
    await Promise.all([loadOrders(), loadCustomerOptions()])
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    actionLoadingId.value = null
  }
}

/** 将待处理订单推进到处理中。 */
function handleStart(row: OrderItem) {
  void changeStatus(row, 'PROCESSING', `确认将订单 ${row.orderNo} 标记为“处理中”吗？`, '开始处理')
}

/** 完成处理中订单；后端会在同一事务内自动生成待审核结算单。 */
function handleComplete(row: OrderItem) {
  void changeStatus(
    row,
    'COMPLETED',
    `完成订单 ${row.orderNo} 后，后端将在同一事务内自动生成一张待审核的结算单（SettlementService）。确认完成吗？`,
    '完成订单'
  )
}

/** 取消待处理/处理中订单，可选填取消原因。 */
async function handleCancel(row: OrderItem) {
  let reason = ''
  try {
    const result = await ElMessageBox.prompt('取消后订单不可恢复，可填写取消原因备查。', `取消订单 ${row.orderNo}`, {
      confirmButtonText: '确认取消订单',
      cancelButtonText: '再想想',
      inputPlaceholder: '取消原因（选填）',
      inputValue: '',
      type: 'warning'
    })
    reason = result.value?.trim() ?? ''
  } catch {
    return
  }
  actionLoadingId.value = row.id
  try {
    await changeOrderStatusApi(row.id, 'CANCELLED', reason || undefined)
    ElMessage.success(`订单 ${row.orderNo} 已取消`)
    await Promise.all([loadOrders(), loadCustomerOptions()])
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    actionLoadingId.value = null
  }
}

/** 为已完成但未生成结算单的订单手动发起结算。 */
async function handleCreateSettlement(row: OrderItem) {
  try {
    await ElMessageBox.confirm(`确认为订单 ${row.orderNo} 发起结算单吗？将生成一条待审核的订单结算单据（SettlementService）。`, '发起结算单', {
      confirmButtonText: '确认发起',
      cancelButtonText: '取消',
      type: 'info'
    })
  } catch {
    return
  }
  actionLoadingId.value = row.id
  try {
    const updated = await createSettlementApi(row.id)
    ElMessage.success(`结算单 ${updated.settlementDocNo ?? ''} 已生成并进入待审核`)
    await loadOrders()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    actionLoadingId.value = null
  }
}

/** 跳转到单据管理并按结算单号定位。 */
function viewSettlement(row: OrderItem) {
  if (!row.settlementDocNo) return
  if (!userStore.can('biz:doc:view')) {
    ElMessage.warning('当前账号没有查看业务单据的权限')
    return
  }
  void router.push({ path: '/documents', query: { docNo: row.settlementDocNo } })
}

function statusLabel(status: OrderStatus): string {
  return ORDER_STATUS_LABELS[status]
}

function statusTag(status: OrderStatus): TagType {
  return ORDER_STATUS_TAG[status]
}

function settlementStatusLabel(status: OrderItem['settlementDocStatus']): string {
  return status ? DOC_STATUS_LABELS[status] : ''
}

function settlementStatusTag(status: OrderItem['settlementDocStatus']): TagType {
  return status ? DOC_STATUS_TAG[status] : 'info'
}

// 路由 query 联动：客户页“查看订单”带 customerId，商机页“查看订单”带 keyword（订单号），进入时重置其它筛选并按条件加载。
watch(
  () => [route.query.customerId, route.query.keyword] as const,
  ([customerId, keyword]) => {
    filters.keyword = typeof keyword === 'string' ? keyword : ''
    filters.status = ''
    if (typeof customerId === 'string' && customerId) {
      const parsed = Number(customerId)
      filters.customerId = Number.isNaN(parsed) ? '' : parsed
    } else {
      filters.customerId = ''
    }
    page.value = 1
    void loadOrders()
  },
  { immediate: true }
)

// 商机页“转订单”带 opportunityId 进入时，拉取商机并自动打开新建订单对话框完成预填。
watch(
  () => route.query.opportunityId,
  async (value) => {
    if (typeof value !== 'string' || !value) return
    const opportunityId = Number(value)
    if (Number.isNaN(opportunityId) || !userStore.can('biz:order:create')) return
    try {
      const opportunity = await getOpportunityApi(opportunityId)
      await Promise.all([loadCustomerOptions(), loadOpportunityOptions()])
      await openCreate(opportunity)
    } catch {
      // 商机不存在或无查看权限时，错误提示由 Axios 拦截器统一弹出。
    }
  },
  { immediate: true }
)

onMounted(() => {
  void loadCustomerOptions()
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>订单管理</h2>
        <p>创建订单时实时校验客户授信额度；订单完成时在同一事务内自动生成待审核结算单，也可对已完成订单手动发起结算。</p>
      </div>
      <div class="page-actions">
        <el-button v-if="userStore.can('biz:order:create')" type="primary" @click="openCreate()">
          <el-icon><Plus /></el-icon>新建订单
        </el-button>
      </div>
    </div>

    <div class="panel">
      <div class="filter-bar">
        <el-input v-model="filters.keyword" class="search-input" placeholder="订单号 / 标题 / 客户名称" clearable @keyup.enter="handleSearch">
          <template #prefix><el-icon><Search /></el-icon></template>
        </el-input>
        <el-select v-model="filters.status" class="w-140" placeholder="订单状态" clearable>
          <el-option v-for="item in ORDER_STATUS_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
        </el-select>
        <el-select v-model="filters.customerId" class="w-220" placeholder="所属客户" filterable clearable>
          <el-option
            v-for="customer in customerOptions"
            :key="customer.id"
            :label="`${customer.customerCode} · ${customer.name}`"
            :value="customer.id"
          />
        </el-select>
        <el-button type="primary" @click="handleSearch"><el-icon><Search /></el-icon>查询</el-button>
        <el-button @click="handleReset">重置</el-button>
        <div class="grow"></div>
        <span class="muted total-tip">共 {{ total }} 笔订单</span>
      </div>
    </div>

    <div class="panel">
      <div class="panel-head">
        <h3 class="panel-title"><span class="title-bar"></span>订单列表<span class="panel-sub">（单笔订单完成后自动联动结算单）</span></h3>
        <span class="panel-sub">单号规则：SO + 日期 + 3 位当日流水号</span>
      </div>

      <el-table v-loading="loading" :data="orders" style="width: 100%" empty-text="没有符合条件的订单">
        <el-table-column label="订单号" width="146">
          <template #default="{ row }"><span class="mono order-no">{{ row.orderNo }}</span></template>
        </el-table-column>
        <el-table-column label="客户" min-width="160">
          <template #default="{ row }">
            <div class="cell-main">{{ row.customerName }}</div>
            <div class="cell-sub mono">{{ row.customerCode }}</div>
          </template>
        </el-table-column>
        <el-table-column label="订单标题" min-width="170" show-overflow-tooltip>
          <template #default="{ row }">
            <div class="cell-main">{{ row.title }}</div>
            <div v-if="row.opportunityNo" class="cell-sub opp-sub">关联商机：<span class="mono">{{ row.opportunityNo }}</span></div>
            <div v-else-if="row.remark" class="cell-sub">{{ row.remark }}</div>
          </template>
        </el-table-column>
        <el-table-column label="订单金额" width="114" align="right">
          <template #default="{ row }"><span class="amount">{{ formatMoney(row.amount) }}</span></template>
        </el-table-column>
        <el-table-column label="状态" width="86">
          <template #default="{ row }">
            <el-tag :type="statusTag(row.status)" size="small" effect="light">{{ statusLabel(row.status) }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column v-if="!isNarrow" prop="ownerName" label="负责人" width="94" />
        <el-table-column v-if="!isNarrow" label="交付日期" width="104">
          <template #default="{ row }">{{ formatDate(row.deliveryDate) }}</template>
        </el-table-column>
        <el-table-column label="关联结算单" width="164">
          <template #default="{ row }">
            <template v-if="row.settlementDocNo">
              <button type="button" class="mono settlement-link" @click="viewSettlement(row)">{{ row.settlementDocNo }}</button>
              <div class="settlement-tag">
                <el-tag :type="settlementStatusTag(row.settlementDocStatus)" size="small" effect="plain">{{ settlementStatusLabel(row.settlementDocStatus) }}</el-tag>
              </div>
            </template>
            <span v-else-if="row.status === 'COMPLETED'" class="text-warning settle-pending">已完成 · 待发起结算</span>
            <span v-else class="muted">—</span>
          </template>
        </el-table-column>
        <el-table-column label="操作" width="200">
          <template #default="{ row }">
            <div class="table-actions">
              <el-button
                v-if="(row.status === 'PENDING' || row.status === 'PROCESSING') && userStore.can('biz:order:edit')"
                link
                type="primary"
                size="small"
                :disabled="actionLoadingId === row.id"
                @click="openEdit(row)"
              >
                编辑
              </el-button>
              <el-button
                v-if="row.status === 'PENDING' && userStore.can('biz:order:status')"
                link
                type="primary"
                size="small"
                :loading="actionLoadingId === row.id"
                @click="handleStart(row)"
              >
                开始处理
              </el-button>
              <el-button
                v-if="row.status === 'PROCESSING' && userStore.can('biz:order:status')"
                link
                type="success"
                size="small"
                :loading="actionLoadingId === row.id"
                @click="handleComplete(row)"
              >
                完成订单
              </el-button>
              <el-button
                v-if="row.status === 'COMPLETED' && !row.settlementDocNo && userStore.can('biz:order:settlement')"
                link
                type="warning"
                size="small"
                :loading="actionLoadingId === row.id"
                @click="handleCreateSettlement(row)"
              >
                发起结算单
              </el-button>
              <el-button
                v-if="(row.status === 'PENDING' || row.status === 'PROCESSING') && userStore.can('biz:order:status')"
                link
                type="danger"
                size="small"
                :disabled="actionLoadingId === row.id"
                @click="handleCancel(row)"
              >
                取消订单
              </el-button>
              <span v-if="row.status === 'CANCELLED'" class="muted">已取消，无可用操作</span>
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
          @current-change="loadOrders"
          @size-change="() => { page = 1; loadOrders() }"
        />
      </div>
    </div>

    <!-- 新建 / 编辑订单对话框 -->
    <el-dialog v-model="dialogVisible" :title="dialogMode === 'create' ? '新建订单' : '编辑订单'" width="620px" append-to-body :close-on-click-modal="false">
      <el-form ref="formRef" :model="form" :rules="rules" label-position="top">
        <el-form-item label="所属客户" prop="customerId">
          <el-select v-model="form.customerId" filterable placeholder="请选择客户" style="width: 100%">
            <el-option
              v-for="customer in customerOptions"
              :key="customer.id"
              :label="`${customer.customerCode} · ${customer.name}${customer.status === 0 ? '（已停用）' : ''}`"
              :value="customer.id"
              :disabled="customer.status !== 1 && customer.id !== form.customerId"
            />
          </el-select>
          <div v-if="selectedCustomer" class="credit-box">
            <div class="credit-line">
              <span>授信额度 <b>{{ formatMoney(selectedCustomer.creditLimit) }}</b></span>
              <span>已占用 <b>{{ formatMoney(selectedCustomer.activeOrderAmount) }}</b></span>
              <span>本单可用 <b class="text-primary">{{ formatMoney(availableForOrder) }}</b></span>
            </div>
            <div v-if="selectedCustomer.status !== 1" class="credit-warn">该客户当前为已停用状态，仅可保留原客户，不能将其他订单变更到此客户。</div>
            <div v-else-if="creditExceeded" class="credit-warn">
              订单金额 {{ formatMoney(form.amount) }} 超出本单可用授信额度 {{ formatMoney(availableForOrder) }}，提交时会被后端拒绝。
            </div>
          </div>
        </el-form-item>

        <el-form-item label="关联商机（选填）">
          <el-select
            v-model="form.opportunityId"
            filterable
            clearable
            :disabled="Boolean(editingOrder?.opportunityId)"
            :placeholder="editingOrder?.opportunityId ? '订单已关联商机，不可更换' : '选择未输单且尚未转订单的商机'"
            style="width: 100%"
            @change="handleOpportunityChange"
          >
            <el-option
              v-for="opportunity in opportunitySelectOptions"
              :key="opportunity.id"
              :label="`${opportunity.oppNo} · ${opportunity.title} · ${opportunity.companyName}`"
              :value="opportunity.id"
            />
          </el-select>
          <div class="form-hint">选填。关联后保存订单时，商机会自动标记为“赢单”并回写订单号，订单负责人同步为商机归属销售；订单完成后的成交指标自动计入其绩效。</div>
        </el-form-item>

        <el-form-item label="订单标题" prop="title">
          <el-input v-model="form.title" maxlength="200" show-word-limit placeholder="请输入订单标题" />
        </el-form-item>

        <div class="form-grid">
          <el-form-item label="订单金额（元）" prop="amount">
            <el-input-number v-model="form.amount" :min="0.01" :max="999999999999.99" :precision="2" :controls="false" placeholder="请输入订单金额" style="width: 100%" />
          </el-form-item>
          <el-form-item label="交付日期（选填）">
            <el-date-picker v-model="form.deliveryDate" type="date" value-format="YYYY-MM-DD" placeholder="选择预计交付日期" style="width: 100%" />
          </el-form-item>
        </div>

        <el-form-item label="备注（选填）">
          <el-input v-model="form.remark" type="textarea" :rows="3" maxlength="500" show-word-limit placeholder="补充订单背景、交付范围或特殊约定" />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="submitting" @click="submitForm">{{ dialogMode === 'create' ? '创建订单' : '保存修改' }}</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.total-tip {
  font-size: 12.5px;
}

.order-no {
  color: #1d4ed8;
  font-weight: 700;
}

.amount {
  font-variant-numeric: tabular-nums;
  font-weight: 650;
  color: #0f172a;
}

.opp-sub {
  color: #2563eb;
}

.settlement-link {
  border: none;
  background: transparent;
  padding: 0;
  color: #2563eb;
  font-weight: 600;
  cursor: pointer;
  line-height: 1.4;
}

.settlement-link:hover {
  text-decoration: underline;
}

.settlement-tag {
  margin-top: 3px;
}

.settle-pending {
  font-size: 12px;
  font-weight: 500;
}

.credit-box {
  margin-top: 8px;
  padding: 9px 12px;
  border-radius: 9px;
  background: #f8fafc;
  border: 1px solid #e8eef6;
  width: 100%;
}

.credit-line {
  display: flex;
  flex-wrap: wrap;
  gap: 6px 16px;
  font-size: 12px;
  color: #64748b;
  line-height: 1.5;
}

.credit-line b {
  color: #334155;
  font-weight: 600;
}

.credit-warn {
  margin-top: 6px;
  font-size: 12px;
  line-height: 1.5;
  color: #d97706;
}

.form-hint {
  width: 100%;
  margin-top: 4px;
  font-size: 12px;
  line-height: 1.55;
  color: #94a3b8;
}

.form-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0 16px;
}

@media (max-width: 640px) {
  .form-grid {
    grid-template-columns: 1fr;
  }
}
</style>
