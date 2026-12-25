<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage, ElMessageBox, type FormInstance, type FormRules } from 'element-plus'
import { getCommonUsersApi } from '@/api/common'
import { getCustomerOptionsApi } from '@/api/customers'
import {
  changeOpportunityStageApi,
  createOpportunityApi,
  getOpportunitiesApi,
  updateOpportunityApi
} from '@/api/opportunities'
import { useUserStore } from '@/stores/user'
import { useNarrowScreen } from '@/composables/useViewport'
import type { CommonUserOption, CustomerOption, OpportunityItem, OpportunityStage } from '@/types'
import {
  OPPORTUNITY_STAGE_LABELS,
  OPPORTUNITY_STAGE_OPTIONS,
  OPPORTUNITY_STAGE_TAG,
  type TagType
} from '@/utils/labels'
import { formatDate, formatMoney } from '@/utils/format'

// 商机管理：维护商机、推进阶段（需求确认→方案报价→商务谈判→赢单/输单），并支持一键转订单。
const route = useRoute()
const router = useRouter()
const userStore = useUserStore()
const isNarrow = useNarrowScreen(1440)
const canManage = computed(() => userStore.can('biz:opportunity:manage'))
const canCreateOrder = computed(() => userStore.can('biz:order:create'))

const loading = ref(false)
const opportunities = ref<OpportunityItem[]>([])
const total = ref(0)
const page = ref(1)
const pageSize = ref(10)
const users = ref<CommonUserOption[]>([])
const customers = ref<CustomerOption[]>([])
const filters = reactive<{ keyword: string; stage: OpportunityStage | ''; ownerId: number | '' }>({
  keyword: '',
  stage: '',
  ownerId: ''
})

/** 加载商机分页数据。 */
async function loadOpportunities() {
  loading.value = true
  try {
    const result = await getOpportunitiesApi({
      page: page.value,
      pageSize: pageSize.value,
      keyword: filters.keyword.trim(),
      stage: filters.stage,
      ownerId: filters.ownerId
    })
    opportunities.value = result.items
    total.value = result.total
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    loading.value = false
  }
}

async function loadOptions() {
  try {
    const [userList, customerList] = await Promise.all([getCommonUsersApi(), getCustomerOptionsApi()])
    users.value = userList
    customers.value = customerList
  } catch {
    // 下拉加载失败不阻塞列表。
  }
}

function handleSearch() {
  page.value = 1
  void loadOpportunities()
}

function handleReset() {
  filters.keyword = ''
  filters.stage = ''
  filters.ownerId = ''
  page.value = 1
  if (route.query.keyword) {
    void router.replace({ path: '/opportunities' })
  } else {
    void loadOpportunities()
  }
}

// ---------- 新增 / 编辑商机 ----------
const dialogVisible = ref(false)
const dialogMode = ref<'create' | 'edit'>('create')
const editingId = ref<number | null>(null)
const submitting = ref(false)
const formRef = ref<FormInstance>()
const form = reactive<{
  title: string
  customerId: number | undefined
  companyName: string
  contactName: string
  contactPhone: string
  estimatedAmount: number | undefined
  ownerId: number | undefined
  expectedCloseDate: string
  remark: string
}>({
  title: '',
  customerId: undefined,
  companyName: '',
  contactName: '',
  contactPhone: '',
  estimatedAmount: 50000,
  ownerId: undefined,
  expectedCloseDate: '',
  remark: ''
})

const rules: FormRules = {
  title: [
    { required: true, message: '请输入商机标题', trigger: 'blur' },
    { min: 2, max: 150, message: '商机标题长度需为 2-150 个字符', trigger: 'blur' }
  ],
  estimatedAmount: [
    {
      validator: (_rule, value, callback) => {
        if (value === undefined || value === null || value === '') callback(new Error('请输入商机预估金额'))
        else if (Number(value) <= 0) callback(new Error('商机预估金额必须大于 0'))
        else callback()
      },
      trigger: 'change'
    }
  ],
  ownerId: [{ required: true, message: '请选择归属销售', trigger: 'change' }]
}

/** 选择关联客户后自动带出公司名称，避免商机公司名称为空。 */
function handleCustomerChange(value: number | undefined) {
  const customer = customers.value.find((item) => item.id === value)
  if (customer) form.companyName = customer.name
}

async function openCreate() {
  dialogMode.value = 'create'
  editingId.value = null
  form.title = ''
  form.customerId = undefined
  form.companyName = ''
  form.contactName = ''
  form.contactPhone = ''
  form.estimatedAmount = 50000
  form.ownerId = userStore.profile?.id
  form.expectedCloseDate = ''
  form.remark = ''
  dialogVisible.value = true
  await nextTick()
  formRef.value?.clearValidate()
  if (users.value.length === 0 || customers.value.length === 0) void loadOptions()
}

async function openEdit(row: OpportunityItem) {
  dialogMode.value = 'edit'
  editingId.value = row.id
  form.title = row.title
  form.customerId = row.customerId ?? undefined
  form.companyName = row.companyName
  form.contactName = row.contactName ?? ''
  form.contactPhone = row.contactPhone ?? ''
  form.estimatedAmount = Number(row.estimatedAmount)
  form.ownerId = row.ownerId
  form.expectedCloseDate = row.expectedCloseDate ? row.expectedCloseDate.slice(0, 10) : ''
  form.remark = row.remark ?? ''
  dialogVisible.value = true
  await nextTick()
  formRef.value?.clearValidate()
}

async function submitForm() {
  if (!formRef.value) return
  const valid = await formRef.value.validate().catch(() => false)
  if (!valid) return
  submitting.value = true
  try {
    const payload = {
      title: form.title.trim(),
      customerId: form.customerId ?? null,
      companyName: form.companyName.trim() || null,
      contactName: form.contactName.trim() || null,
      contactPhone: form.contactPhone.trim() || null,
      estimatedAmount: Number(form.estimatedAmount ?? 0),
      ownerId: form.ownerId ?? null,
      expectedCloseDate: form.expectedCloseDate || null,
      remark: form.remark.trim() || null
    }
    if (dialogMode.value === 'create') {
      const created = await createOpportunityApi(payload)
      ElMessage.success(`商机 ${created.oppNo} 已创建，初始阶段：需求确认`)
    } else if (editingId.value) {
      const updated = await updateOpportunityApi(editingId.value, payload)
      ElMessage.success(`商机 ${updated.oppNo} 已更新`)
    }
    dialogVisible.value = false
    await loadOpportunities()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    submitting.value = false
  }
}

// ---------- 阶段推进 ----------
const stageVisible = ref(false)
const stageTarget = ref<OpportunityItem | null>(null)
const stageSubmitting = ref(false)
const stageForm = reactive<{ stage: OpportunityStage | ''; remark: string }>({ stage: '', remark: '' })

/** 打开阶段推进对话框，可选目标阶段来自后端 allowedNextStages。 */
async function openStage(row: OpportunityItem) {
  stageTarget.value = row
  stageForm.stage = row.allowedNextStages[0] ?? ''
  stageForm.remark = ''
  stageVisible.value = true
  await nextTick()
}

async function submitStage() {
  const target = stageTarget.value
  if (!target) return
  if (!stageForm.stage) {
    ElMessage.warning('请选择目标阶段')
    return
  }
  stageSubmitting.value = true
  try {
    const updated = await changeOpportunityStageApi(target.id, stageForm.stage, stageForm.remark.trim() || undefined)
    ElMessage.success(`商机 ${updated.oppNo} 阶段已更新为“${stageLabel(updated.stage)}”`)
    stageVisible.value = false
    await loadOpportunities()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    stageSubmitting.value = false
  }
}

/** 跳转到订单管理并自动打开“新建订单”对话框，预填该商机信息。 */
function goCreateOrder(row: OpportunityItem) {
  if (!row.orderId) {
    void router.push({ path: '/orders', query: { opportunityId: String(row.id) } })
  }
}

/** 跳转到订单管理并按关联订单号筛选。 */
function goOrder(row: OpportunityItem) {
  if (!row.orderNo) return
  void router.push({ path: '/orders', query: { keyword: row.orderNo } })
}

function stageLabel(stage: OpportunityStage): string {
  return OPPORTUNITY_STAGE_LABELS[stage]
}

function stageTag(stage: OpportunityStage): TagType {
  return OPPORTUNITY_STAGE_TAG[stage]
}

// 从线索页点击“查看商机”进入时按 query.keyword 筛选商机编号。
watch(
  () => route.query.keyword,
  (value) => {
    filters.keyword = typeof value === 'string' ? value : ''
    filters.stage = ''
    filters.ownerId = ''
    page.value = 1
    void loadOpportunities()
  },
  { immediate: true }
)

onMounted(() => {
  void loadOptions()
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>商机管理</h2>
        <p>商机按归属销售计入当月绩效“新增商机数”（权重 20%）；推进至赢单后可直接转订单，订单完成即计入成交订单数与成交金额。</p>
      </div>
      <div class="page-actions">
        <el-button v-if="canManage" type="primary" @click="openCreate">
          <el-icon><Plus /></el-icon>新建商机
        </el-button>
      </div>
    </div>

    <div class="panel">
      <div class="filter-bar">
        <el-input v-model="filters.keyword" class="search-input" placeholder="商机编号 / 名称 / 客户" clearable @keyup.enter="handleSearch">
          <template #prefix><el-icon><Search /></el-icon></template>
        </el-input>
        <el-select v-model="filters.stage" class="w-140" placeholder="商机阶段" clearable>
          <el-option v-for="item in OPPORTUNITY_STAGE_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
        </el-select>
        <el-select v-model="filters.ownerId" class="w-160" placeholder="归属销售" clearable>
          <el-option v-for="user in users" :key="user.id" :label="`${user.realName}（${user.username}）`" :value="user.id" />
        </el-select>
        <el-button type="primary" @click="handleSearch"><el-icon><Search /></el-icon>查询</el-button>
        <el-button @click="handleReset">重置</el-button>
        <div class="grow"></div>
        <span class="muted total-tip">共 {{ total }} 个商机</span>
      </div>
    </div>

    <div class="panel">
      <div class="panel-head">
        <h3 class="panel-title"><span class="title-bar"></span>商机列表<span class="panel-sub">（阶段流转：需求确认 → 方案报价 → 商务谈判 → 赢单 / 输单）</span></h3>
        <span class="panel-sub">单号规则：OP + 日期 + 3 位当日流水号</span>
      </div>

      <el-table v-loading="loading" :data="opportunities" style="width: 100%" empty-text="没有符合条件的商机">
        <el-table-column label="商机编号" width="148">
          <template #default="{ row }"><span class="mono opp-no">{{ row.oppNo }}</span></template>
        </el-table-column>
        <el-table-column label="商机名称 / 客户" min-width="230">
          <template #default="{ row }">
            <div class="cell-main">{{ row.title }}</div>
            <div class="cell-sub">
              {{ row.companyName }}
              <template v-if="row.leadName"> · 来源线索：{{ row.leadName }}</template>
            </div>
          </template>
        </el-table-column>
        <el-table-column v-if="!isNarrow" label="联系人" width="126">
          <template #default="{ row }">
            <div>{{ row.contactName || '—' }}</div>
            <div class="cell-sub">{{ row.contactPhone || '未登记电话' }}</div>
          </template>
        </el-table-column>
        <el-table-column label="预估金额" width="110" align="right">
          <template #default="{ row }"><span class="amount">{{ formatMoney(row.estimatedAmount) }}</span></template>
        </el-table-column>
        <el-table-column label="阶段" width="96">
          <template #default="{ row }">
            <el-tag :type="stageTag(row.stage)" size="small" effect="light">{{ stageLabel(row.stage) }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column v-if="!isNarrow" prop="ownerName" label="归属销售" width="100" />
        <el-table-column label="预计成交" width="104">
          <template #default="{ row }">{{ formatDate(row.expectedCloseDate) }}</template>
        </el-table-column>
        <el-table-column label="关联订单" width="140">
          <template #default="{ row }">
            <button v-if="row.orderNo" type="button" class="mono order-link" @click="goOrder(row)">{{ row.orderNo }}</button>
            <span v-else-if="row.stage === 'LOST'" class="muted">—</span>
            <span v-else class="muted">未转订单</span>
          </template>
        </el-table-column>
        <el-table-column label="操作" width="214">
          <template #default="{ row }">
            <div class="table-actions">
              <template v-if="canManage">
                <el-button v-if="!row.orderId" link type="primary" size="small" @click="openEdit(row)">编辑</el-button>
                <el-button v-if="!row.orderId && row.allowedNextStages.length > 0" link type="warning" size="small" @click="openStage(row)">更新阶段</el-button>
                <el-button
                  v-if="!row.orderId && row.stage !== 'LOST' && canCreateOrder"
                  link
                  type="success"
                  size="small"
                  @click="goCreateOrder(row)"
                >
                  转订单
                </el-button>
                <span v-if="row.orderId" class="muted linked-tip">已转订单</span>
              </template>
              <span v-else class="muted">仅查看</span>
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
          @current-change="loadOpportunities"
          @size-change="() => { page = 1; loadOpportunities() }"
        />
      </div>
    </div>

    <!-- 新建 / 编辑商机 -->
    <el-dialog v-model="dialogVisible" :title="dialogMode === 'create' ? '新建商机' : '编辑商机'" width="680px" append-to-body :close-on-click-modal="false">
      <el-form ref="formRef" :model="form" :rules="rules" label-position="top">
        <el-form-item label="商机标题" prop="title">
          <el-input v-model="form.title" maxlength="150" placeholder="例如：华辰科技二期数字化咨询项目" />
        </el-form-item>
        <div class="form-grid">
          <el-form-item label="关联客户（选填）">
            <el-select v-model="form.customerId" filterable clearable placeholder="选择已有客户档案" style="width: 100%" @change="handleCustomerChange">
              <el-option v-for="customer in customers" :key="customer.id" :label="`${customer.customerCode} · ${customer.name}`" :value="customer.id" />
            </el-select>
          </el-form-item>
          <el-form-item label="客户 / 公司名称">
            <el-input v-model="form.companyName" maxlength="150" placeholder="选择客户后自动带出，也可手工填写" />
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item label="联系人（选填）">
            <el-input v-model="form.contactName" maxlength="50" placeholder="联系人姓名" />
          </el-form-item>
          <el-form-item label="联系电话（选填）">
            <el-input v-model="form.contactPhone" maxlength="30" placeholder="手机号或座机号" />
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item label="预估金额（元）" prop="estimatedAmount">
            <el-input-number v-model="form.estimatedAmount" :min="0.01" :max="999999999999.99" :precision="2" :controls="false" style="width: 100%" />
          </el-form-item>
          <el-form-item label="归属销售" prop="ownerId">
            <el-select v-model="form.ownerId" placeholder="请选择归属销售" style="width: 100%">
              <el-option v-for="user in users" :key="user.id" :label="`${user.realName}（${user.username}${user.deptName ? ' · ' + user.deptName : ''}）`" :value="user.id" />
            </el-select>
            <div class="form-hint">新增商机数将计入该销售当月绩效（权重 20%）。</div>
          </el-form-item>
        </div>
        <el-form-item label="预计成交日期（选填）">
          <el-date-picker v-model="form.expectedCloseDate" type="date" value-format="YYYY-MM-DD" placeholder="选择预计成交日期" style="width: 100%" />
        </el-form-item>
        <el-form-item label="备注（选填）">
          <el-input v-model="form.remark" type="textarea" :rows="3" maxlength="500" show-word-limit placeholder="记录客户需求、竞争情况与推进策略" />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="submitting" @click="submitForm">{{ dialogMode === 'create' ? '创建商机' : '保存修改' }}</el-button>
      </template>
    </el-dialog>

    <!-- 阶段推进 -->
    <el-dialog v-model="stageVisible" title="更新商机阶段" width="540px" append-to-body :close-on-click-modal="false">
      <template v-if="stageTarget">
        <div class="stage-banner">
          <div class="stage-top">
            <span class="mono stage-no">{{ stageTarget.oppNo }}</span>
            <el-tag :type="stageTag(stageTarget.stage)" size="small" effect="light">当前：{{ stageLabel(stageTarget.stage) }}</el-tag>
          </div>
          <div class="stage-title">{{ stageTarget.title }}</div>
          <div class="stage-meta">{{ stageTarget.companyName }} · 预估金额 {{ formatMoney(stageTarget.estimatedAmount) }} · 归属 {{ stageTarget.ownerName }}</div>
        </div>
        <el-form label-position="top">
          <el-form-item label="目标阶段" required>
            <el-radio-group v-model="stageForm.stage" class="stage-options">
              <el-radio-button v-for="item in stageTarget.allowedNextStages" :key="item" :value="item">
                {{ stageLabel(item) }}
              </el-radio-button>
            </el-radio-group>
            <div class="form-hint">
              阶段只能按规则向前推进或标记输单；输单后可重新激活为“需求确认”。标记为赢单后可在列表点击“转订单”。
            </div>
          </el-form-item>
          <el-form-item label="阶段说明（选填）">
            <el-input v-model="stageForm.remark" type="textarea" :rows="3" maxlength="500" show-word-limit placeholder="例如：已提交方案与报价，等待客户评审" />
          </el-form-item>
        </el-form>
      </template>
      <template #footer>
        <el-button @click="stageVisible = false">取消</el-button>
        <el-button type="primary" :loading="stageSubmitting" @click="submitStage">确认更新阶段</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.total-tip {
  font-size: 12.5px;
}

.opp-no {
  color: #1d4ed8;
  font-weight: 700;
}

.amount {
  font-variant-numeric: tabular-nums;
  font-weight: 600;
  color: #1e293b;
}

.order-link {
  border: none;
  background: transparent;
  padding: 0;
  color: #2563eb;
  font-weight: 600;
  cursor: pointer;
}

.order-link:hover {
  text-decoration: underline;
}

.linked-tip {
  font-size: 12px;
}

.form-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0 16px;
}

.form-hint {
  width: 100%;
  margin-top: 4px;
  font-size: 12px;
  line-height: 1.55;
  color: #94a3b8;
}

.stage-banner {
  padding: 14px 16px;
  margin-bottom: 16px;
  border-radius: 11px;
  background: linear-gradient(135deg, #fff7ed 0%, #f8fafc 100%);
  border: 1px solid #fed7aa;
}

.stage-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 6px;
}

.stage-no {
  color: #1d4ed8;
  font-weight: 700;
}

.stage-title {
  font-size: 15px;
  font-weight: 650;
  color: #0f172a;
  margin-bottom: 5px;
}

.stage-meta {
  font-size: 12.5px;
  color: #64748b;
  line-height: 1.6;
}

.stage-options :deep(.el-radio-button__inner) {
  padding: 9px 16px;
}

@media (max-width: 640px) {
  .form-grid {
    grid-template-columns: 1fr;
  }
}
</style>
