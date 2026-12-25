<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage, ElMessageBox, type FormInstance, type FormRules } from 'element-plus'
import { getCommonUsersApi } from '@/api/common'
import { getCustomerOptionsApi } from '@/api/customers'
import { convertLeadApi, createLeadApi, getLeadsApi, updateLeadApi } from '@/api/leads'
import { useUserStore } from '@/stores/user'
import { useNarrowScreen } from '@/composables/useViewport'
import type { CommonUserOption, CustomerOption, LeadItem, LeadSource, LeadStatus } from '@/types'
import {
  LEAD_SOURCE_LABELS,
  LEAD_SOURCE_OPTIONS,
  LEAD_STATUS_LABELS,
  LEAD_STATUS_OPTIONS,
  LEAD_STATUS_TAG,
  type TagType
} from '@/utils/labels'
import { formatDate, formatDateTime, formatMoney } from '@/utils/format'

// 线索管理：录入/跟进线索、标记无效与转商机；有效线索自动计入归属销售当月绩效的“新增线索数”。
const router = useRouter()
const userStore = useUserStore()
const isNarrow = useNarrowScreen(1440)
const canManage = computed(() => userStore.can('biz:lead:manage'))

const loading = ref(false)
const leads = ref<LeadItem[]>([])
const total = ref(0)
const page = ref(1)
const pageSize = ref(10)
const users = ref<CommonUserOption[]>([])
const customers = ref<CustomerOption[]>([])
const actionLoadingId = ref<number | null>(null)
const filters = reactive<{ keyword: string; status: LeadStatus | ''; source: LeadSource | ''; ownerId: number | '' }>({
  keyword: '',
  status: '',
  source: '',
  ownerId: ''
})

/** 加载线索分页数据。 */
async function loadLeads() {
  loading.value = true
  try {
    const result = await getLeadsApi({
      page: page.value,
      pageSize: pageSize.value,
      keyword: filters.keyword.trim(),
      status: filters.status,
      source: filters.source,
      ownerId: filters.ownerId
    })
    leads.value = result.items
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
  void loadLeads()
}

function handleReset() {
  filters.keyword = ''
  filters.status = ''
  filters.source = ''
  filters.ownerId = ''
  page.value = 1
  void loadLeads()
}

// ---------- 新增 / 编辑线索 ----------
const dialogVisible = ref(false)
const dialogMode = ref<'create' | 'edit'>('create')
const editingId = ref<number | null>(null)
const submitting = ref(false)
const formRef = ref<FormInstance>()
const form = reactive<{
  name: string
  companyName: string
  contactName: string
  contactPhone: string
  source: LeadSource
  estimatedAmount: number | undefined
  ownerId: number | undefined
  remark: string
}>({
  name: '',
  companyName: '',
  contactName: '',
  contactPhone: '',
  source: 'PHONE',
  estimatedAmount: 10000,
  ownerId: undefined,
  remark: ''
})

const rules: FormRules = {
  name: [
    { required: true, message: '请输入线索名称', trigger: 'blur' },
    { min: 2, max: 150, message: '线索名称长度需为 2-150 个字符', trigger: 'blur' }
  ],
  companyName: [
    { required: true, message: '请输入客户/公司名称', trigger: 'blur' },
    { min: 2, max: 150, message: '客户/公司名称长度需为 2-150 个字符', trigger: 'blur' }
  ],
  source: [{ required: true, message: '请选择线索来源', trigger: 'change' }],
  estimatedAmount: [
    {
      validator: (_rule, value, callback) => {
        if (value === undefined || value === null || value === '') callback(new Error('请输入预估金额'))
        else if (Number(value) < 0) callback(new Error('预估金额不能为负数'))
        else callback()
      },
      trigger: 'change'
    }
  ],
  ownerId: [{ required: true, message: '请选择归属销售', trigger: 'change' }],
  contactPhone: [
    {
      validator: (_rule, value, callback) => {
        const text = String(value ?? '').trim()
        if (text && !/^[0-9+\-\s]{5,30}$/.test(text)) callback(new Error('联系电话格式不正确'))
        else callback()
      },
      trigger: 'blur'
    }
  ]
}

async function openCreate() {
  dialogMode.value = 'create'
  editingId.value = null
  form.name = ''
  form.companyName = ''
  form.contactName = ''
  form.contactPhone = ''
  form.source = 'PHONE'
  form.estimatedAmount = 10000
  form.ownerId = userStore.profile?.id
  form.remark = ''
  dialogVisible.value = true
  await nextTick()
  formRef.value?.clearValidate()
  if (users.value.length === 0) void loadOptions()
}

async function openEdit(row: LeadItem) {
  dialogMode.value = 'edit'
  editingId.value = row.id
  form.name = row.name
  form.companyName = row.companyName
  form.contactName = row.contactName ?? ''
  form.contactPhone = row.contactPhone ?? ''
  form.source = row.source
  form.estimatedAmount = Number(row.estimatedAmount)
  form.ownerId = row.ownerId
  form.remark = row.remark ?? ''
  dialogVisible.value = true
  await nextTick()
  formRef.value?.clearValidate()
}

/** 组装线索保存请求（状态不在此处修改，转商机/标记无效走独立动作）。 */
function buildLeadPayload(status?: LeadStatus) {
  return {
    name: form.name.trim(),
    companyName: form.companyName.trim(),
    contactName: form.contactName.trim() || null,
    contactPhone: form.contactPhone.trim() || null,
    source: form.source,
    estimatedAmount: Number(form.estimatedAmount ?? 0),
    ownerId: form.ownerId ?? null,
    status,
    remark: form.remark.trim() || null
  }
}

async function submitForm() {
  if (!formRef.value) return
  const valid = await formRef.value.validate().catch(() => false)
  if (!valid) return
  submitting.value = true
  try {
    if (dialogMode.value === 'create') {
      const created = await createLeadApi(buildLeadPayload())
      ElMessage.success(`线索 ${created.leadNo} 已创建，归属销售：${created.ownerName}`)
    } else if (editingId.value) {
      const updated = await updateLeadApi(editingId.value, buildLeadPayload())
      ElMessage.success(`线索 ${updated.leadNo} 已更新`)
    }
    dialogVisible.value = false
    await loadLeads()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    submitting.value = false
  }
}

/** 将新建/跟进中的线索标记为无效（无效线索不计入绩效）。 */
async function handleInvalid(row: LeadItem) {
  try {
    await ElMessageBox.confirm(`确认将线索 ${row.leadNo}「${row.name}」标记为无效吗？无效线索不再计入绩效，且不可恢复编辑或转商机。`, '标记无效', {
      confirmButtonText: '确认标记无效',
      cancelButtonText: '取消',
      type: 'warning'
    })
  } catch {
    return
  }
  actionLoadingId.value = row.id
  try {
    await updateLeadApi(row.id, {
      name: row.name,
      companyName: row.companyName,
      contactName: row.contactName,
      contactPhone: row.contactPhone,
      source: row.source,
      estimatedAmount: Number(row.estimatedAmount),
      ownerId: row.ownerId,
      status: 'INVALID',
      remark: row.remark
    })
    ElMessage.success(`线索 ${row.leadNo} 已标记为无效`)
    await loadLeads()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    actionLoadingId.value = null
  }
}

// ---------- 线索转商机 ----------
const convertVisible = ref(false)
const convertLead = ref<LeadItem | null>(null)
const convertLoading = ref(false)
const convertFormRef = ref<FormInstance>()
const convertForm = reactive<{
  title: string
  customerId: number | undefined
  estimatedAmount: number | undefined
  expectedCloseDate: string
}>({
  title: '',
  customerId: undefined,
  estimatedAmount: undefined,
  expectedCloseDate: ''
})
const convertRules: FormRules = {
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
  ]
}

async function openConvert(row: LeadItem) {
  convertLead.value = row
  convertForm.title = row.name
  convertForm.customerId = undefined
  convertForm.estimatedAmount = Number(row.estimatedAmount) > 0 ? Number(row.estimatedAmount) : undefined
  convertForm.expectedCloseDate = ''
  convertVisible.value = true
  await nextTick()
  convertFormRef.value?.clearValidate()
  if (customers.value.length === 0) void loadOptions()
}

async function submitConvert() {
  if (!convertLead.value || !convertFormRef.value) return
  const valid = await convertFormRef.value.validate().catch(() => false)
  if (!valid) return
  convertLoading.value = true
  try {
    const opportunity = await convertLeadApi(convertLead.value.id, {
      title: convertForm.title.trim(),
      customerId: convertForm.customerId ?? null,
      estimatedAmount: Number(convertForm.estimatedAmount ?? 0),
      expectedCloseDate: convertForm.expectedCloseDate || null
    })
    ElMessage.success(`线索已转为商机 ${opportunity.oppNo}，初始阶段：需求确认`)
    convertVisible.value = false
    await loadLeads()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    convertLoading.value = false
  }
}

function goOpportunity(row: LeadItem) {
  if (!row.opportunityNo) return
  void router.push({ path: '/opportunities', query: { keyword: row.opportunityNo } })
}

function statusLabel(status: LeadStatus): string {
  return LEAD_STATUS_LABELS[status]
}

function statusTag(status: LeadStatus): TagType {
  return LEAD_STATUS_TAG[status]
}

function sourceLabel(source: LeadSource): string {
  return LEAD_SOURCE_LABELS[source]
}

onMounted(() => {
  void Promise.allSettled([loadLeads(), loadOptions()])
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>线索管理</h2>
        <p>线索按归属销售计入当月绩效“新增线索数”（权重 10%，无效线索不计入）；有效线索可一键转为商机继续跟进。</p>
      </div>
      <div class="page-actions">
        <el-button v-if="canManage" type="primary" @click="openCreate">
          <el-icon><Plus /></el-icon>新建线索
        </el-button>
      </div>
    </div>

    <div class="panel">
      <div class="filter-bar">
        <el-input v-model="filters.keyword" class="search-input" placeholder="线索编号 / 名称 / 客户" clearable @keyup.enter="handleSearch">
          <template #prefix><el-icon><Search /></el-icon></template>
        </el-input>
        <el-select v-model="filters.status" class="w-140" placeholder="线索状态" clearable>
          <el-option v-for="item in LEAD_STATUS_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
        </el-select>
        <el-select v-model="filters.source" class="w-160" placeholder="线索来源" clearable>
          <el-option v-for="item in LEAD_SOURCE_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
        </el-select>
        <el-select v-model="filters.ownerId" class="w-160" placeholder="归属销售" clearable>
          <el-option v-for="user in users" :key="user.id" :label="`${user.realName}（${user.username}）`" :value="user.id" />
        </el-select>
        <el-button type="primary" @click="handleSearch"><el-icon><Search /></el-icon>查询</el-button>
        <el-button @click="handleReset">重置</el-button>
        <div class="grow"></div>
        <span class="muted total-tip">共 {{ total }} 条线索</span>
      </div>
    </div>

    <div class="panel">
      <div class="panel-head">
        <h3 class="panel-title"><span class="title-bar"></span>线索列表<span class="panel-sub">（追踪从线索获取到商机转化的完整来源）</span></h3>
        <span class="panel-sub">单号规则：LS + 日期 + 3 位当日流水号</span>
      </div>

      <el-table v-loading="loading" :data="leads" style="width: 100%" empty-text="没有符合条件的线索">
        <el-table-column label="线索编号" width="148">
          <template #default="{ row }"><span class="mono lead-no">{{ row.leadNo }}</span></template>
        </el-table-column>
        <el-table-column label="线索名称 / 客户" min-width="210">
          <template #default="{ row }">
            <div class="cell-main">{{ row.name }}</div>
            <div class="cell-sub">{{ row.companyName }}<template v-if="row.opportunityNo"> · 已转商机 <span class="mono">{{ row.opportunityNo }}</span></template></div>
          </template>
        </el-table-column>
        <el-table-column v-if="!isNarrow" label="联系人" width="128">
          <template #default="{ row }">
            <div>{{ row.contactName || '—' }}</div>
            <div class="cell-sub">{{ row.contactPhone || '未登记电话' }}</div>
          </template>
        </el-table-column>
        <el-table-column label="线索来源" width="118">
          <template #default="{ row }"><span class="source-text">{{ sourceLabel(row.source) }}</span></template>
        </el-table-column>
        <el-table-column label="预估金额" width="112" align="right">
          <template #default="{ row }"><span class="amount">{{ formatMoney(row.estimatedAmount) }}</span></template>
        </el-table-column>
        <el-table-column prop="ownerName" label="归属销售" width="90" />
        <el-table-column label="状态" width="110">
          <template #default="{ row }">
            <el-tag :type="statusTag(row.status)" size="small" effect="light">{{ statusLabel(row.status) }}</el-tag>
            <div v-if="row.convertedAt" class="cell-sub">{{ formatDate(row.convertedAt) }}</div>
          </template>
        </el-table-column>
        <el-table-column v-if="!isNarrow" label="创建时间" width="150">
          <template #default="{ row }">{{ formatDateTime(row.createdAt) }}</template>
        </el-table-column>
        <el-table-column label="操作" width="190">
          <template #default="{ row }">
            <div class="table-actions">
              <template v-if="row.status === 'NEW' || row.status === 'FOLLOWING'">
                <el-button v-if="canManage" link type="primary" size="small" @click="openEdit(row)">编辑</el-button>
                <el-button v-if="canManage" link type="primary" size="small" :loading="actionLoadingId === row.id" @click="openConvert(row)">转商机</el-button>
                <el-button v-if="canManage" link type="danger" size="small" :disabled="actionLoadingId === row.id" @click="handleInvalid(row)">标记无效</el-button>
              </template>
              <el-button v-else-if="row.status === 'CONVERTED' && row.opportunityNo" link type="primary" size="small" @click="goOpportunity(row)">查看商机</el-button>
              <span v-else class="muted">无效线索，无可用操作</span>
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
          @current-change="loadLeads"
          @size-change="() => { page = 1; loadLeads() }"
        />
      </div>
    </div>

    <!-- 新增 / 编辑线索 -->
    <el-dialog v-model="dialogVisible" :title="dialogMode === 'create' ? '新建线索' : '编辑线索'" width="660px" append-to-body :close-on-click-modal="false">
      <el-form ref="formRef" :model="form" :rules="rules" label-position="top">
        <el-form-item label="线索名称" prop="name">
          <el-input v-model="form.name" maxlength="150" placeholder="例如：华辰科技二期数字化咨询线索" />
        </el-form-item>
        <div class="form-grid">
          <el-form-item label="客户 / 公司名称" prop="companyName">
            <el-input v-model="form.companyName" maxlength="150" placeholder="请输入客户企业名称" />
          </el-form-item>
          <el-form-item label="线索来源" prop="source">
            <el-select v-model="form.source" style="width: 100%">
              <el-option v-for="item in LEAD_SOURCE_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
            </el-select>
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item label="联系人（选填）">
            <el-input v-model="form.contactName" maxlength="50" placeholder="联系人姓名" />
          </el-form-item>
          <el-form-item label="联系电话（选填）" prop="contactPhone">
            <el-input v-model="form.contactPhone" maxlength="30" placeholder="手机号或座机号" />
          </el-form-item>
        </div>
        <div class="form-grid">
          <el-form-item label="预估金额（元）" prop="estimatedAmount">
            <el-input-number v-model="form.estimatedAmount" :min="0" :max="999999999999.99" :precision="2" :controls="false" style="width: 100%" />
          </el-form-item>
          <el-form-item label="归属销售" prop="ownerId">
            <el-select v-model="form.ownerId" placeholder="请选择归属销售" style="width: 100%">
              <el-option v-for="user in users" :key="user.id" :label="`${user.realName}（${user.username}${user.deptName ? ' · ' + user.deptName : ''}）`" :value="user.id" />
            </el-select>
            <div class="form-hint">有效线索数将计入该销售当月绩效。</div>
          </el-form-item>
        </div>
        <el-form-item label="跟进备注（选填）">
          <el-input v-model="form.remark" type="textarea" :rows="3" maxlength="500" show-word-limit placeholder="记录客户痛点、预算、决策链与下一步跟进计划" />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="submitting" @click="submitForm">{{ dialogMode === 'create' ? '创建线索' : '保存修改' }}</el-button>
      </template>
    </el-dialog>

    <!-- 线索转商机 -->
    <el-dialog v-model="convertVisible" title="线索转商机" width="600px" append-to-body :close-on-click-modal="false">
      <template v-if="convertLead">
        <div class="convert-banner">
          <div class="convert-top">
            <span class="mono convert-no">{{ convertLead.leadNo }}</span>
            <el-tag :type="statusTag(convertLead.status)" size="small" effect="light">{{ statusLabel(convertLead.status) }}</el-tag>
          </div>
          <div class="convert-title">{{ convertLead.name }}</div>
          <div class="convert-meta">
            <span>客户：{{ convertLead.companyName }}</span>
            <span>归属销售：{{ convertLead.ownerName }}</span>
            <span>来源：{{ sourceLabel(convertLead.source) }}</span>
          </div>
        </div>
        <el-form ref="convertFormRef" :model="convertForm" :rules="convertRules" label-position="top">
          <el-form-item label="商机标题" prop="title">
            <el-input v-model="convertForm.title" maxlength="150" placeholder="请输入商机标题" />
          </el-form-item>
          <div class="form-grid">
            <el-form-item label="关联客户（选填）">
              <el-select v-model="convertForm.customerId" filterable clearable placeholder="选择已有客户档案" style="width: 100%">
                <el-option v-for="customer in customers" :key="customer.id" :label="`${customer.customerCode} · ${customer.name}`" :value="customer.id" />
              </el-select>
              <div class="form-hint">不选择时沿用线索上的公司名称；选择后商机将关联该客户档案。</div>
            </el-form-item>
            <el-form-item label="预计成交日期（选填）">
              <el-date-picker v-model="convertForm.expectedCloseDate" type="date" value-format="YYYY-MM-DD" placeholder="选择预计成交日期" style="width: 100%" />
            </el-form-item>
          </div>
          <el-form-item label="商机预估金额（元）" prop="estimatedAmount">
            <el-input-number v-model="convertForm.estimatedAmount" :min="0.01" :max="999999999999.99" :precision="2" :controls="false" placeholder="请输入预估金额" style="width: 100%" />
          </el-form-item>
        </el-form>
        <div class="convert-tip">
          <el-icon><InfoFilled /></el-icon>
          <span>转化后线索状态变为“已转商机”，商机归属沿用线索的归属销售；新商机初始阶段为“需求确认”，可继续推进阶段并转订单。</span>
        </div>
      </template>
      <template #footer>
        <el-button @click="convertVisible = false">取消</el-button>
        <el-button type="primary" :loading="convertLoading" @click="submitConvert">确认转商机</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.total-tip {
  font-size: 12.5px;
}

.lead-no {
  color: #1d4ed8;
  font-weight: 700;
}

.source-text {
  color: #475569;
  font-size: 12.5px;
}

.amount {
  font-variant-numeric: tabular-nums;
  font-weight: 600;
  color: #1e293b;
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
  line-height: 1.5;
  color: #94a3b8;
}

.convert-banner {
  padding: 14px 16px;
  margin-bottom: 16px;
  border-radius: 11px;
  background: linear-gradient(135deg, #eff6ff 0%, #f8fafc 100%);
  border: 1px solid #dbeafe;
}

.convert-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 6px;
}

.convert-no {
  color: #1d4ed8;
  font-weight: 700;
}

.convert-title {
  font-size: 15px;
  font-weight: 650;
  color: #0f172a;
  margin-bottom: 6px;
}

.convert-meta {
  display: flex;
  flex-wrap: wrap;
  gap: 6px 16px;
  font-size: 12.5px;
  color: #64748b;
}

.convert-tip {
  display: flex;
  align-items: flex-start;
  gap: 6px;
  margin-top: 4px;
  padding: 9px 11px;
  border-radius: 9px;
  background: #f8fafc;
  border: 1px solid #eef2f7;
  font-size: 12px;
  line-height: 1.6;
  color: #64748b;
}

.convert-tip .el-icon {
  margin-top: 2px;
  flex-shrink: 0;
  color: #2563eb;
}

@media (max-width: 640px) {
  .form-grid {
    grid-template-columns: 1fr;
  }
}
</style>
