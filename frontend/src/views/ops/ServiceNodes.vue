<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { ElMessage } from 'element-plus'
import { checkNodesApi, getNodesApi } from '@/api/ops'
import { useUserStore } from '@/stores/user'
import type { NodeHealthStatus, NodeType, ServiceNode } from '@/types'
import {
  NODE_HEALTH_LABELS,
  NODE_TYPE_LABELS,
  type TagType
} from '@/utils/labels'
import { formatDateTime } from '@/utils/format'

// 服务节点状态：展示 .NET 进程真实指标、MySQL 探活与内存权限缓存命中率，支持立即巡检与自动刷新。
const userStore = useUserStore()

const nodes = ref<ServiceNode[]>([])
const loading = ref(false)
const checking = ref(false)
const autoRefresh = ref(true)
let pollTimer: number | undefined

const healthyCount = computed(() => nodes.value.filter((node) => node.status === 'HEALTHY').length)
const degradedCount = computed(() => nodes.value.filter((node) => node.status === 'DEGRADED').length)
const downCount = computed(() => nodes.value.filter((node) => node.status === 'DOWN').length)
const latestHeartbeat = computed(() => {
  if (nodes.value.length === 0) return null
  return nodes.value.reduce((latest, node) => (new Date(node.lastHeartbeatAt).getTime() > new Date(latest).getTime() ? node.lastHeartbeatAt : latest), nodes.value[0].lastHeartbeatAt)
})

interface NodeMetric {
  label: string
  value: string
  progress?: number
  color?: string
  small?: boolean
}

/** 加载节点最新落库指标；silent=true 用于轮询，不显示整页 loading。 */
async function loadNodes(silent = false) {
  if (!silent) loading.value = true
  try {
    nodes.value = await getNodesApi()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    if (!silent) loading.value = false
  }
}

/** 立即巡检全部节点：后端会重新采集进程、MySQL 与缓存真实指标。 */
async function handleCheck() {
  checking.value = true
  try {
    nodes.value = await checkNodesApi()
    ElMessage.success(`巡检完成：健康 ${healthyCount.value} 个，降级 ${degradedCount.value} 个，离线 ${downCount.value} 个`)
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    checking.value = false
  }
}

// 自动刷新开关：每 30 秒重新读取节点状态，观察后台调度任务的巡检结果。
watch(autoRefresh, (enabled) => {
  if (pollTimer) {
    window.clearInterval(pollTimer)
    pollTimer = undefined
  }
  if (enabled) {
    pollTimer = window.setInterval(() => void loadNodes(true), 30000)
  }
})

onMounted(() => {
  void loadNodes()
  if (autoRefresh.value) {
    pollTimer = window.setInterval(() => void loadNodes(true), 30000)
  }
})

onBeforeUnmount(() => {
  if (pollTimer) window.clearInterval(pollTimer)
})

/** 节点类型对应图标。 */
function nodeIcon(type: NodeType): string {
  switch (type) {
    case 'GATEWAY':
      return 'Guide'
    case 'CORE_API':
      return 'Cpu'
    case 'SYNC_WORKER':
      return 'Refresh'
    case 'MYSQL':
      return 'Coin'
    default:
      return 'Lightning'
  }
}

/** 根据节点类型组装 3 个真实指标单元格。 */
function nodeMetrics(node: ServiceNode): NodeMetric[] {
  const cpu = Number(node.cpuPercent)
  const memory = Number(node.memoryMb)
  if (node.nodeType === 'MYSQL') {
    const latency = /探活延迟\s*([\d]+\s*ms)/.exec(node.extraMetricLabel ?? '')?.[1] ?? '正常'
    return [
      { label: '活跃连接', value: `${node.activeConnections} 个` },
      { label: '探活延迟', value: latency },
      { label: '连接状态', value: node.status === 'HEALTHY' ? '可读写' : '异常' }
    ]
  }
  if (node.nodeType === 'CACHE') {
    const hitRate = /命中率\s*([\d.]+%)/.exec(node.extraMetricLabel ?? '')?.[1] ?? '—'
    return [
      { label: 'GC 堆占用', value: `${memory.toFixed(1)} MB` },
      { label: '缓存命中率', value: hitRate },
      { label: '运行位置', value: '进程内共享' }
    ]
  }
  return [
    {
      label: 'CPU 使用率',
      value: `${cpu.toFixed(1)}%`,
      progress: Math.min(100, Math.max(0, cpu)),
      color: cpu > 85 ? '#dc2626' : cpu > 60 ? '#f59e0b' : '#2563eb'
    },
    { label: '内存占用', value: `${memory.toFixed(1)} MB` },
    { label: '线程数', value: `${node.activeConnections} 个` }
  ]
}

function statusLabel(status: NodeHealthStatus): string {
  return NODE_HEALTH_LABELS[status]
}

function statusTag(status: NodeHealthStatus): TagType {
  return status === 'HEALTHY' ? 'success' : status === 'DEGRADED' ? 'warning' : 'danger'
}
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>服务节点状态</h2>
        <p>后端内置巡检服务实时采集当前 .NET 进程指标、MySQL 探活延迟与连接数，以及权限缓存真实命中率。</p>
      </div>
      <div class="page-actions">
        <div class="auto-refresh">
          <span class="muted">每 30 秒自动刷新</span>
          <el-switch v-model="autoRefresh" />
        </div>
        <el-button :loading="loading" @click="loadNodes()"><el-icon><Refresh /></el-icon>刷新</el-button>
        <el-button v-if="userStore.can('ops:node:check')" type="primary" :loading="checking" @click="handleCheck">
          <el-icon><Aim /></el-icon>立即巡检
        </el-button>
      </div>
    </div>

    <section class="stats-grid">
      <div class="stat-card">
        <div class="stat-icon blue"><el-icon><Cpu /></el-icon></div>
        <div class="stat-body">
          <div class="stat-label">节点总数</div>
          <div class="stat-value">{{ nodes.length }}<small>个</small></div>
          <div class="stat-foot">最近心跳：{{ latestHeartbeat ? formatDateTime(latestHeartbeat, true) : '—' }}</div>
        </div>
      </div>
      <div class="stat-card">
        <div class="stat-icon green"><el-icon><CircleCheck /></el-icon></div>
        <div class="stat-body">
          <div class="stat-label">健康运行</div>
          <div class="stat-value text-success">{{ healthyCount }}<small>个</small></div>
          <div class="stat-foot">指标均处于正常阈值</div>
        </div>
      </div>
      <div class="stat-card">
        <div class="stat-icon orange"><el-icon><Warning /></el-icon></div>
        <div class="stat-body">
          <div class="stat-label">降级</div>
          <div class="stat-value text-warning">{{ degradedCount }}<small>个</small></div>
          <div class="stat-foot">CPU &gt; 85% 或探活延迟 &gt; 300ms</div>
        </div>
      </div>
      <div class="stat-card">
        <div class="stat-icon red"><el-icon><CircleClose /></el-icon></div>
        <div class="stat-body">
          <div class="stat-label">离线</div>
          <div class="stat-value text-danger">{{ downCount }}<small>个</small></div>
          <div class="stat-foot">MySQL 探活失败或服务不可用</div>
        </div>
      </div>
    </section>

    <section v-loading="loading && nodes.length === 0" class="node-grid">
      <article v-for="node in nodes" :key="node.id" class="node-card" :class="node.status.toLowerCase()">
        <div class="node-head">
          <div class="node-head-left">
            <div class="node-icon" :class="node.nodeType.toLowerCase()">
              <el-icon :size="22"><component :is="nodeIcon(node.nodeType)" /></el-icon>
            </div>
            <div class="node-title-wrap">
              <div class="node-name">{{ node.nodeName }}</div>
              <div class="node-type">{{ NODE_TYPE_LABELS[node.nodeType] }} · <span class="mono">{{ node.endpoint }}</span></div>
            </div>
          </div>
          <el-tag :type="statusTag(node.status)" effect="light" round class="node-badge">
            <span class="badge-dot"></span>{{ statusLabel(node.status) }}
          </el-tag>
        </div>

        <div class="node-metrics">
          <div v-for="metric in nodeMetrics(node)" :key="metric.label" class="metric-cell">
            <div class="cell-label">{{ metric.label }}</div>
            <div class="cell-value">{{ metric.value }}</div>
            <el-progress
              v-if="metric.progress !== undefined"
              :percentage="metric.progress"
              :stroke-width="5"
              :show-text="false"
              :color="metric.color"
              class="cell-progress"
            />
          </div>
        </div>

        <div class="extra-box">
          <el-icon><InfoFilled /></el-icon>
          <span>{{ node.extraMetricLabel || '暂无扩展指标' }}</span>
        </div>

        <div class="node-foot">
          <span class="heartbeat"><el-icon><Clock /></el-icon>最近心跳 {{ formatDateTime(node.lastHeartbeatAt, true) }}</span>
          <span class="node-id mono">NODE-{{ String(node.id).padStart(2, '0') }}</span>
        </div>
      </article>

      <div v-if="nodes.length === 0 && !loading" class="empty-tip panel">暂无服务节点数据</div>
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

.node-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 16px;
  min-height: 200px;
}

.node-card {
  position: relative;
  display: flex;
  flex-direction: column;
  gap: 14px;
  padding: 18px 20px 14px;
  background: #fff;
  border: 1px solid rgba(226, 232, 240, 0.9);
  border-radius: var(--esp-radius);
  box-shadow: var(--esp-shadow);
  overflow: hidden;
  transition: transform 0.18s ease, box-shadow 0.18s ease;
}

.node-card::before {
  content: '';
  position: absolute;
  inset: 0 auto 0 0;
  width: 3px;
  background: #22c55e;
}

.node-card.degraded::before {
  background: #f59e0b;
}

.node-card.down::before {
  background: #ef4444;
}

.node-card:hover {
  transform: translateY(-2px);
  box-shadow: 0 12px 30px rgba(15, 23, 42, 0.07);
}

.node-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 10px;
}

.node-head-left {
  display: flex;
  align-items: center;
  gap: 12px;
  min-width: 0;
}

.node-icon {
  width: 44px;
  height: 44px;
  border-radius: 12px;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
}

.node-icon.gateway { background: #eef2ff; color: #4f46e5; }
.node-icon.core_api { background: #eff6ff; color: #2563eb; }
.node-icon.sync_worker { background: #ecfeff; color: #0891b2; }
.node-icon.mysql { background: #fff7ed; color: #ea580c; }
.node-icon.cache { background: #f0fdf4; color: #16a34a; }

.node-title-wrap {
  min-width: 0;
}

.node-name {
  font-size: 15.5px;
  font-weight: 650;
  color: #0f172a;
  line-height: 1.35;
}

.node-type {
  margin-top: 3px;
  font-size: 12px;
  color: #64748b;
  line-height: 1.45;
  word-break: break-all;
}

.node-badge {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  gap: 5px;
}

.badge-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: currentColor;
  display: inline-block;
  margin-right: 5px;
}

.node-metrics {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px;
}

.metric-cell {
  padding: 10px 12px;
  border-radius: 10px;
  background: #f8fafc;
  border: 1px solid #eef2f7;
  min-width: 0;
}

.cell-label {
  font-size: 11.5px;
  color: #64748b;
  margin-bottom: 4px;
  white-space: nowrap;
}

.cell-value {
  font-size: 16px;
  font-weight: 700;
  color: #0f172a;
  line-height: 1.35;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.cell-progress {
  margin-top: 5px;
}

.extra-box {
  display: flex;
  align-items: flex-start;
  gap: 7px;
  padding: 9px 12px;
  border-radius: 9px;
  background: #f5f9ff;
  border: 1px dashed #cfe0fb;
  color: #475569;
  font-size: 12.5px;
  line-height: 1.55;
  min-height: 38px;
}

.extra-box .el-icon {
  color: #2563eb;
  margin-top: 2px;
  flex-shrink: 0;
}

.node-foot {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  padding-top: 10px;
  border-top: 1px solid #eef2f7;
  font-size: 12px;
  color: #94a3b8;
}

.heartbeat {
  display: inline-flex;
  align-items: center;
  gap: 5px;
}

.node-id {
  color: #94a3b8;
  font-size: 11px;
}

@media (max-width: 1180px) {
  .node-grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 560px) {
  .node-metrics {
    grid-template-columns: 1fr;
  }
}
</style>
