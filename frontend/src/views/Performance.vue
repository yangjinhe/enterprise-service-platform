<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref } from 'vue'
import { ElMessage, type FormInstance, type FormRules } from 'element-plus'
import { getCommonUsersApi } from '@/api/common'
import {
  createPerformanceTargetApi,
  getPerformanceDetailApi,
  getPerformanceSummaryApi,
  updatePerformanceTargetApi
} from '@/api/performance'
import { useUserStore } from '@/stores/user'
import type {
  CommonUserOption,
  LeadStatus,
  OpportunityStage,
  PerformanceDetail,
  PerformanceItem,
  PerformanceSummary
} from '@/types'
import {
  LEAD_SOURCE_LABELS,
  LEAD_STATUS_LABELS,
  LEAD_STATUS_TAG,
  OPPORTUNITY_STAGE_LABELS,
  OPPORTUNITY_STAGE_TAG,
  performanceGradeTag,
  type TagType
} from '@/utils/labels'
import { formatDate, formatDateTime, formatMoney, formatMoneyCompact } from '@/utils/format'

// 绩效自动核算：月初录入月度指标，线索/商机/订单数据变化后由后端实时重算综合达成率、等级、提成与奖金。
const userStore = useUserStore()
const canManageTarget = computed(() => userStore.can('perf:target:manage'))

/** 当前自然月（YYYY-MM，本地时区）。 */
function currentMonthKey(): string {
  const now = new Date()
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`
}

const month = ref(currentMonthKey())
const loading = ref(false)
const summary = ref<PerformanceSummary | null>(null)
const users = ref<CommonUserOption[]>([])

const items = computed(() => summary.value?.items ?? [])
const unconfigured = computed(() => summary.value?.unconfiguredUsers ?? [])
const weights = computed(() => summary.value?.weights ?? { lead: 10, opportunity: 20, orderCount: 15, orderAmount: 55 })

/** 加载所选月份绩效汇总。 */
async function loadSummary() {
  loading.value = true
  try {
    summary.value = await getPerformanceSummaryApi(month.value)
  } catch {
    // 错误提示由 Axios 拦截器统一处理。
  } finally {
    loading.value = false
  }
}

async function loadUsers() {
  try {
    users.value = await getCommonUsersApi()
  } catch {
    users.value = []
  }
}

/** 处理月份切换。 */
function handleMonthChange() {
  void loadSummary()
}

/** 数值百分比格式化：最多保留两位小数。 */
function formatPercent(value: number | null | undefined): string {
  const num = Number(value ?? 0)
  return `${num.toLocaleString('zh-CN', { maximumFractionDigits: 2 })}%`
}

/** 达成率文本颜色：≥100% 绿色、≥60% 蓝色、其余橙色。 */
function rateClass(rate: number): string {
  if (rate >= 100) return 'rate-high'
  if (rate >= 60) return 'rate-mid'
  return 'rate-low'
}

/** 等级说明。 */
function gradeDesc(grade: string): string {
  switch (grade) {
    case 'S':
      return '卓越'
    case 'A':
      return '优秀'
    case 'B':
      return '良好'
    case 'C':
      return '待提升'
    default:
      return '需改进'
  }
}

interface IndicatorRow {
  label: string
  actualText: string
  targetText: string
  rate: number
}

/** 表格“指标达成”单元格的 4 行数据。 */
function indicatorRows(item: PerformanceItem): IndicatorRow[] {
  return [
    { label: '有效线索', actualText: `${item.leadActualCount} 条`, targetText: `${item.leadTargetCount} 条`, rate: Number(item.leadRate) },
    { label: '新增商机', actualText: `${item.opportunityActualCount} 个`, targetText: `${item.opportunityTargetCount} 个`, rate: Number(item.opportunityRate) },
    { label: '成交订单', actualText: `${item.orderActualCount} 单`, targetText: `${item.orderTargetCount} 单`, rate: Number(item.orderCountRate) },
    {
      label: '成交金额',
      actualText: formatMoneyCompact(item.orderActualAmount),
      targetText: formatMoneyCompact(item.orderTargetAmount),
      rate: Number(item.orderAmountRate)
    }
  ]
}

// ---------- 指标录入 / 调整 ----------
const targetVisible = ref(false)
const targetMode = ref<'create' | 'edit'>('create')
const editingTargetId = ref<number | null>(null)
const targetSubmitting = ref(false)
const targetFormRef = ref<FormInstance>()
const targetForm = reactive<{
  userId: number | undefined
  month: string
  leadTargetCount: number
  opportunityTargetCount: number
  orderTargetCount: number
  orderTargetAmount: number
  commissionRate: number
  bonusBase: number
  remark: string
}>({
  userId: undefined,
  month: month.value,
  leadTargetCount: 10,
  opportunityTargetCount: 5,
  orderTargetCount: 5,
  orderTargetAmount: 500000,
  commissionRate: 3,
  bonusBase: 3000,
  remark: ''
})

const targetRules: FormRules = {
  userId: [{ required: true, message: '请选择员工', trigger: 'change' }],
  month: [{ required: true, message: '请选择考核月份', trigger: 'change' }],
  leadTargetCount: [{ required: true, type: 'number', min: 1, message: '线索目标需大于等于 1', trigger: 'change' }],
  opportunityTargetCount: [{ required: true, type: 'number', min: 1, message: '商机目标需大于等于 1', trigger: 'change' }],
  orderTargetCount: [{ required: true, type: 'number', min: 1, message: '成交订单目标需大于等于 1', trigger: 'change' }],
  orderTargetAmount: [{ required: true, type: 'number', min: 0.01, message: '成交金额目标必须大于 0', trigger: 'change' }],
  commissionRate: [{ required: true, type: 'number', min: 0, max: 100, message: '提成比例需在 0 到 100 之间', trigger: 'change' }],
  bonusBase: [{ required: true, type: 'number', min: 0, message: '奖金基数不能为负数', trigger: 'change' }]
}

/** 打开“录入指标”对话框；可带 userId 与 month 预填。 */
async function openTargetCreate(userId?: number, presetMonth?: string) {
  targetMode.value = 'create'
  editingTargetId.value = null
  targetForm.userId = userId
  targetForm.month = presetMonth ?? month.value
  targetForm.leadTargetCount = 10
  targetForm.opportunityTargetCount = 5
  targetForm.orderTargetCount = 5
  targetForm.orderTargetAmount = 500000
  targetForm.commissionRate = 3
  targetForm.bonusBase = 3000
  targetForm.remark = ''
  targetVisible.value = true
  await nextTick()
  targetFormRef.value?.clearValidate()
  if (users.value.length === 0) void loadUsers()
}

/** 打开“调整指标”对话框并回填当前核算结果中的目标值。 */
async function openTargetEdit(item: PerformanceItem) {
  targetMode.value = 'edit'
  editingTargetId.value = item.targetId
  targetForm.userId = item.userId
  targetForm.month = item.month
  targetForm.leadTargetCount = item.leadTargetCount
  targetForm.opportunityTargetCount = item.opportunityTargetCount
  targetForm.orderTargetCount = item.orderTargetCount
  targetForm.orderTargetAmount = Number(item.orderTargetAmount)
  targetForm.commissionRate = Number(item.commissionRate)
  targetForm.bonusBase = Number(item.bonusBase)
  targetForm.remark = item.targetRemark ?? ''
  targetVisible.value = true
  await nextTick()
  targetFormRef.value?.clearValidate()
  if (users.value.length === 0) void loadUsers()
}

/** 校验并保存绩效指标，保存后后端立即按最新目标重算。 */
async function submitTarget() {
  if (!targetFormRef.value) return
  const valid = await targetFormRef.value.validate().catch(() => false)
  if (!valid) return
  targetSubmitting.value = true
  try {
    const payload = {
      month: targetForm.month,
      userId: targetForm.userId ?? null,
      leadTargetCount: Number(targetForm.leadTargetCount),
      opportunityTargetCount: Number(targetForm.opportunityTargetCount),
      orderTargetCount: Number(targetForm.orderTargetCount),
      orderTargetAmount: Number(targetForm.orderTargetAmount),
      commissionRate: Number(targetForm.commissionRate),
      bonusBase: Number(targetForm.bonusBase),
      remark: targetForm.remark.trim() || null
    }
    if (targetMode.value === 'create') {
      const created = await createPerformanceTargetApi(payload)
      ElMessage.success(`“${created.realName}”${created.month} 绩效指标已保存，核算结果已实时更新`)
      if (month.value !== targetForm.month) {
        month.value = targetForm.month
      }
    } else if (editingTargetId.value) {
      const updated = await updatePerformanceTargetApi(editingTargetId.value, payload)
      ElMessage.success(`“${updated.realName}”绩效指标已调整，核算结果已实时更新`)
    }
    targetVisible.value = false
    await loadSummary()
  } catch {
    // 错误提示由 Axios 拦截器统一处理。
  } finally {
    targetSubmitting.value = false
  }
}

// ---------- 绩效明细抽屉 ----------
const detailVisible = ref(false)
const detailLoading = ref(false)
const detail = ref<PerformanceDetail | null>(null)
const detailTab = ref<'leads' | 'opportunities' | 'orders'>('leads')

/** 打开明细抽屉并加载当月贡献明细。 */
async function openDetail(item: PerformanceItem) {
  detail.value = null
  detailTab.value = 'leads'
  detailVisible.value = true
  detailLoading.value = true
  try {
    detail.value = await getPerformanceDetailApi(item.month, item.userId)
  } catch {
    // 错误提示由 Axios 拦截器统一处理。
  } finally {
    detailLoading.value = false
  }
}

interface FormulaRow {
  label: string
  weight: number
  targetText: string
  actualText: string
  rate: number
  weightedScore: number
}

/** 明细抽屉中的四项指标加权明细。 */
const formulaRows = computed<FormulaRow[]>(() => {
  const d = detail.value
  if (!d) return []
  const w = d.weights
  const it = d.item
  return [
    {
      label: '有效线索数（权重 ' + w.lead + '%）',
      weight: w.lead,
      targetText: `${it.leadTargetCount} 条`,
      actualText: `${it.leadActualCount} 条`,
      rate: Number(it.leadRate),
      weightedScore: Math.round(Number(it.leadRate) * w.lead) / 100
    },
    {
      label: '新增商机数（权重 ' + w.opportunity + '%）',
      weight: w.opportunity,
      targetText: `${it.opportunityTargetCount} 个`,
      actualText: `${it.opportunityActualCount} 个`,
      rate: Number(it.opportunityRate),
      weightedScore: Math.round(Number(it.opportunityRate) * w.opportunity) / 100
    },
    {
      label: '成交订单数（权重 ' + w.orderCount + '%）',
      weight: w.orderCount,
      targetText: `${it.orderTargetCount} 单`,
      actualText: `${it.orderActualCount} 单`,
      rate: Number(it.orderCountRate),
      weightedScore: Math.round(Number(it.orderCountRate) * w.orderCount) / 100
    },
    {
      label: '成交金额（权重 ' + w.orderAmount + '%）',
      weight: w.orderAmount,
      targetText: formatMoney(it.orderTargetAmount),
      actualText: formatMoney(it.orderActualAmount),
      rate: Number(it.orderAmountRate),
      weightedScore: Math.round(Number(it.orderAmountRate) * w.orderAmount) / 100
    }
  ]
})

function leadStatusTag(status: LeadStatus): TagType {
  return LEAD_STATUS_TAG[status]
}

function leadStatusLabel(status: LeadStatus): string {
  return LEAD_STATUS_LABELS[status]
}

function oppStageTag(stage: OpportunityStage): TagType {
  return OPPORTUNITY_STAGE_TAG[stage]
}

function oppStageLabel(stage: OpportunityStage): string {
  return OPPORTUNITY_STAGE_LABELS[stage]
}

onMounted(() => {
  void Promise.allSettled([loadSummary(), loadUsers()])
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>绩效自动核算</h2>
        <p>月初录入月度指标，线索、商机与订单数据变化后自动重算：有效线索 {{ weights.lead }}% + 新增商机 {{ weights.opportunity }}% + 成交订单数 {{ weights.orderCount }}% + 成交金额 {{ weights.orderAmount }}%，提成与奖金同步更新。</p>
      </div>
      <div class="page-actions">
        <el-date-picker
          v-model="month"
          type="month"
          value-format="YYYY-MM"
          format="YYYY年MM月"
          :clearable="false"
          placeholder="选择考核月份"
          style="width: 150px"
          @change="handleMonthChange"
        />
        <el-button :loading="loading" @click="loadSummary"><el-icon><Refresh /></el-icon>刷新核算</el-button>
        <el-button v-if="canManageTarget" type="primary" @click="openTargetCreate()">
          <el-icon><Plus /></el-icon>录入指标
        </el-button>
      </div>
    </div>

    <!-- 汇总指标 -->
    <section class="stats-grid">
      <div class="stat-card">
        <div class="stat-icon blue"><el-icon><UserFilled /></el-icon></div>
        <div class="stat-body">
          <div class="stat-label">已录入指标人数</div>
          <div class="stat-value">{{ summary?.totals.targetUserCount ?? 0 }}<small>人</small></div>
          <div class="stat-foot">
            {{ summary?.month ?? month }} ·
            <template v-if="summary?.viewAll">尚未录入 {{ unconfigured.length }} 人</template>
            <template v-else>仅展示本人绩效</template>
          </div>
        </div>
      </div>
      <div class="stat-card">
        <div class="stat-icon green"><el-icon><Tickets /></el-icon></div>
        <div class="stat-body">
          <div class="stat-label">成交订单 / 成交金额</div>
          <div class="stat-value">{{ summary?.totals.completedOrderCount ?? 0 }}<small>单</small></div>
          <div class="stat-foot">成交金额 {{ formatMoney(summary?.totals.completedOrderAmount) }}</div>
        </div>
      </div>
      <div class="stat-card">
        <div class="stat-icon orange"><el-icon><TrendCharts /></el-icon></div>
        <div class="stat-body">
          <div class="stat-label">平均绩效得分</div>
          <div class="stat-value">{{ summary?.totals.avgScore ?? 0 }}<small>分</small></div>
          <div class="stat-foot">综合达成率加权得分，可超额</div>
        </div>
      </div>
      <div class="stat-card">
        <div class="stat-icon purple"><el-icon><Wallet /></el-icon></div>
        <div class="stat-body">
          <div class="stat-label">应发绩效合计</div>
          <div class="stat-value">{{ formatMoneyCompact(summary?.totals.totalPayable) }}</div>
          <div class="stat-foot">销售提成 {{ formatMoney(summary?.totals.totalCommission) }} · 绩效奖金 {{ formatMoney(summary?.totals.totalBonus) }}</div>
        </div>
      </div>
    </section>

    <!-- 绩效核算明细 -->
    <div class="panel">
      <div class="panel-head">
        <h3 class="panel-title">
          <span class="title-bar"></span>绩效核算明细
          <span class="panel-sub">（考核区间：{{ summary?.monthStart ?? '—' }} 至 {{ summary?.monthEnd ?? '—' }}）</span>
        </h3>
        <span class="panel-sub">结果随线索、商机、订单实时自动重算 · 最近生成 {{ formatDateTime(summary?.generatedAt, true) }}</span>
      </div>

      <div v-loading="loading && !summary">
        <el-table v-if="items.length > 0" :data="items" style="width: 100%" row-key="targetId">
          <el-table-column label="销售员" width="192">
            <template #default="{ row }">
              <div class="person-cell">
                <div class="person-avatar">{{ (row.realName || row.username).slice(0, 1) }}</div>
                <div class="person-text">
                  <div class="cell-main">{{ row.realName }}</div>
                  <div class="cell-sub">{{ row.deptName || '未分配部门' }} · {{ row.username }}</div>
                </div>
              </div>
            </template>
          </el-table-column>

          <el-table-column label="指标达成（实际 / 目标）" min-width="292">
            <template #default="{ row }">
              <div class="ind-list">
                <div v-for="ind in indicatorRows(row)" :key="ind.label" class="ind-row">
                  <span class="ind-name">{{ ind.label }}</span>
                  <span class="ind-value">{{ ind.actualText }} <em>/ {{ ind.targetText }}</em></span>
                  <span class="ind-rate" :class="rateClass(ind.rate)">{{ formatPercent(ind.rate) }}</span>
                </div>
              </div>
            </template>
          </el-table-column>

          <el-table-column label="综合达成率" width="142">
            <template #default="{ row }">
              <div class="composite-cell">
                <div class="composite-value" :class="rateClass(row.compositeRate)">{{ formatPercent(row.compositeRate) }}</div>
                <el-progress
                  :percentage="Math.min(100, Math.max(0, Number(row.compositeRate)))"
                  :stroke-width="6"
                  :show-text="false"
                  :color="Number(row.compositeRate) >= 100 ? '#16a34a' : Number(row.compositeRate) >= 80 ? '#2563eb' : '#f59e0b'"
                />
                <div class="cell-sub">绩效得分 {{ row.score }}</div>
              </div>
            </template>
          </el-table-column>

          <el-table-column label="等级" width="78" align="center">
            <template #default="{ row }">
              <div class="grade-cell">
                <span class="grade-badge" :class="`grade-${row.grade}`">{{ row.grade }}</span>
                <span class="grade-desc">{{ gradeDesc(row.grade) }}</span>
              </div>
            </template>
          </el-table-column>

          <el-table-column label="提成与奖金" width="172">
            <template #default="{ row }">
              <div class="pay-line"><span>绩效奖金</span><b>{{ formatMoney(row.performanceBonus) }}</b></div>
              <div class="pay-line"><span>销售提成</span><b>{{ formatMoney(row.commissionAmount) }}</b></div>
              <div class="cell-sub">提成比例 {{ formatPercent(row.commissionRate) }} · 奖金基数 {{ formatMoney(row.bonusBase) }}</div>
            </template>
          </el-table-column>

          <el-table-column label="应发合计" width="128" align="right">
            <template #default="{ row }">
              <div class="total-pay">{{ formatMoney(row.totalPayable) }}</div>
              <div class="cell-sub">提成 + 奖金</div>
            </template>
          </el-table-column>

          <el-table-column label="操作" width="118">
            <template #default="{ row }">
              <div class="table-actions">
                <el-button link type="primary" size="small" @click="openDetail(row)">明细</el-button>
                <el-button v-if="canManageTarget" link type="primary" size="small" @click="openTargetEdit(row)">调整指标</el-button>
              </div>
            </template>
          </el-table-column>
        </el-table>

        <div v-else-if="!loading && summary" class="empty-tip perf-empty">
          <el-icon :size="32"><DataAnalysis /></el-icon>
          <template v-if="summary.viewAll">
            <span>{{ summary.month }} 尚未录入任何绩效指标，点击右上角“录入指标”开始月初目标制定。</span>
          </template>
          <template v-else>
            <span>{{ summary.month }} 尚未录入您的绩效指标，请联系管理员在「绩效自动核算」中录入。</span>
          </template>
        </div>
      </div>

      <!-- 未配置员工快捷入口（仅管理员/指标维护人可见） -->
      <div v-if="canManageTarget && unconfigured.length > 0" class="unconfigured-box">
        <div class="unconfigured-title">
          <el-icon><InfoFilled /></el-icon>
          <span>{{ summary?.month ?? month }} 尚未录入指标的员工（{{ unconfigured.length }} 人）</span>
        </div>
        <div class="unconfigured-list">
          <div v-for="user in unconfigured" :key="user.userId" class="unconfigured-chip">
            <span class="chip-name">{{ user.realName }}</span>
            <span class="chip-dept">{{ user.deptName || '未分配部门' }}</span>
            <el-button type="primary" plain size="small" @click="openTargetCreate(user.userId)">录入指标</el-button>
          </div>
        </div>
      </div>

      <!-- 核算口径说明 -->
      <div class="formula-note">
        <div class="note-item">
          <span class="note-index">1</span>
          <span>综合达成率 = 有效线索达成率 × {{ weights.lead }}% + 新增商机达成率 × {{ weights.opportunity }}% + 成交订单达成率 × {{ weights.orderCount }}% + 成交金额达成率 × {{ weights.orderAmount }}%</span>
        </div>
        <div class="note-item">
          <span class="note-index">2</span>
          <span>绩效奖金 = 奖金基数 × min(综合达成率, 200%)；销售提成 = 当月已完成订单金额 × 提成比例；应发合计 = 绩效奖金 + 销售提成</span>
        </div>
        <div class="note-item">
          <span class="note-index">3</span>
          <span>归属口径：线索与商机按归属销售及创建时间归集；订单按负责人及“已完成”时间归集；无效线索不计入，赢单商机仅作经营参考不计入权重。</span>
        </div>
      </div>
    </div>

    <!-- 指标录入 / 调整 -->
    <el-dialog v-model="targetVisible" :title="targetMode === 'create' ? '录入月度绩效指标' : '调整月度绩效指标'" width="700px" append-to-body :close-on-click-modal="false">
      <el-form ref="targetFormRef" :model="targetForm" :rules="targetRules" label-position="top">
        <div class="form-grid">
          <el-form-item label="考核员工" prop="userId">
            <el-select v-model="targetForm.userId" :disabled="targetMode === 'edit'" filterable placeholder="请选择员工" style="width: 100%">
              <el-option v-for="user in users" :key="user.id" :label="`${user.realName}（${user.username}${user.deptName ? ' · ' + user.deptName : ''}）`" :value="user.id" />
            </el-select>
          </el-form-item>
          <el-form-item label="考核月份" prop="month">
            <el-date-picker v-model="targetForm.month" type="month" value-format="YYYY-MM" format="YYYY年MM月" :clearable="false" :disabled="targetMode === 'edit'" style="width: 100%" />
          </el-form-item>
        </div>

        <div class="target-section-title">月度业务指标</div>
        <div class="target-grid">
          <el-form-item label="有效线索目标（条）" prop="leadTargetCount">
            <el-input-number v-model="targetForm.leadTargetCount" :min="1" :max="1000000" :step="1" :precision="0" controls-position="right" style="width: 100%" />
          </el-form-item>
          <el-form-item label="新增商机目标（个）" prop="opportunityTargetCount">
            <el-input-number v-model="targetForm.opportunityTargetCount" :min="1" :max="1000000" :step="1" :precision="0" controls-position="right" style="width: 100%" />
          </el-form-item>
          <el-form-item label="成交订单目标（单）" prop="orderTargetCount">
            <el-input-number v-model="targetForm.orderTargetCount" :min="1" :max="1000000" :step="1" :precision="0" controls-position="right" style="width: 100%" />
          </el-form-item>
          <el-form-item label="成交金额目标（元）" prop="orderTargetAmount">
            <el-input-number v-model="targetForm.orderTargetAmount" :min="0.01" :max="999999999999.99" :precision="2" :step="10000" controls-position="right" style="width: 100%" />
          </el-form-item>
        </div>

        <div class="target-section-title">提成与奖金规则</div>
        <div class="target-grid">
          <el-form-item label="销售提成比例（%）" prop="commissionRate">
            <el-input-number v-model="targetForm.commissionRate" :min="0" :max="100" :precision="2" :step="0.5" controls-position="right" style="width: 100%" />
            <div class="form-hint">按当月已完成订单金额计提，例如 3% 表示成交 100 万提成 3 万。</div>
          </el-form-item>
          <el-form-item label="绩效奖金基数（元）" prop="bonusBase">
            <el-input-number v-model="targetForm.bonusBase" :min="0" :max="999999999999.99" :precision="2" :step="500" controls-position="right" style="width: 100%" />
            <div class="form-hint">绩效奖金 = 基数 × min(综合达成率, 200%)，超额最高按 2 倍发放。</div>
          </el-form-item>
        </div>

        <el-form-item label="指标备注（选填）">
          <el-input v-model="targetForm.remark" type="textarea" :rows="2" maxlength="200" show-word-limit placeholder="例如：本月重点冲刺老客户增购与华东区大单" />
        </el-form-item>

        <div class="target-tip">
          <el-icon><InfoFilled /></el-icon>
          <span>保存后无需手工重算：当线索、商机、订单数据发生变化时，综合达成率、等级、提成与奖金会在下一次查询时自动更新。</span>
        </div>
      </el-form>
      <template #footer>
        <el-button @click="targetVisible = false">取消</el-button>
        <el-button type="primary" :loading="targetSubmitting" @click="submitTarget">{{ targetMode === 'create' ? '保存指标' : '保存调整' }}</el-button>
      </template>
    </el-dialog>

    <!-- 绩效明细抽屉 -->
    <el-drawer v-model="detailVisible" size="720px" append-to-body :title="detail ? `绩效核算明细 · ${detail.item.realName} · ${detail.item.month}` : '绩效核算明细'">
      <div v-loading="detailLoading" class="detail-body">
        <template v-if="detail">
          <!-- 顶部摘要 -->
          <div class="detail-hero" :class="`hero-${detail.item.grade}`">
            <div class="hero-left">
              <div class="hero-person">
                <div class="hero-avatar">{{ (detail.item.realName || detail.item.username).slice(0, 1) }}</div>
                <div>
                  <div class="hero-name">{{ detail.item.realName }} <span class="hero-sub">{{ detail.item.deptName || '未分配部门' }} · {{ detail.item.username }}</span></div>
                  <div class="hero-month">{{ detail.item.month }} 月度绩效 · 实时自动核算</div>
                </div>
              </div>
              <div class="hero-tags">
                <el-tag :type="performanceGradeTag(detail.item.grade)" effect="dark" round>等级 {{ detail.item.grade }} · {{ gradeDesc(detail.item.grade) }}</el-tag>
                <span class="hero-tag-light">提成比例 {{ formatPercent(detail.item.commissionRate) }}</span>
                <span class="hero-tag-light">奖金基数 {{ formatMoney(detail.item.bonusBase) }}</span>
                <span v-if="detail.item.targetRemark" class="hero-tag-light">备注：{{ detail.item.targetRemark }}</span>
              </div>
            </div>
            <div class="hero-right">
              <div class="hero-rate-label">综合达成率</div>
              <div class="hero-rate">{{ formatPercent(detail.item.compositeRate) }}</div>
              <div class="hero-pay">应发合计 <b>{{ formatMoney(detail.item.totalPayable) }}</b></div>
            </div>
          </div>

          <!-- 四项指标加权明细 -->
          <h4 class="detail-title">指标达成与加权得分</h4>
          <div class="formula-table">
            <div class="ft-head">
              <span>考核指标</span><span>权重</span><span>目标</span><span>实际</span><span>达成率</span><span>加权得分</span>
            </div>
            <div v-for="row in formulaRows" :key="row.label" class="ft-row">
              <span class="ft-label">{{ row.label }}</span>
              <span>{{ row.weight }}%</span>
              <span>{{ row.targetText }}</span>
              <span class="ft-actual">{{ row.actualText }}</span>
              <span :class="rateClass(row.rate)">{{ formatPercent(row.rate) }}</span>
              <span class="ft-score">{{ row.weightedScore }}</span>
            </div>
            <div class="ft-foot">
              <span>综合达成率 = 各指标“达成率 × 权重”之和</span>
              <strong>{{ formatPercent(detail.item.compositeRate) }}（等级 {{ detail.item.grade }}，绩效得分 {{ detail.item.score }}）</strong>
            </div>
          </div>
          <div class="won-reference">
            <el-icon><Trophy /></el-icon>
            经营参考：当月赢单商机 <b>{{ detail.item.wonOpportunityCount }}</b> 个，赢单预估金额 <b>{{ formatMoney(detail.item.wonOpportunityAmount) }}</b>（不计入四项考核权重）。
          </div>

          <!-- 薪酬测算 -->
          <h4 class="detail-title">薪酬测算</h4>
          <div class="salary-grid">
            <div class="salary-card">
              <span class="salary-label">绩效奖金</span>
              <strong class="salary-value">{{ formatMoney(detail.item.performanceBonus) }}</strong>
              <span class="salary-formula">{{ formatMoney(detail.item.bonusBase) }} × min({{ formatPercent(detail.item.compositeRate) }}, 200%)</span>
            </div>
            <div class="salary-card">
              <span class="salary-label">销售提成</span>
              <strong class="salary-value">{{ formatMoney(detail.item.commissionAmount) }}</strong>
              <span class="salary-formula">{{ formatMoney(detail.item.orderActualAmount) }} × {{ formatPercent(detail.item.commissionRate) }}</span>
            </div>
            <div class="salary-card highlight">
              <span class="salary-label">应发绩效合计</span>
              <strong class="salary-value">{{ formatMoney(detail.item.totalPayable) }}</strong>
              <span class="salary-formula">绩效奖金 + 销售提成，随订单完成自动更新</span>
            </div>
          </div>

          <!-- 当月贡献明细 -->
          <h4 class="detail-title">当月贡献明细</h4>
          <el-tabs v-model="detailTab" class="detail-tabs">
            <el-tab-pane :label="`有效线索（${detail.leads.length}）`" name="leads">
              <div v-if="detail.leads.length > 0" class="contribution-list">
                <div v-for="lead in detail.leads" :key="lead.id" class="contribution-item">
                  <div class="ci-main">
                    <div class="ci-title">{{ lead.name }}</div>
                    <div class="ci-sub"><span class="mono">{{ lead.leadNo }}</span> · {{ lead.companyName }} · {{ LEAD_SOURCE_LABELS[lead.source] }} · {{ formatDate(lead.createdAt) }}</div>
                  </div>
                  <div class="ci-right">
                    <span class="ci-amount">{{ formatMoney(lead.estimatedAmount) }}</span>
                    <el-tag :type="leadStatusTag(lead.status)" size="small" effect="light">{{ leadStatusLabel(lead.status) }}</el-tag>
                  </div>
                </div>
              </div>
              <div v-else class="empty-tip">当月暂无有效线索</div>
            </el-tab-pane>
            <el-tab-pane :label="`新增商机（${detail.opportunities.length}）`" name="opportunities">
              <div v-if="detail.opportunities.length > 0" class="contribution-list">
                <div v-for="opp in detail.opportunities" :key="opp.id" class="contribution-item">
                  <div class="ci-main">
                    <div class="ci-title">{{ opp.title }}</div>
                    <div class="ci-sub"><span class="mono">{{ opp.oppNo }}</span> · {{ opp.companyName }} · 创建于 {{ formatDate(opp.createdAt) }}<template v-if="opp.leadName"> · 来源线索：{{ opp.leadName }}</template></div>
                  </div>
                  <div class="ci-right">
                    <span class="ci-amount">{{ formatMoney(opp.estimatedAmount) }}</span>
                    <el-tag :type="oppStageTag(opp.stage)" size="small" effect="light">{{ oppStageLabel(opp.stage) }}</el-tag>
                  </div>
                </div>
              </div>
              <div v-else class="empty-tip">当月暂无新增商机</div>
            </el-tab-pane>
            <el-tab-pane :label="`已完成订单（${detail.orders.length}）`" name="orders">
              <div v-if="detail.orders.length > 0" class="contribution-list">
                <div v-for="order in detail.orders" :key="order.id" class="contribution-item">
                  <div class="ci-main">
                    <div class="ci-title">{{ order.title }}</div>
                    <div class="ci-sub"><span class="mono">{{ order.orderNo }}</span> · {{ order.customerName }} · 完成于 {{ formatDateTime(order.updatedAt) }}<template v-if="order.opportunityNo"> · 商机 {{ order.opportunityNo }}</template></div>
                  </div>
                  <div class="ci-right">
                    <span class="ci-amount">{{ formatMoney(order.amount) }}</span>
                    <el-tag type="success" size="small" effect="light">已完成</el-tag>
                  </div>
                </div>
              </div>
              <div v-else class="empty-tip">当月暂无已完成订单，完成订单后将自动计入绩效</div>
            </el-tab-pane>
          </el-tabs>
          <div class="detail-foot">核算生成时间：{{ formatDateTime(detail.generatedAt, true) }}，所有数值均由当前数据库实时计算得出。</div>
        </template>
        <div v-else-if="!detailLoading" class="empty-tip">暂无可展示的绩效明细</div>
      </div>
    </el-drawer>
  </div>
</template>

<style scoped>
/* 表格内的员工与指标展示 */
.person-cell {
  display: flex;
  align-items: center;
  gap: 9px;
}

.person-avatar {
  width: 34px;
  height: 34px;
  border-radius: 50%;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
  font-size: 13px;
  font-weight: 650;
  color: #2563eb;
  background: #e0edff;
}

.person-text {
  min-width: 0;
}

.ind-list {
  display: flex;
  flex-direction: column;
  gap: 5px;
}

.ind-row {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 12.5px;
  line-height: 1.5;
}

.ind-name {
  width: 56px;
  flex-shrink: 0;
  color: #64748b;
}

.ind-value {
  flex: 1;
  color: #1e293b;
  font-weight: 600;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
}

.ind-value em {
  font-style: normal;
  font-weight: 400;
  color: #94a3b8;
}

.ind-rate {
  width: 62px;
  text-align: right;
  flex-shrink: 0;
  font-weight: 650;
  font-variant-numeric: tabular-nums;
}

.rate-high { color: #16a34a; }
.rate-mid { color: #2563eb; }
.rate-low { color: #d97706; }

.composite-cell {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.composite-value {
  font-size: 19px;
  font-weight: 700;
  line-height: 1.25;
  font-variant-numeric: tabular-nums;
}

.grade-cell {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 4px;
}

.grade-badge {
  width: 34px;
  height: 34px;
  border-radius: 10px;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  font-size: 17px;
  font-weight: 750;
  color: #fff;
}

.grade-badge.grade-S { background: linear-gradient(135deg, #f59e0b, #d97706); box-shadow: 0 4px 10px rgba(217, 119, 6, 0.25); }
.grade-badge.grade-A { background: linear-gradient(135deg, #22c55e, #16a34a); box-shadow: 0 4px 10px rgba(22, 163, 74, 0.22); }
.grade-badge.grade-B { background: linear-gradient(135deg, #3b82f6, #2563eb); box-shadow: 0 4px 10px rgba(37, 99, 235, 0.22); }
.grade-badge.grade-C { background: linear-gradient(135deg, #fb923c, #ea580c); box-shadow: 0 4px 10px rgba(234, 88, 12, 0.22); }
.grade-badge.grade-D { background: linear-gradient(135deg, #f87171, #dc2626); box-shadow: 0 4px 10px rgba(220, 38, 38, 0.22); }

.grade-desc {
  font-size: 11.5px;
  color: #64748b;
}

.pay-line {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  font-size: 12px;
  line-height: 1.65;
  color: #64748b;
}

.pay-line b {
  color: #1e293b;
  font-weight: 650;
  font-variant-numeric: tabular-nums;
}

.total-pay {
  font-size: 16px;
  font-weight: 700;
  color: #0f172a;
  font-variant-numeric: tabular-nums;
  line-height: 1.35;
}

.perf-empty {
  padding: 46px 12px;
  gap: 10px;
}

/* 未配置员工 */
.unconfigured-box {
  margin-top: 16px;
  padding: 12px 14px;
  border-radius: 11px;
  background: #fffbeb;
  border: 1px solid #fde68a;
}

.unconfigured-title {
  display: flex;
  align-items: center;
  gap: 6px;
  font-size: 12.5px;
  font-weight: 600;
  color: #92400e;
  margin-bottom: 9px;
}

.unconfigured-list {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.unconfigured-chip {
  display: inline-flex;
  align-items: center;
  gap: 7px;
  padding: 5px 6px 5px 11px;
  border-radius: 9px;
  background: #fff;
  border: 1px solid #fde68a;
}

.chip-name {
  font-size: 13px;
  font-weight: 600;
  color: #1e293b;
}

.chip-dept {
  font-size: 12px;
  color: #94a3b8;
}

/* 口径说明 */
.formula-note {
  display: flex;
  flex-direction: column;
  gap: 7px;
  margin-top: 16px;
  padding: 12px 14px;
  border-radius: 10px;
  background: #f8fafc;
  border: 1px solid #eef2f7;
}

.note-item {
  display: flex;
  align-items: flex-start;
  gap: 8px;
  font-size: 12px;
  line-height: 1.65;
  color: #64748b;
}

.note-index {
  width: 17px;
  height: 17px;
  line-height: 17px;
  text-align: center;
  border-radius: 50%;
  background: #dbeafe;
  color: #1d4ed8;
  font-size: 11px;
  font-weight: 650;
  flex-shrink: 0;
  margin-top: 1px;
}

/* 指标对话框 */
.form-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0 16px;
}

.target-section-title {
  margin: 4px 0 12px;
  padding-left: 9px;
  border-left: 3px solid #2563eb;
  font-size: 13.5px;
  font-weight: 650;
  color: #0f172a;
  line-height: 1.3;
}

.target-grid {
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

.target-tip {
  display: flex;
  align-items: flex-start;
  gap: 7px;
  padding: 10px 12px;
  border-radius: 9px;
  background: #eff6ff;
  border: 1px solid #bfdbfe;
  color: #1e40af;
  font-size: 12px;
  line-height: 1.6;
}

.target-tip .el-icon {
  margin-top: 2px;
  flex-shrink: 0;
}

/* 明细抽屉 */
.detail-body {
  min-height: 260px;
}

.detail-hero {
  display: flex;
  justify-content: space-between;
  gap: 18px;
  padding: 18px 20px;
  border-radius: 13px;
  background: linear-gradient(135deg, #eff6ff 0%, #f5f3ff 100%);
  border: 1px solid #dbeafe;
}

.detail-hero.hero-S { background: linear-gradient(135deg, #fffbeb 0%, #fff7ed 100%); border-color: #fde68a; }
.detail-hero.hero-A { background: linear-gradient(135deg, #ecfdf5 0%, #eff6ff 100%); border-color: #bbf7d0; }
.detail-hero.hero-D { background: linear-gradient(135deg, #fef2f2 0%, #fff7ed 100%); border-color: #fecaca; }

.hero-person {
  display: flex;
  align-items: center;
  gap: 11px;
}

.hero-avatar {
  width: 44px;
  height: 44px;
  border-radius: 50%;
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 17px;
  font-weight: 700;
  color: #fff;
  background: linear-gradient(135deg, #3b82f6, #1d4ed8);
  flex-shrink: 0;
  box-shadow: 0 5px 12px rgba(37, 99, 235, 0.25);
}

.hero-name {
  font-size: 17px;
  font-weight: 700;
  color: #0f172a;
}

.hero-sub {
  margin-left: 4px;
  font-size: 12.5px;
  font-weight: 400;
  color: #64748b;
}

.hero-month {
  margin-top: 2px;
  font-size: 12.5px;
  color: #64748b;
}

.hero-tags {
  display: flex;
  flex-wrap: wrap;
  gap: 7px;
  margin-top: 13px;
}

.hero-tag-light {
  display: inline-flex;
  align-items: center;
  padding: 3px 9px;
  border-radius: 6px;
  background: rgba(255, 255, 255, 0.72);
  border: 1px solid rgba(203, 213, 225, 0.6);
  font-size: 12px;
  color: #475569;
}

.hero-right {
  text-align: right;
  flex-shrink: 0;
}

.hero-rate-label {
  font-size: 12px;
  color: #64748b;
}

.hero-rate {
  font-size: 30px;
  font-weight: 750;
  line-height: 1.25;
  color: #1d4ed8;
  font-variant-numeric: tabular-nums;
  letter-spacing: -0.5px;
}

.hero-S .hero-rate { color: #d97706; }
.hero-A .hero-rate { color: #16a34a; }
.hero-D .hero-rate { color: #dc2626; }

.hero-pay {
  margin-top: 4px;
  font-size: 12.5px;
  color: #64748b;
}

.hero-pay b {
  color: #0f172a;
  font-size: 14px;
}

.detail-title {
  margin: 20px 0 10px;
  font-size: 14px;
  font-weight: 650;
  color: #0f172a;
  display: flex;
  align-items: center;
  gap: 7px;
}

.detail-title::before {
  content: '';
  width: 3px;
  height: 13px;
  border-radius: 2px;
  background: #2563eb;
}

.formula-table {
  border: 1px solid #e6ebf2;
  border-radius: 11px;
  overflow: hidden;
  font-size: 12.5px;
}

.ft-head,
.ft-row {
  display: grid;
  grid-template-columns: 1.55fr 0.45fr 0.8fr 0.95fr 0.7fr 0.7fr;
  gap: 8px;
  align-items: center;
  padding: 9px 12px;
}

.ft-head {
  background: #f8fafc;
  color: #64748b;
  font-weight: 600;
  font-size: 12px;
}

.ft-row {
  border-top: 1px solid #eef2f7;
  color: #334155;
  font-variant-numeric: tabular-nums;
}

.ft-label {
  color: #1e293b;
  font-weight: 500;
}

.ft-actual {
  font-weight: 600;
  color: #0f172a;
}

.ft-score {
  font-weight: 650;
  color: #1d4ed8;
}

.ft-foot {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  flex-wrap: wrap;
  padding: 10px 12px;
  border-top: 1px solid #e6ebf2;
  background: #f8fafc;
  font-size: 12.5px;
  color: #64748b;
}

.ft-foot strong {
  color: #1d4ed8;
  font-weight: 650;
}

.won-reference {
  display: flex;
  align-items: center;
  gap: 6px;
  margin-top: 9px;
  font-size: 12px;
  color: #64748b;
  line-height: 1.6;
}

.won-reference .el-icon {
  color: #f59e0b;
  flex-shrink: 0;
}

.won-reference b {
  color: #334155;
}

.salary-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px;
}

.salary-card {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 12px 13px;
  border-radius: 11px;
  background: #f8fafc;
  border: 1px solid #eef2f7;
  min-width: 0;
}

.salary-card.highlight {
  background: linear-gradient(135deg, #eff6ff, #f5f3ff);
  border-color: #c7d2fe;
}

.salary-label {
  font-size: 12px;
  color: #64748b;
}

.salary-value {
  font-size: 17px;
  font-weight: 700;
  color: #0f172a;
  font-variant-numeric: tabular-nums;
  line-height: 1.35;
}

.salary-formula {
  font-size: 11.5px;
  color: #94a3b8;
  line-height: 1.5;
  word-break: break-word;
}

.detail-tabs {
  margin-top: -4px;
}

.contribution-list {
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.contribution-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 10px 12px;
  border-radius: 10px;
  background: #f8fafc;
  border: 1px solid #eef2f7;
}

.ci-main {
  min-width: 0;
}

.ci-title {
  font-size: 13px;
  font-weight: 600;
  color: #1e293b;
  margin-bottom: 3px;
  line-height: 1.45;
}

.ci-sub {
  font-size: 11.5px;
  color: #64748b;
  line-height: 1.55;
  word-break: break-word;
}

.ci-right {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  gap: 5px;
  flex-shrink: 0;
}

.ci-amount {
  font-size: 13px;
  font-weight: 650;
  color: #0f172a;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
}

.detail-foot {
  margin-top: 16px;
  padding-top: 10px;
  border-top: 1px dashed #e2e8f0;
  font-size: 11.5px;
  color: #94a3b8;
  line-height: 1.6;
}

@media (max-width: 640px) {
  .form-grid,
  .target-grid,
  .salary-grid {
    grid-template-columns: 1fr;
  }
  .detail-hero {
    flex-direction: column;
  }
  .hero-right {
    text-align: left;
  }
  .ft-head,
  .ft-row {
    grid-template-columns: 1.4fr 0.5fr 0.8fr 0.8fr;
  }
  .ft-head span:nth-child(5),
  .ft-head span:nth-child(6),
  .ft-row span:nth-child(5),
  .ft-row span:nth-child(6) {
    display: none;
  }
}
</style>
