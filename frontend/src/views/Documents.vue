<script setup lang="ts">
import { computed, nextTick, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { ElMessage, ElMessageBox, type FormInstance, type FormRules } from 'element-plus'
import {
  completeDocumentApi,
  createDocumentApi,
  deleteDocumentApi,
  exportDocumentsApi,
  getDocumentApi,
  getDocumentsApi,
  submitDocumentApi,
  updateDocumentApi
} from '@/api/documents'
import { getOrdersApi } from '@/api/orders'
import { useUserStore } from '@/stores/user'
import { useNarrowScreen } from '@/composables/useViewport'
import type { BusinessType, DocumentItem, DocumentStatus, OrderItem } from '@/types'
import {
  BUSINESS_TYPE_LABELS,
  BUSINESS_TYPE_OPTIONS,
  DEFAULT_REQUEST_SERVICE,
  DOC_STATUS_LABELS,
  DOC_STATUS_OPTIONS,
  DOC_STATUS_TAG,
  type TagType
} from '@/utils/labels'
import { formatDateTime, formatMoney, prettyJson } from '@/utils/format'
import DocumentDetailDrawer from '@/components/DocumentDetailDrawer.vue'
import AuditDialog from '@/components/AuditDialog.vue'

// 业务单据管理：完整列表筛选、新建/编辑草稿、提交、审核、办结、删除与 CSV 导出。
const route = useRoute()
const userStore = useUserStore()
// 较窄视口隐藏请求服务列（详情抽屉仍可完整查看），避免操作列被横向滚动挤出首屏。
const isNarrow = useNarrowScreen(1440)

const loading = ref(false)
const exporting = ref(false)
const documents = ref<DocumentItem[]>([])
const total = ref(0)
const page = ref(1)
const pageSize = ref(10)
const filters = reactive<{ docNo: string; businessType: BusinessType | ''; status: DocumentStatus | '' }>({
  docNo: '',
  businessType: '',
  status: ''
})

const detailVisible = ref(false)
const detailId = ref<number | null>(null)
const auditVisible = ref(false)
const auditTarget = ref<DocumentItem | null>(null)

// ---------- 新建 / 编辑表单 ----------
const dialogVisible = ref(false)
const dialogMode = ref<'create' | 'edit'>('create')
const editingId = ref<number | null>(null)
const dialogLoading = ref(false)
const submitting = ref(false)
const formRef = ref<FormInstance>()
const orderOptions = ref<OrderItem[]>([])
const form = reactive<{
  businessType: BusinessType
  title: string
  requestService: string
  amount: number | undefined
  refOrderId: number | undefined
  payloadText: string
}>({
  businessType: 'PURCHASE',
  title: '',
  requestService: 'PurchaseService',
  amount: undefined,
  refOrderId: undefined,
  payloadText: ''
})

const rules: FormRules = {
  businessType: [{ required: true, message: '请选择业务类型', trigger: 'change' }],
  title: [
    { required: true, message: '请输入单据标题', trigger: 'blur' },
    { min: 2, max: 200, message: '标题长度需为 2-200 个字符', trigger: 'blur' }
  ]
}

const dialogTitle = computed(() => (dialogMode.value === 'create' ? '新建业务单据' : '编辑业务单据'))
const canViewOrder = computed(() => userStore.can('biz:order:view'))

/** 按当前筛选条件分页加载单据。 */
async function loadDocuments() {
  loading.value = true
  try {
    const result = await getDocumentsApi({
      page: page.value,
      pageSize: pageSize.value,
      docNo: filters.docNo.trim(),
      businessType: filters.businessType,
      status: filters.status
    })
    documents.value = result.items
    total.value = result.total
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    loading.value = false
  }
}

function handleSearch() {
  page.value = 1
  void loadDocuments()
}

function handleReset() {
  filters.docNo = ''
  filters.businessType = ''
  filters.status = ''
  page.value = 1
  void loadDocuments()
}

/** 导出当前筛选结果为 CSV 文件。 */
async function handleExport() {
  exporting.value = true
  try {
    await exportDocumentsApi({ docNo: filters.docNo.trim(), businessType: filters.businessType, status: filters.status })
    ElMessage.success('导出完成，文件已开始下载')
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    exporting.value = false
  }
}

/** 加载可选关联订单（仅在当前用户有订单查看权限时请求，避免无权限报错）。 */
async function loadOrderOptions() {
  if (!canViewOrder.value) {
    orderOptions.value = []
    return
  }
  try {
    const result = await getOrdersApi({ page: 1, pageSize: 100 })
    orderOptions.value = result.items
  } catch {
    orderOptions.value = []
  }
}

/** 打开新建对话框并重置表单。 */
async function openCreate() {
  dialogMode.value = 'create'
  editingId.value = null
  form.businessType = 'PURCHASE'
  form.title = ''
  form.requestService = DEFAULT_REQUEST_SERVICE.PURCHASE
  form.amount = undefined
  form.refOrderId = undefined
  form.payloadText = ''
  dialogVisible.value = true
  await nextTick()
  formRef.value?.clearValidate()
  void loadOrderOptions()
}

/** 打开编辑对话框并拉取单据完整详情（含 JSON 载荷）。 */
async function openEdit(row: DocumentItem) {
  dialogMode.value = 'edit'
  editingId.value = row.id
  dialogVisible.value = true
  dialogLoading.value = true
  void loadOrderOptions()
  try {
    const detail = await getDocumentApi(row.id)
    form.businessType = detail.businessType
    form.title = detail.title
    form.requestService = detail.requestService
    form.amount = detail.amount ?? undefined
    form.refOrderId = detail.refOrderId ?? undefined
    const pretty = detail.payloadJson ? prettyJson(detail.payloadJson) : ''
    form.payloadText = pretty === '{}' ? '' : pretty
    await nextTick()
    formRef.value?.clearValidate()
  } catch {
    dialogVisible.value = false
  } finally {
    dialogLoading.value = false
  }
}

/** 业务类型改变时自动匹配默认下游请求服务。 */
function handleBusinessTypeChange(value: BusinessType) {
  form.requestService = DEFAULT_REQUEST_SERVICE[value]
}

/** 校验 JSON 载荷并返回待提交文本；非法 JSON 时给出提示并返回 null。 */
function buildPayloadText(): string | null {
  const text = form.payloadText.trim()
  if (!text) return '{}'
  try {
    const parsed = JSON.parse(text)
    if (parsed === null || (typeof parsed !== 'object')) {
      ElMessage.warning('JSON 载荷必须为对象或数组')
      return null
    }
    return JSON.stringify(parsed)
  } catch {
    ElMessage.warning('JSON 载荷格式不合法，请检查括号、引号与逗号')
    return null
  }
}

/** 提交新建或编辑表单。 */
async function submitForm() {
  if (!formRef.value) return
  const valid = await formRef.value.validate().catch(() => false)
  if (!valid) return
  const payloadJson = buildPayloadText()
  if (payloadJson === null) return
  submitting.value = true
  try {
    const payload = {
      businessType: form.businessType,
      title: form.title.trim(),
      requestService: form.requestService,
      amount: form.amount ?? null,
      refOrderId: form.refOrderId ?? null,
      payloadJson
    }
    if (dialogMode.value === 'create') {
      const created = await createDocumentApi(payload)
      ElMessage.success(`单据 ${created.docNo} 已保存为草稿`)
    } else if (editingId.value) {
      const updated = await updateDocumentApi(editingId.value, payload)
      ElMessage.success(`单据 ${updated.docNo} 已更新`)
    }
    dialogVisible.value = false
    await loadDocuments()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    submitting.value = false
  }
}

/** 提交草稿/已驳回单据进入待审核。 */
async function handleSubmit(row: DocumentItem) {
  try {
    await ElMessageBox.confirm(`确认提交单据 ${row.docNo} 进入审核流程吗？提交后不可直接修改。`, '提交审核', {
      confirmButtonText: '确认提交',
      cancelButtonText: '取消',
      type: 'info'
    })
  } catch {
    return
  }
  try {
    await submitDocumentApi(row.id)
    ElMessage.success(`单据 ${row.docNo} 已提交审核`)
    await loadDocuments()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  }
}

/** 确认办结处理中单据，可填写办结说明。 */
async function handleComplete(row: DocumentItem) {
  let comment = ''
  try {
    const result = await ElMessageBox.prompt('确认办结该单据？可选填办结说明。', `办结单据 ${row.docNo}`, {
      confirmButtonText: '确认办结',
      cancelButtonText: '取消',
      inputPlaceholder: '例如：业务已办理完成，资料已归档',
      inputValue: ''
    })
    comment = result.value?.trim() ?? ''
  } catch {
    return
  }
  try {
    await completeDocumentApi(row.id, comment || undefined)
    ElMessage.success(`单据 ${row.docNo} 已办结`)
    await loadDocuments()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  }
}

/** 删除草稿/已驳回单据。 */
async function handleDelete(row: DocumentItem) {
  try {
    await ElMessageBox.confirm(`确认删除单据 ${row.docNo}「${row.title}」吗？删除后审批历史将一并移除且不可恢复。`, '删除单据', {
      confirmButtonText: '确认删除',
      cancelButtonText: '取消',
      type: 'warning'
    })
  } catch {
    return
  }
  try {
    await deleteDocumentApi(row.id)
    ElMessage.success('单据已删除')
    if (documents.value.length === 1 && page.value > 1) page.value -= 1
    await loadDocuments()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  }
}

function openDetail(row: DocumentItem) {
  detailId.value = row.id
  detailVisible.value = true
}

function openAudit(row: DocumentItem) {
  auditTarget.value = row
  auditVisible.value = true
}

async function handleAuditSuccess() {
  await loadDocuments()
}

// 顶部全局搜索通过 query.docNo / query.status 直达本页，这里同步到筛选条件并加载。
watch(
  () => [route.query.docNo, route.query.status, route.query.businessType],
  ([docNo, status, businessType]) => {
    // 每次由路由 query 驱动进入本页时先重置筛选，再应用 query 中的条件，
    // 避免从“单号搜索”跳转到“待审核列表”时残留旧条件导致查不到数据。
    filters.docNo = ''
    filters.businessType = ''
    filters.status = ''
    if (typeof docNo === 'string') filters.docNo = docNo
    if (typeof status === 'string' && DOC_STATUS_OPTIONS.some((item) => item.value === status)) {
      filters.status = status as DocumentStatus
    }
    if (typeof businessType === 'string' && BUSINESS_TYPE_OPTIONS.some((item) => item.value === businessType)) {
      filters.businessType = businessType as BusinessType
    }
    page.value = 1
    void loadDocuments()
  },
  { immediate: true }
)

/** 文案与标签辅助函数，避免模板中进行类型断言。 */
function typeLabel(type: BusinessType): string {
  return BUSINESS_TYPE_LABELS[type]
}

function statusLabel(status: DocumentStatus): string {
  return DOC_STATUS_LABELS[status]
}

function statusTag(status: DocumentStatus): TagType {
  return DOC_STATUS_TAG[status]
}
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>业务单据管理</h2>
        <p>维护采购、结算、数据同步、客户变更与基础数据单据，完整记录提交、审核、办结的每一步流转。</p>
      </div>
      <div class="page-actions">
        <el-button v-if="userStore.can('biz:doc:create')" type="primary" @click="openCreate">
          <el-icon><Plus /></el-icon>新建单据
        </el-button>
      </div>
    </div>

    <div class="panel">
      <div class="filter-bar">
        <el-input v-model="filters.docNo" class="search-input" placeholder="业务单据号" clearable @keyup.enter="handleSearch">
          <template #prefix><el-icon><Search /></el-icon></template>
        </el-input>
        <el-select v-model="filters.businessType" class="w-160" placeholder="业务类型" clearable>
          <el-option v-for="item in BUSINESS_TYPE_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
        </el-select>
        <el-select v-model="filters.status" class="w-140" placeholder="单据状态" clearable>
          <el-option v-for="item in DOC_STATUS_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
        </el-select>
        <el-button type="primary" @click="handleSearch"><el-icon><Search /></el-icon>查询</el-button>
        <el-button @click="handleReset">重置</el-button>
        <div class="grow"></div>
        <el-button v-if="userStore.can('biz:doc:export')" :loading="exporting" @click="handleExport">
          <el-icon><Download /></el-icon>导出 CSV
        </el-button>
      </div>
    </div>

    <div class="panel">
      <div class="panel-head">
        <h3 class="panel-title"><span class="title-bar"></span>单据列表<span class="panel-sub">（共 {{ total }} 张）</span></h3>
        <span class="panel-sub">单号规则：TR + 日期 + 3 位当日流水号</span>
      </div>

      <el-table v-loading="loading" :data="documents" style="width: 100%" empty-text="没有符合条件的业务单据">
        <el-table-column label="业务单据号" width="148">
          <template #default="{ row }">
            <button type="button" class="doc-link mono" @click="openDetail(row)">{{ row.docNo }}</button>
          </template>
        </el-table-column>
        <el-table-column label="业务类型" width="98">
          <template #default="{ row }">
            <span class="type-label">{{ typeLabel(row.businessType) }}</span>
          </template>
        </el-table-column>
        <el-table-column prop="title" label="标题" min-width="150" show-overflow-tooltip>
          <template #default="{ row }"><span class="cell-main">{{ row.title }}</span></template>
        </el-table-column>
        <el-table-column prop="applicantName" label="申请人" width="92" />
        <el-table-column label="金额" width="110" align="right">
          <template #default="{ row }">
            <span v-if="row.amount !== null" class="amount">{{ formatMoney(row.amount) }}</span>
            <span v-else class="muted">—</span>
          </template>
        </el-table-column>
        <el-table-column v-if="!isNarrow" prop="requestService" label="请求服务" width="134">
          <template #default="{ row }"><span class="mono service-text">{{ row.requestService }}</span></template>
        </el-table-column>
        <el-table-column label="状态" width="86">
          <template #default="{ row }">
            <el-tag :type="statusTag(row.status)" size="small" effect="light">{{ statusLabel(row.status) }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="提交时间" width="148">
          <template #default="{ row }">
            <span v-if="row.submittedAt">{{ formatDateTime(row.submittedAt) }}</span>
            <span v-else class="muted">尚未提交</span>
          </template>
        </el-table-column>
        <el-table-column label="操作" width="192">
          <template #default="{ row }">
            <div class="table-actions">
              <el-button link type="primary" size="small" @click="openDetail(row)">详情</el-button>
              <el-button
                v-if="(row.status === 'DRAFT' || row.status === 'REJECTED') && userStore.can('biz:doc:edit')"
                link
                type="primary"
                size="small"
                @click="openEdit(row)"
              >
                编辑
              </el-button>
              <el-button
                v-if="(row.status === 'DRAFT' || row.status === 'REJECTED') && userStore.can('biz:doc:submit')"
                link
                type="primary"
                size="small"
                @click="handleSubmit(row)"
              >
                提交
              </el-button>
              <el-button
                v-if="row.status === 'PENDING_AUDIT' && userStore.can('biz:doc:audit')"
                link
                type="warning"
                size="small"
                @click="openAudit(row)"
              >
                审核
              </el-button>
              <el-button
                v-if="row.status === 'PROCESSING' && userStore.can('biz:doc:complete')"
                link
                type="success"
                size="small"
                @click="handleComplete(row)"
              >
                办结
              </el-button>
              <el-button
                v-if="(row.status === 'DRAFT' || row.status === 'REJECTED') && userStore.can('biz:doc:delete')"
                link
                type="danger"
                size="small"
                @click="handleDelete(row)"
              >
                删除
              </el-button>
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
          @current-change="loadDocuments"
          @size-change="() => { page = 1; loadDocuments() }"
        />
      </div>
    </div>

    <!-- 新建 / 编辑单据对话框 -->
    <el-dialog v-model="dialogVisible" :title="dialogTitle" width="640px" append-to-body :close-on-click-modal="false">
      <el-form ref="formRef" v-loading="dialogLoading" :model="form" :rules="rules" label-position="top">
        <div class="form-grid">
          <el-form-item label="业务类型" prop="businessType">
            <el-select v-model="form.businessType" placeholder="请选择业务类型" style="width: 100%" @change="handleBusinessTypeChange">
              <el-option v-for="item in BUSINESS_TYPE_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
            </el-select>
          </el-form-item>
          <el-form-item label="请求服务（自动匹配）">
            <el-input v-model="form.requestService" disabled>
              <template #prefix><el-icon><Connection /></el-icon></template>
            </el-input>
          </el-form-item>
        </div>

        <el-form-item label="单据标题" prop="title">
          <el-input v-model="form.title" maxlength="200" show-word-limit placeholder="请输入清晰、可识别的业务单据标题" />
        </el-form-item>

        <div class="form-grid">
          <el-form-item label="单据金额（选填）">
            <el-input-number
              v-model="form.amount"
              :min="0.01"
              :precision="2"
              :controls="false"
              placeholder="例如：128000.00"
              style="width: 100%"
            />
          </el-form-item>
          <el-form-item label="关联订单（选填）">
            <el-select v-model="form.refOrderId" filterable clearable :disabled="!canViewOrder" placeholder="选择关联订单" style="width: 100%">
              <el-option
                v-for="order in orderOptions"
                :key="order.id"
                :label="`${order.orderNo} · ${order.customerName.slice(0, 8)} · ${order.title}`"
                :value="order.id"
              />
            </el-select>
          </el-form-item>
        </div>

        <el-form-item label="JSON 扩展载荷（选填）">
          <el-input
            v-model="form.payloadText"
            type="textarea"
            :rows="6"
            class="payload-input"
            placeholder='请输入合法的 JSON 对象，例如：{"source":"CRM","items":[{"name":"服务器","qty":2}]}'
          />
          <div class="form-hint">留空按 <code>{}</code> 保存；支持任意合法 JSON 对象或数组，最大 16000 字符。</div>
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="submitting" @click="submitForm">
          {{ dialogMode === 'create' ? '保存为草稿' : '保存修改' }}
        </el-button>
      </template>
    </el-dialog>

    <DocumentDetailDrawer v-model="detailVisible" :document-id="detailId" />
    <AuditDialog v-model="auditVisible" :document="auditTarget" @success="handleAuditSuccess" />
  </div>
</template>

<style scoped>
.doc-link {
  border: none;
  background: transparent;
  padding: 0;
  color: #2563eb;
  font-weight: 600;
  cursor: pointer;
}

.doc-link:hover {
  color: #1d4ed8;
  text-decoration: underline;
}

.type-label {
  color: #475569;
  font-size: 12.5px;
}

.amount {
  font-variant-numeric: tabular-nums;
  font-weight: 600;
  color: #1e293b;
}

.service-text {
  color: #475569;
}

.form-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0 16px;
}

.form-hint {
  margin-top: 5px;
  font-size: 12px;
  color: #94a3b8;
  line-height: 1.5;
}

.form-hint code {
  padding: 1px 5px;
  border-radius: 4px;
  background: #f1f5f9;
  color: #475569;
}

.payload-input :deep(textarea) {
  font-family: 'JetBrains Mono', 'SFMono-Regular', Consolas, monospace;
  font-size: 12.5px;
  line-height: 1.6;
}

@media (max-width: 640px) {
  .form-grid {
    grid-template-columns: 1fr;
  }
}
</style>
