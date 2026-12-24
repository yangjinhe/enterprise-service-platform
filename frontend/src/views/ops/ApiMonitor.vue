<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import type { EChartsOption } from 'echarts'
import { getApiLogsApi, getApiMetricsApi } from '@/api/ops'
import BaseChart from '@/components/BaseChart.vue'
import type { ApiMetrics, OpsApiLogItem } from '@/types'
import { formatDateTime, formatDuration, formatNumber, truncate } from '@/utils/format'

// API 接口监控：实时展示调用总量、成功率、延迟、慢接口 Top 10、状态码分布与可筛选调用明细。
const metrics = ref<ApiMetrics | null>(null)
const logs = ref<OpsApiLogItem[]>([])
const total = ref(0)
const page = ref(1)
const pageSize = ref(10)
const loadingMetrics = ref(false)
const loadingLogs = ref(false)
const refreshing = ref(false)
const autoRefresh = ref(false)
let refreshTimer: number | undefined

const filters = reactive<{
  path: string
  method: string
  statusGroup: string
  minElapsedMs: number | undefined
}>({
  path: '',
  method: '',
  statusGroup: '',
  minElapsedMs: undefined
})

const methodOptions = ['GET', 'POST', 'PUT', 'DELETE', 'PATCH']
const statusGroupOptions = ['2xx', '3xx', '4xx', '5xx']

/** 加载监控指标总览。 */
async function loadMetrics() {
  loadingMetrics.value = true
  try {
    metrics.value = await getApiMetricsApi()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    loadingMetrics.value = false
  }
}

/** 按筛选条件分页加载调用明细。 */
async function loadLogs() {
  loadingLogs.value = true
  try {
    const result = await getApiLogsApi({
      page: page.value,
      pageSize: pageSize.value,
      path: filters.path.trim(),
      method: filters.method,
      statusGroup: filters.statusGroup,
      minElapsedMs: filters.minElapsedMs ?? ''
    })
    logs.value = result.items
    total.value = result.total
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    loadingLogs.value = false
  }
}

/** 并行刷新指标与明细。 */
async function refreshAll() {
  refreshing.value = true
  await Promise.allSettled([loadMetrics(), loadLogs()])
  refreshing.value = false
}

function handleSearch() {
  page.value = 1
  void loadLogs()
}

function handleReset() {
  filters.path = ''
  filters.method = ''
  filters.statusGroup = ''
  filters.minElapsedMs = undefined
  page.value = 1
  void loadLogs()
}

// 状态码分布环形图：把后端返回的精确状态码聚合为 2xx/3xx/4xx/5xx 四类，图例更紧凑清晰。
const statusOption = computed<EChartsOption>(() => {
  const buckets = [
    { name: '2xx 成功', min: 200, max: 300, color: '#10b981' },
    { name: '3xx 重定向', min: 300, max: 400, color: '#3b82f6' },
    { name: '4xx 客户端错误', min: 400, max: 500, color: '#f59e0b' },
    { name: '5xx 服务端错误', min: 500, max: 600, color: '#ef4444' }
  ]
  const distribution = metrics.value?.statusDistribution ?? []
  const data = buckets.map((bucket) => ({
    name: bucket.name,
    value: distribution
      .filter((item) => item.statusCode >= bucket.min && item.statusCode < bucket.max)
      .reduce((sum, item) => sum + item.count, 0),
    itemStyle: { color: bucket.color }
  })).filter((item) => item.value > 0)
  return {
    tooltip: {
      trigger: 'item',
      backgroundColor: 'rgba(15, 23, 42, 0.92)',
      borderWidth: 0,
      textStyle: { color: '#f8fafc', fontSize: 12 },
      formatter: '{b}<br/>请求量：{c} 次（{d}%）'
    },
    legend: {
      bottom: 0,
      left: 'center',
      icon: 'circle',
      itemWidth: 8,
      itemHeight: 8,
      itemGap: 12,
      textStyle: { color: '#64748b', fontSize: 11.5 }
    },
    title: {
      text: formatNumber(metrics.value?.totalRequests ?? 0),
      subtext: '累计请求（次）',
      left: 'center',
      top: '33%',
      textStyle: { fontSize: 24, fontWeight: 700, color: '#0f172a' },
      subtextStyle: { fontSize: 12, color: '#94a3b8' },
      itemGap: 4
    },
    series: [
      {
        name: '状态码分布',
        type: 'pie',
        radius: ['50%', '70%'],
        center: ['50%', '43%'],
        itemStyle: { borderColor: '#ffffff', borderWidth: 3, borderRadius: 5 },
        label: { show: false },
        labelLine: { show: false },
        emphasis: { scale: true, scaleSize: 4 },
        data
      }
    ]
  }
})

// 开启自动刷新后每 10 秒静默刷新；监控页查询接口已被后端排除在监控采集之外，不会造成日志自增风暴。
watch(autoRefresh, (enabled) => {
  if (refreshTimer) {
    window.clearInterval(refreshTimer)
    refreshTimer = undefined
  }
  if (enabled) {
    refreshTimer = window.setInterval(() => void refreshAll(), 10000)
  }
})

onMounted(() => {
  void refreshAll()
})

onBeforeUnmount(() => {
  if (refreshTimer) window.clearInterval(refreshTimer)
})

function statusTagType(code: number): 'success' | 'primary' | 'warning' | 'danger' {
  if (code < 300) return 'success'
  if (code < 400) return 'primary'
  if (code < 500) return 'warning'
  return 'danger'
}

function methodTagType(method: string): 'primary' | 'success' | 'warning' | 'danger' | 'info' {
  switch (method) {
    case 'GET':
      return 'primary'
    case 'POST':
      return 'success'
    case 'PUT':
      return 'warning'
    case 'DELETE':
      return 'danger'
    default:
      return 'info'
  }
}
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>API 接口监控</h2>
        <p>中间件自动采集所有 /api/** 请求的真实耗时与状态码（监控查询接口与健康检查已排除，避免日志自增）。</p>
      </div>
      <div class="page-actions">
        <div class="auto-refresh">
          <span class="muted">自动刷新（10s）</span>
          <el-switch v-model="autoRefresh" />
        </div>
        <el-button :loading="refreshing" @click="refreshAll"><el-icon><Refresh /></el-icon>刷新数据</el-button>
      </div>
    </div>

    <!-- 指标卡片 -->
    <section class="metric-strip" v-loading="loadingMetrics && !metrics">
      <div class="metric-card">
        <div class="metric-icon blue"><el-icon><Connection /></el-icon></div>
        <div>
          <div class="metric-label">请求总数</div>
          <div class="metric-value">{{ formatNumber(metrics?.totalRequests) }}<small>次</small></div>
          <div class="metric-sub">全部已采集 API 流水</div>
        </div>
      </div>
      <div class="metric-card">
        <div class="metric-icon green"><el-icon><CircleCheck /></el-icon></div>
        <div>
          <div class="metric-label">成功率</div>
          <div class="metric-value">{{ metrics?.successRate ?? 0 }}<small>%</small></div>
          <div class="metric-sub">HTTP 2xx / 3xx 占比</div>
        </div>
      </div>
      <div class="metric-card">
        <div class="metric-icon red"><el-icon><Warning /></el-icon></div>
        <div>
          <div class="metric-label">错误率</div>
          <div class="metric-value">{{ metrics?.errorRate ?? 0 }}<small>%</small></div>
          <div class="metric-sub">HTTP 4xx / 5xx 占比</div>
        </div>
      </div>
      <div class="metric-card">
        <div class="metric-icon purple"><el-icon><Timer /></el-icon></div>
        <div>
          <div class="metric-label">平均响应时间</div>
          <div class="metric-value">{{ metrics?.avgElapsedMs ?? 0 }}<small>ms</small></div>
          <div class="metric-sub">全部请求耗时均值</div>
        </div>
      </div>
      <div class="metric-card">
        <div class="metric-icon orange"><el-icon><Odometer /></el-icon></div>
        <div>
          <div class="metric-label">P95 延迟</div>
          <div class="metric-value">{{ metrics?.p95ElapsedMs ?? 0 }}<small>ms</small></div>
          <div class="metric-sub">95% 请求低于该耗时</div>
        </div>
      </div>
    </section>

    <!-- 慢接口 Top 10 + 状态码分布 -->
    <section class="overview-grid">
      <div class="panel">
        <div class="panel-head">
          <h3 class="panel-title"><span class="title-bar"></span>慢接口 Top 10<span class="panel-sub">（按平均耗时倒序）</span></h3>
          <span class="panel-sub">分组维度：请求方法 + 路径</span>
        </div>
        <el-table v-loading="loadingMetrics && !metrics" :data="metrics?.slowEndpoints ?? []" size="small" style="width: 100%" empty-text="暂无接口调用数据">
          <el-table-column type="index" label="#" width="44" align="center" />
          <el-table-column label="方法" width="74">
            <template #default="{ row }">
              <el-tag :type="methodTagType(row.method)" size="small" effect="light">{{ row.method }}</el-tag>
            </template>
          </el-table-column>
          <el-table-column label="接口路径" min-width="200" show-overflow-tooltip>
            <template #default="{ row }"><span class="mono">{{ row.path }}</span></template>
          </el-table-column>
          <el-table-column label="平均耗时" width="96" align="right">
            <template #default="{ row }"><span class="elapsed" :class="{ slow: row.avgElapsedMs >= 300 }">{{ row.avgElapsedMs }} ms</span></template>
          </el-table-column>
          <el-table-column label="最大耗时" width="92" align="right">
            <template #default="{ row }">{{ row.maxElapsedMs }} ms</template>
          </el-table-column>
          <el-table-column label="调用次数" width="84" align="right">
            <template #default="{ row }">{{ formatNumber(row.requestCount) }}</template>
          </el-table-column>
          <el-table-column label="错误率" width="80" align="right">
            <template #default="{ row }">
              <span :class="row.errorRate > 5 ? 'text-danger' : ''">{{ row.errorRate }}%</span>
            </template>
          </el-table-column>
        </el-table>
      </div>

      <div class="panel status-panel">
        <div class="panel-head">
          <h3 class="panel-title"><span class="title-bar"></span>响应状态分布</h3>
        </div>
        <BaseChart :option="statusOption" height="300px" :loading="loadingMetrics && !metrics" />
      </div>
    </section>

    <!-- 调用明细 -->
    <section class="panel">
      <div class="panel-head">
        <h3 class="panel-title"><span class="title-bar"></span>接口调用明细<span class="panel-sub">（共 {{ total }} 条，最新请求优先）</span></h3>
      </div>

      <div class="filter-bar log-filter">
        <el-input v-model="filters.path" class="w-260" placeholder="接口路径关键字" clearable @keyup.enter="handleSearch">
          <template #prefix><el-icon><Search /></el-icon></template>
        </el-input>
        <el-select v-model="filters.method" class="w-120" placeholder="请求方法" clearable>
          <el-option v-for="method in methodOptions" :key="method" :label="method" :value="method" />
        </el-select>
        <el-select v-model="filters.statusGroup" class="w-120" placeholder="状态码分组" clearable>
          <el-option v-for="group in statusGroupOptions" :key="group" :label="group" :value="group" />
        </el-select>
        <el-input-number v-model="filters.minElapsedMs" class="w-160" :min="0" :step="50" :controls="false" placeholder="最小耗时（ms）" @keyup.enter="handleSearch" />
        <el-button type="primary" @click="handleSearch"><el-icon><Search /></el-icon>查询</el-button>
        <el-button @click="handleReset">重置</el-button>
      </div>

      <el-table v-loading="loadingLogs" :data="logs" style="width: 100%" empty-text="没有符合条件的接口调用记录">
        <el-table-column label="请求时间" width="165">
          <template #default="{ row }">{{ formatDateTime(row.createdAt, true) }}</template>
        </el-table-column>
        <el-table-column label="方法" width="76">
          <template #default="{ row }">
            <el-tag :type="methodTagType(row.method)" size="small" effect="light">{{ row.method }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="接口路径" min-width="240" show-overflow-tooltip>
          <template #default="{ row }"><span class="mono">{{ row.path }}</span></template>
        </el-table-column>
        <el-table-column label="状态码" width="84">
          <template #default="{ row }">
            <el-tag :type="statusTagType(row.statusCode)" size="small" effect="light">{{ row.statusCode }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="耗时" width="96" align="right">
          <template #default="{ row }"><span class="elapsed" :class="{ slow: row.elapsedMs >= 500 }">{{ formatDuration(row.elapsedMs) }}</span></template>
        </el-table-column>
        <el-table-column label="操作用户" width="104">
          <template #default="{ row }">{{ row.userName || '匿名' }}</template>
        </el-table-column>
        <el-table-column label="客户端 IP" width="126">
          <template #default="{ row }"><span class="mono">{{ row.clientIp || '—' }}</span></template>
        </el-table-column>
        <el-table-column label="TraceId" min-width="150" show-overflow-tooltip>
          <template #default="{ row }"><span class="mono trace-id">{{ truncate(row.traceId, 22) || '—' }}</span></template>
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
          @current-change="loadLogs"
          @size-change="() => { page = 1; loadLogs() }"
        />
      </div>
    </section>
  </div>
</template>

<style scoped>
.auto-refresh {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  font-size: 12.5px;
}

.metric-strip {
  display: grid;
  grid-template-columns: repeat(5, minmax(0, 1fr));
  gap: 14px;
  min-height: 112px;
}

.metric-card {
  display: flex;
  align-items: flex-start;
  gap: 11px;
  padding: 15px 16px;
  border-radius: var(--esp-radius);
  background: #fff;
  border: 1px solid rgba(226, 232, 240, 0.85);
  box-shadow: var(--esp-shadow);
  min-width: 0;
}

.metric-icon {
  width: 36px;
  height: 36px;
  border-radius: 10px;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
  font-size: 18px;
}

.metric-icon.blue { background: #eff6ff; color: #2563eb; }
.metric-icon.green { background: #ecfdf5; color: #059669; }
.metric-icon.red { background: #fef2f2; color: #dc2626; }
.metric-icon.purple { background: #f5f3ff; color: #7c3aed; }
.metric-icon.orange { background: #fff7ed; color: #ea580c; }

.metric-label {
  font-size: 12.5px;
  color: #64748b;
  margin-bottom: 3px;
}

.metric-value {
  font-size: 22px;
  font-weight: 700;
  color: #0f172a;
  line-height: 1.25;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
}

.metric-value small {
  margin-left: 3px;
  font-size: 11.5px;
  font-weight: 500;
  color: #94a3b8;
}

.metric-sub {
  margin-top: 3px;
  font-size: 11px;
  color: #94a3b8;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.overview-grid {
  display: grid;
  grid-template-columns: minmax(0, 1.85fr) minmax(310px, 1fr);
  gap: 16px;
}

.status-panel {
  min-width: 0;
}

.log-filter {
  margin-bottom: 14px;
}

.elapsed {
  font-variant-numeric: tabular-nums;
  color: #334155;
}

.elapsed.slow {
  color: #dc2626;
  font-weight: 600;
}

.trace-id {
  color: #64748b;
  font-size: 11.5px;
}

@media (max-width: 1360px) {
  .metric-strip {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }
}

@media (max-width: 1100px) {
  .overview-grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 760px) {
  .metric-strip {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}
</style>
