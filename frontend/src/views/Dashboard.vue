<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import type { EChartsOption } from 'echarts'
import { getDashboardNodesApi, getOverviewApi, getTrendsApi } from '@/api/dashboard'
import { exportDocumentsApi, getDocumentsApi } from '@/api/documents'
import BaseChart from '@/components/BaseChart.vue'
import Sparkline from '@/components/Sparkline.vue'
import DocumentDetailDrawer from '@/components/DocumentDetailDrawer.vue'
import AuditDialog from '@/components/AuditDialog.vue'
import { useUserStore } from '@/stores/user'
import type {
  BusinessType,
  DashboardOverview,
  DocumentItem,
  DocumentStatus,
  ServiceNode,
  TrendPoint,
  NodeHealthStatus
} from '@/types'
import {
  BUSINESS_TYPE_LABELS,
  BUSINESS_TYPE_OPTIONS,
  DOC_STATUS_LABELS,
  DOC_STATUS_OPTIONS,
  DOC_STATUS_TAG,
  NODE_HEALTH_LABELS,
  NODE_TYPE_LABELS
} from '@/utils/labels'
import { formatDateTime, formatNumber, truncate } from '@/utils/format'

// 综合运行看板：聚合真实 KPI、14 天趋势、服务节点状态与最新业务流水，支持行内详情与审核。
const router = useRouter()
const userStore = useUserStore()

const overview = ref<DashboardOverview | null>(null)
const trends = ref<TrendPoint[]>([])
const nodes = ref<ServiceNode[]>([])
const documents = ref<DocumentItem[]>([])
const docsTotal = ref(0)
const loadingOverview = ref(false)
const loadingTrends = ref(false)
const loadingNodes = ref(false)
const loadingDocs = ref(false)
const refreshing = ref(false)
const exporting = ref(false)

const filters = reactive<{ docNo: string; businessType: BusinessType | ''; status: DocumentStatus | '' }>({
  docNo: '',
  businessType: '',
  status: ''
})
const page = ref(1)
const pageSize = ref(10)

const detailVisible = ref(false)
const detailId = ref<number | null>(null)
const auditVisible = ref(false)
const auditTarget = ref<DocumentItem | null>(null)

/** 根据当前小时返回问候语。 */
const greeting = computed(() => {
  const hour = new Date().getHours()
  if (hour < 6) return '夜深了'
  if (hour < 9) return '早安'
  if (hour < 12) return '上午好'
  if (hour < 14) return '午安'
  if (hour < 18) return '下午好'
  return '晚上好'
})

const userName = computed(() => userStore.profile?.realName || '管理员')
const allNodesHealthy = computed(() => nodes.value.length > 0 && nodes.value.every((n) => n.status === 'HEALTHY'))
const systemStateText = computed(() => {
  if (!overview.value) return '检测中'
  if (overview.value.healthyNodes === overview.value.totalNodes) return '良好'
  return '需关注'
})

// 趋势组合图：柱状图展示每日业务单据量，折线图（右轴）展示 API 调用量。
const trendOption = computed<EChartsOption>(() => ({
  color: ['#3b82f6', '#f59e0b'],
  tooltip: {
    trigger: 'axis',
    backgroundColor: 'rgba(15, 23, 42, 0.92)',
    borderWidth: 0,
    padding: [10, 14],
    textStyle: { color: '#f8fafc', fontSize: 12 },
    axisPointer: { type: 'shadow', shadowStyle: { color: 'rgba(37, 99, 235, 0.05)' } }
  },
  legend: {
    top: 0,
    right: 4,
    icon: 'roundRect',
    itemWidth: 10,
    itemHeight: 10,
    itemGap: 18,
    textStyle: { color: '#64748b', fontSize: 12 }
  },
  grid: { left: 6, right: 8, top: 36, bottom: 4, containLabel: true },
  xAxis: {
    type: 'category',
    data: trends.value.map((item) => item.label),
    axisLine: { lineStyle: { color: '#e2e8f0' } },
    axisTick: { show: false },
    axisLabel: { color: '#94a3b8', fontSize: 11, margin: 12 }
  },
  yAxis: [
    {
      type: 'value',
      minInterval: 1,
      axisLabel: { color: '#94a3b8', fontSize: 11 },
      splitLine: { lineStyle: { color: '#eef2f7', type: 'dashed' } }
    },
    {
      type: 'value',
      minInterval: 1,
      axisLabel: { color: '#94a3b8', fontSize: 11 },
      splitLine: { show: false }
    }
  ],
  series: [
    {
      name: '业务单据量',
      type: 'bar',
      barWidth: 16,
      data: trends.value.map((item) => item.docCount),
      itemStyle: {
        borderRadius: [5, 5, 0, 0],
        color: {
          type: 'linear',
          x: 0,
          y: 0,
          x2: 0,
          y2: 1,
          colorStops: [
            { offset: 0, color: '#3b82f6' },
            { offset: 1, color: '#93c5fd' }
          ]
        }
      }
    },
    {
      name: 'API 调用量',
      type: 'line',
      yAxisIndex: 1,
      smooth: true,
      symbol: 'circle',
      symbolSize: 6,
      data: trends.value.map((item) => item.apiCount),
      lineStyle: { width: 2.5, color: '#f59e0b' },
      itemStyle: { color: '#f59e0b', borderColor: '#ffffff', borderWidth: 1.5 },
      areaStyle: {
        color: {
          type: 'linear',
          x: 0,
          y: 0,
          x2: 0,
          y2: 1,
          colorStops: [
            { offset: 0, color: 'rgba(245, 158, 11, 0.14)' },
            { offset: 1, color: 'rgba(245, 158, 11, 0.01)' }
          ]
        }
      }
    }
  ]
}))

/** 并行加载工作台全部数据，任意模块失败不影响其他模块展示。 */
async function loadAll() {
  refreshing.value = true
  await Promise.allSettled([loadOverview(), loadTrends(), loadNodes(), loadDocuments()])
  refreshing.value = false
}

async function loadOverview() {
  loadingOverview.value = true
  try {
    overview.value = await getOverviewApi()
  } catch {
    // 拦截器已提示错误。
  } finally {
    loadingOverview.value = false
  }
}

async function loadTrends() {
  loadingTrends.value = true
  try {
    trends.value = await getTrendsApi(14)
  } catch {
    // 拦截器已提示错误。
  } finally {
    loadingTrends.value = false
  }
}

async function loadNodes() {
  loadingNodes.value = true
  try {
    nodes.value = await getDashboardNodesApi()
  } catch {
    // 拦截器已提示错误。
  } finally {
    loadingNodes.value = false
  }
}

async function loadDocuments() {
  loadingDocs.value = true
  try {
    const result = await getDocumentsApi({
      page: page.value,
      pageSize: pageSize.value,
      docNo: filters.docNo.trim(),
      businessType: filters.businessType,
      status: filters.status
    })
    documents.value = result.items
    docsTotal.value = result.total
  } catch {
    // 拦截器已提示错误。
  } finally {
    loadingDocs.value = false
  }
}

/** 点击查询：重置到第一页后按筛选条件加载。 */
function handleSearch() {
  page.value = 1
  void loadDocuments()
}

/** 重置筛选条件并重新加载第一页。 */
function handleReset() {
  filters.docNo = ''
  filters.businessType = ''
  filters.status = ''
  page.value = 1
  void loadDocuments()
}

/** 导出当前筛选条件下的单据 CSV。 */
async function handleExport() {
  exporting.value = true
  try {
    await exportDocumentsApi({ docNo: filters.docNo.trim(), businessType: filters.businessType, status: filters.status })
    ElMessage.success('导出完成，文件已开始下载')
  } catch {
    // 拦截器已提示错误。
  } finally {
    exporting.value = false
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

/** 审核成功后刷新列表与 KPI（待审核数量、今日处理量可能变化）。 */
function handleAuditSuccess() {
  void loadDocuments()
  void loadOverview()
}

function goDocuments(query?: Record<string, string>) {
  void router.push({ path: '/documents', query })
}

function goNodes() {
  if (userStore.can('ops:node:view')) void router.push('/ops/nodes')
}

/** 节点主指标：进程节点展示 CPU/内存，MySQL 展示活跃连接，缓存节点展示 GC 堆。 */
function nodePrimaryMetric(node: ServiceNode): string {
  if (node.nodeType === 'MYSQL') return `活跃连接 ${node.activeConnections}`
  if (node.nodeType === 'CACHE') return `GC 堆 ${Number(node.memoryMb).toFixed(1)} MB`
  return `CPU ${Number(node.cpuPercent).toFixed(1)}% · 内存 ${Number(node.memoryMb).toFixed(0)} MB`
}

/** 节点类型对应图标。 */
function nodeIcon(type: ServiceNode['nodeType']): string {
  if (type === 'GATEWAY') return 'Guide'
  if (type === 'CORE_API') return 'Cpu'
  if (type === 'SYNC_WORKER') return 'Refresh'
  if (type === 'MYSQL') return 'Coin'
  return 'Lightning'
}

/** 节点状态对应的圆点颜色类。 */
function nodeDotClass(status: NodeHealthStatus): string {
  if (status === 'HEALTHY') return 'healthy'
  if (status === 'DEGRADED') return 'degraded'
  return 'down'
}

/** 业务类型中文文案。 */
function typeLabel(type: BusinessType): string {
  return BUSINESS_TYPE_LABELS[type]
}

/** 单据状态中文文案。 */
function statusLabel(status: DocumentStatus): string {
  return DOC_STATUS_LABELS[status]
}

/** 单据状态标签类型。 */
function statusTag(status: DocumentStatus): 'primary' | 'success' | 'info' | 'warning' | 'danger' {
  return DOC_STATUS_TAG[status]
}

/** 业务类型文字颜色。 */
function typeColor(type: BusinessType): string {
  switch (type) {
    case 'SETTLEMENT':
      return '#7c3aed'
    case 'DATA_SYNC':
      return '#0891b2'
    case 'CUSTOMER_CHANGE':
      return '#d97706'
    case 'BASE_DATA':
      return '#059669'
    default:
      return '#2563eb'
  }
}

/** 业务量环比格式化：正数显示 + 号，0 显示持平。 */
const docDeltaText = computed(() => {
  const percent = Number(overview.value?.docChangePercent ?? 0)
  if (percent > 0) return `+${percent}%`
  if (percent < 0) return `${percent}%`
  return '0%'
})

onMounted(() => {
  void loadAll()
})
</script>

<template>
  <div class="dashboard page">
    <!-- 欢迎条：问候语 + 系统状态标签 + 待审核入口 -->
    <section class="welcome-bar">
      <div class="welcome-left">
        <div class="welcome-title">{{ greeting }}，{{ userName }}</div>
        <div class="welcome-tags">
          <span class="sys-state">
            <i class="dot" :class="allNodesHealthy ? 'ok' : 'warn'"></i>
            系统运行状态：{{ systemStateText }}
          </span>
          <span class="w-tag">服务端：C# .NET 8.0</span>
          <span class="w-tag">前端：Vue 3.x</span>
          <span class="w-tag">环境：{{ overview?.healthyNodes ?? '--' }}/{{ overview?.totalNodes ?? 5 }} 节点健康</span>
        </div>
      </div>
      <div class="welcome-right">
        <button v-if="overview && overview.pendingAuditCount > 0" type="button" class="pending-pill" @click="goDocuments({ status: 'PENDING_AUDIT' })">
          <span class="pending-num">{{ overview.pendingAuditCount }}</span>
          <span>张单据待审核</span>
          <el-icon><ArrowRight /></el-icon>
        </button>
        <el-button circle plain :loading="refreshing" title="刷新工作台" @click="loadAll">
          <el-icon><Refresh /></el-icon>
        </el-button>
      </div>
    </section>

    <!-- 顶部 4 项 KPI -->
    <section class="kpi-grid" v-loading="loadingOverview && !overview">
      <div class="kpi-card">
        <div class="kpi-head">
          <div class="kpi-icon blue"><el-icon :size="21"><DocumentChecked /></el-icon></div>
          <span class="kpi-label">今日业务处理量</span>
        </div>
        <div class="kpi-mid">
          <div class="kpi-value">{{ formatNumber(overview?.todayDocCount) }}<small>笔</small></div>
          <Sparkline :values="overview?.docTrend ?? [0, 0]" color="#2563eb" />
        </div>
        <div class="kpi-foot">
          <span class="delta" :class="(overview?.docChangePercent ?? 0) >= 0 ? 'up' : 'down'">
            <el-icon><component :is="(overview?.docChangePercent ?? 0) >= 0 ? 'Top' : 'Bottom'" /></el-icon>
            {{ docDeltaText }}
          </span>
          <span>较昨日（{{ overview?.yesterdayDocCount ?? 0 }} 笔）</span>
        </div>
      </div>

      <div class="kpi-card">
        <div class="kpi-head">
          <div class="kpi-icon green"><el-icon :size="21"><Connection /></el-icon></div>
          <span class="kpi-label">API 请求总数</span>
        </div>
        <div class="kpi-mid">
          <div class="kpi-value">{{ formatNumber(overview?.apiTotalRequests) }}<small>次</small></div>
          <Sparkline :values="overview?.apiTrend ?? [0, 0]" color="#10b981" />
        </div>
        <div class="kpi-foot">
          <span class="pill success">{{ overview?.apiSuccessRate ?? 0 }}% 成功率</span>
          <span>2xx / 3xx 请求占比</span>
        </div>
      </div>

      <div class="kpi-card">
        <div class="kpi-head">
          <div class="kpi-icon orange"><el-icon :size="21"><UserFilled /></el-icon></div>
          <span class="kpi-label">当前在线用户</span>
        </div>
        <div class="kpi-mid">
          <div class="kpi-value">{{ formatNumber(overview?.activeUsers) }}<small>人</small></div>
          <Sparkline :values="overview?.activeUserTrend ?? [0, 0]" color="#f59e0b" />
        </div>
        <div class="kpi-foot">
          <span>近 24 小时活跃</span>
          <span class="dot-sep">·</span>
          <span>历史峰值 {{ overview?.peakActiveUsers ?? 0 }} 人</span>
        </div>
      </div>

      <div class="kpi-card">
        <div class="kpi-head">
          <div class="kpi-icon purple"><el-icon :size="21"><Timer /></el-icon></div>
          <span class="kpi-label">服务端平均响应</span>
        </div>
        <div class="kpi-mid">
          <div class="kpi-value">{{ Number(overview?.avgElapsedMs ?? 0).toFixed(0) }}<small>ms</small></div>
          <Sparkline :values="overview?.avgElapsedTrend ?? [0, 0]" color="#8b5cf6" />
        </div>
        <div class="kpi-foot">
          <span class="pill" :class="(overview?.avgElapsedMs ?? 0) < 300 ? 'success' : 'warning'">
            {{ (overview?.avgElapsedMs ?? 0) < 300 ? '正常' : '偏慢' }}
          </span>
          <span>P95: {{ overview?.p95ElapsedMs ?? 0 }} ms</span>
        </div>
      </div>
    </section>

    <!-- 趋势图 + 服务节点面板 -->
    <section class="middle-grid">
      <div class="panel chart-panel">
        <div class="panel-head">
          <h3 class="panel-title"><span class="title-bar"></span>业务流水趋势与 API 请求负载统计<span class="panel-sub">（最近 14 天）</span></h3>
          <span class="panel-sub">数据来源：biz_documents / ops_api_logs</span>
        </div>
        <BaseChart :option="trendOption" height="300px" :loading="loadingTrends" />
      </div>

      <div class="panel nodes-panel">
        <div class="panel-head">
          <h3 class="panel-title"><span class="title-bar"></span>后端服务节点状态<span class="panel-sub">（C# .NET Core）</span></h3>
          <button v-if="userStore.can('ops:node:view')" type="button" class="text-link" @click="goNodes">全部节点 <el-icon><ArrowRight /></el-icon></button>
        </div>
        <div v-loading="loadingNodes && nodes.length === 0" class="node-list">
          <div v-for="node in nodes" :key="node.id" class="node-row">
            <div class="node-icon" :class="node.nodeType.toLowerCase()">
              <el-icon :size="17"><component :is="nodeIcon(node.nodeType)" /></el-icon>
            </div>
            <div class="node-main">
              <div class="node-name">{{ node.nodeName }}</div>
              <div class="node-status">
                <span class="node-dot" :class="nodeDotClass(node.status)"></span>
                <span>{{ NODE_HEALTH_LABELS[node.status] }}</span>
                <span class="node-type">{{ NODE_TYPE_LABELS[node.nodeType] }}</span>
              </div>
            </div>
            <div class="node-metric">
              <div class="metric-main">{{ nodePrimaryMetric(node) }}</div>
              <div class="metric-sub" :title="node.extraMetricLabel ?? ''">{{ truncate(node.extraMetricLabel, 26) }}</div>
            </div>
          </div>
          <div v-if="nodes.length === 0 && !loadingNodes" class="empty-tip">暂无节点数据</div>
        </div>
      </div>
    </section>

    <!-- 最新业务流水 -->
    <section class="panel docs-panel">
      <div class="panel-head">
        <h3 class="panel-title"><span class="title-bar"></span>最新业务流水<span class="panel-sub">（支持按单据号 / 业务类型 / 状态筛选）</span></h3>
        <button type="button" class="text-link" @click="goDocuments()">查看全部 <el-icon><ArrowRight /></el-icon></button>
      </div>

      <div class="filter-bar docs-filter">
        <el-input v-model="filters.docNo" class="search-input" placeholder="业务单据号" clearable @keyup.enter="handleSearch">
          <template #prefix><el-icon><Search /></el-icon></template>
        </el-input>
        <el-select v-model="filters.businessType" class="w-160" placeholder="业务类型" clearable>
          <el-option v-for="item in BUSINESS_TYPE_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
        </el-select>
        <el-select v-model="filters.status" class="w-140" placeholder="状态" clearable>
          <el-option v-for="item in DOC_STATUS_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
        </el-select>
        <el-button type="primary" @click="handleSearch">
          <el-icon><Search /></el-icon>查询
        </el-button>
        <el-button @click="handleReset">重置</el-button>
        <el-button v-if="userStore.can('biz:doc:export')" :loading="exporting" @click="handleExport">
          <el-icon><Download /></el-icon>导出
        </el-button>
      </div>

      <el-table v-loading="loadingDocs" :data="documents" style="width: 100%" empty-text="暂无业务单据">
        <el-table-column label="业务单据号" width="160">
          <template #default="{ row }">
            <button type="button" class="doc-link mono" @click="openDetail(row)">{{ row.docNo }}</button>
          </template>
        </el-table-column>
        <el-table-column label="业务类型" width="115">
          <template #default="{ row }">
            <span class="type-label" :style="{ color: typeColor(row.businessType) }">{{ typeLabel(row.businessType) }}</span>
          </template>
        </el-table-column>
        <el-table-column prop="applicantName" label="申请人" width="105" />
        <el-table-column label="提交时间" width="165">
          <template #default="{ row }">
            <span v-if="row.submittedAt">{{ formatDateTime(row.submittedAt) }}</span>
            <span v-else class="muted">尚未提交</span>
          </template>
        </el-table-column>
        <el-table-column prop="requestService" label="请求服务" min-width="160">
          <template #default="{ row }"><span class="mono service-text">{{ row.requestService }}</span></template>
        </el-table-column>
        <el-table-column label="当前状态" width="105">
          <template #default="{ row }">
            <el-tag :type="statusTag(row.status)" size="small" effect="light">{{ statusLabel(row.status) }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="操作" width="150" fixed="right">
          <template #default="{ row }">
            <div class="table-actions">
              <el-button link type="primary" size="small" @click="openDetail(row)">详情</el-button>
              <el-button
                v-if="row.status === 'PENDING_AUDIT' && userStore.can('biz:doc:audit')"
                link
                type="warning"
                size="small"
                @click="openAudit(row)"
              >
                审核
              </el-button>
            </div>
          </template>
        </el-table-column>
      </el-table>

      <div class="pager">
        <el-pagination
          v-model:current-page="page"
          v-model:page-size="pageSize"
          :total="docsTotal"
          :page-sizes="[10, 20, 50]"
          layout="total, sizes, prev, pager, next, jumper"
          background
          @current-change="loadDocuments"
          @size-change="() => { page = 1; loadDocuments() }"
        />
      </div>
    </section>

    <DocumentDetailDrawer v-model="detailVisible" :document-id="detailId" />
    <AuditDialog v-model="auditVisible" :document="auditTarget" @success="handleAuditSuccess" />
  </div>
</template>

<style scoped>
/* 欢迎条 */
.welcome-bar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  flex-wrap: wrap;
  padding: 16px 20px;
  border-radius: 13px;
  background:
    radial-gradient(circle at 92% 10%, rgba(191, 219, 254, 0.55), transparent 28%),
    linear-gradient(110deg, #ffffff 0%, #f7faff 100%);
  border: 1px solid #e3ebf6;
  box-shadow: var(--esp-shadow);
}

.welcome-title {
  font-size: 19px;
  font-weight: 700;
  color: #0f172a;
  letter-spacing: 0.2px;
  margin-bottom: 8px;
}

.welcome-tags {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
  font-size: 12px;
}

.sys-state {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  color: #334155;
  font-weight: 500;
  margin-right: 2px;
}

.sys-state .dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
}

.sys-state .dot.ok {
  background: #22c55e;
  box-shadow: 0 0 0 3px rgba(34, 197, 94, 0.15);
}

.sys-state .dot.warn {
  background: #f59e0b;
  box-shadow: 0 0 0 3px rgba(245, 158, 11, 0.15);
}

.w-tag {
  padding: 3px 9px;
  border-radius: 6px;
  color: #64748b;
  background: rgba(241, 245, 249, 0.9);
  border: 1px solid #e8eef6;
}

.welcome-right {
  display: flex;
  align-items: center;
  gap: 10px;
}

.pending-pill {
  display: inline-flex;
  align-items: center;
  gap: 7px;
  padding: 6px 12px 6px 7px;
  border-radius: 999px;
  border: 1px solid #fde68a;
  background: #fffbeb;
  color: #92400e;
  font-size: 12.5px;
  cursor: pointer;
  font-family: inherit;
  transition: all 0.16s ease;
}

.pending-pill:hover {
  background: #fef3c7;
  transform: translateY(-1px);
}

.pending-num {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: 24px;
  height: 24px;
  padding: 0 6px;
  border-radius: 999px;
  background: #f59e0b;
  color: #fff;
  font-weight: 700;
  font-size: 12.5px;
}

/* KPI 卡片 */
.kpi-grid {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 16px;
  min-height: 148px;
}

.kpi-card {
  display: flex;
  flex-direction: column;
  padding: 16px 18px 14px;
  background: #fff;
  border: 1px solid rgba(226, 232, 240, 0.85);
  border-radius: var(--esp-radius);
  box-shadow: var(--esp-shadow);
  transition: transform 0.18s ease, box-shadow 0.18s ease;
  min-width: 0;
}

.kpi-card:hover {
  transform: translateY(-2px);
  box-shadow: 0 10px 26px rgba(15, 23, 42, 0.07);
}

.kpi-head {
  display: flex;
  align-items: center;
  gap: 9px;
}

.kpi-icon {
  width: 34px;
  height: 34px;
  border-radius: 9px;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
}

.kpi-icon.blue { background: #eff6ff; color: #2563eb; }
.kpi-icon.green { background: #ecfdf5; color: #059669; }
.kpi-icon.orange { background: #fff7ed; color: #ea580c; }
.kpi-icon.purple { background: #f5f3ff; color: #7c3aed; }

.kpi-label {
  font-size: 13px;
  font-weight: 500;
  color: #64748b;
}

.kpi-mid {
  display: flex;
  align-items: flex-end;
  justify-content: space-between;
  gap: 8px;
  margin: 10px 0 8px;
  min-height: 44px;
}

.kpi-value {
  font-size: 28px;
  font-weight: 700;
  color: #0f172a;
  line-height: 1.1;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
  letter-spacing: -0.3px;
}

.kpi-value small {
  margin-left: 4px;
  font-size: 12.5px;
  font-weight: 500;
  color: #94a3b8;
  letter-spacing: 0;
}

.kpi-foot {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 6px;
  font-size: 12px;
  color: #94a3b8;
  margin-top: auto;
}

.delta {
  display: inline-flex;
  align-items: center;
  gap: 2px;
  font-weight: 600;
}

.delta.up { color: #16a34a; }
.delta.down { color: #dc2626; }

.pill {
  display: inline-flex;
  align-items: center;
  padding: 2px 7px;
  border-radius: 5px;
  font-size: 11.5px;
  font-weight: 600;
}

.pill.success {
  color: #047857;
  background: #ecfdf5;
}

.pill.warning {
  color: #b45309;
  background: #fffbeb;
}

.dot-sep {
  color: #cbd5e1;
}

/* 中间区域 */
.middle-grid {
  display: grid;
  grid-template-columns: minmax(0, 1.85fr) minmax(330px, 1fr);
  gap: 16px;
  align-items: stretch;
}

.chart-panel,
.nodes-panel {
  min-height: 362px;
}

.text-link {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  border: none;
  background: transparent;
  color: #2563eb;
  font-size: 12.5px;
  font-weight: 500;
  cursor: pointer;
  padding: 2px 4px;
  border-radius: 6px;
  font-family: inherit;
  transition: background 0.15s;
}

.text-link:hover {
  background: #eff6ff;
}

.node-list {
  display: flex;
  flex-direction: column;
  gap: 8px;
  min-height: 250px;
}

.node-row {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 9px 10px;
  border-radius: 10px;
  border: 1px solid #eef2f7;
  background: #fbfcfe;
  transition: all 0.16s ease;
}

.node-row:hover {
  background: #f5f9ff;
  border-color: #dbeafe;
}

.node-icon {
  width: 34px;
  height: 34px;
  border-radius: 9px;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
  background: #eff6ff;
  color: #2563eb;
}

.node-icon.gateway { background: #eef2ff; color: #4f46e5; }
.node-icon.core_api { background: #eff6ff; color: #2563eb; }
.node-icon.sync_worker { background: #ecfeff; color: #0891b2; }
.node-icon.mysql { background: #fff7ed; color: #ea580c; }
.node-icon.cache { background: #f0fdf4; color: #16a34a; }

.node-main {
  min-width: 0;
  flex: 1;
}

.node-name {
  font-size: 13px;
  font-weight: 600;
  color: #1e293b;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.node-status {
  display: flex;
  align-items: center;
  gap: 5px;
  margin-top: 3px;
  font-size: 11.5px;
  color: #64748b;
  white-space: nowrap;
}

.node-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  flex-shrink: 0;
}

.node-dot.healthy { background: #22c55e; }
.node-dot.degraded { background: #f59e0b; }
.node-dot.down { background: #ef4444; }

.node-type {
  color: #94a3b8;
  overflow: hidden;
  text-overflow: ellipsis;
}

.node-type::before {
  content: '·';
  margin-right: 5px;
  color: #cbd5e1;
}

.node-metric {
  text-align: right;
  min-width: 0;
  max-width: 46%;
}

.metric-main {
  font-size: 12px;
  font-weight: 600;
  color: #334155;
  white-space: nowrap;
  font-variant-numeric: tabular-nums;
}

.metric-sub {
  margin-top: 3px;
  font-size: 11px;
  color: #94a3b8;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

/* 最新业务流水 */
.docs-filter {
  margin-bottom: 14px;
}

.doc-link {
  border: none;
  background: transparent;
  padding: 0;
  color: #2563eb;
  font-weight: 600;
  cursor: pointer;
  font-family: 'JetBrains Mono', 'SFMono-Regular', Consolas, monospace;
}

.doc-link:hover {
  text-decoration: underline;
  color: #1d4ed8;
}

.type-label {
  font-size: 12.5px;
  font-weight: 600;
}

.service-text {
  color: #475569;
}

@media (max-width: 1400px) {
  .middle-grid {
    grid-template-columns: 1fr;
  }
  .nodes-panel {
    min-height: auto;
  }
}

@media (max-width: 1200px) {
  .kpi-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}

@media (max-width: 720px) {
  .kpi-grid {
    grid-template-columns: 1fr;
  }
  .welcome-title {
    font-size: 17px;
  }
}
</style>
