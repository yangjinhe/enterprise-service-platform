<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import { getSyncTasksApi, runSyncTaskApi } from '@/api/ops'
import { useUserStore } from '@/stores/user'
import type { SyncTask, SyncTaskStatus } from '@/types'
import { SYNC_STATUS_LABELS, SYNC_STATUS_TAG, type TagType } from '@/utils/labels'
import { formatDateTime, formatDuration, formatNumber } from '@/utils/format'

// 数据同步任务：展示 3 个内置任务的定义与最近执行结果，支持点击“立即同步”执行真实业务逻辑。
const userStore = useUserStore()
const tasks = ref<SyncTask[]>([])
const loading = ref(false)
const runningId = ref<number | null>(null)

/** 加载同步任务列表。 */
async function loadTasks(silent = false) {
  if (!silent) loading.value = true
  try {
    tasks.value = await getSyncTasksApi()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    if (!silent) loading.value = false
  }
}

/** 立即执行指定同步任务，并用返回结果替换当前卡片。 */
async function handleRun(task: SyncTask) {
  if (runningId.value !== null) return
  runningId.value = task.id
  try {
    const updated = await runSyncTaskApi(task.id)
    const index = tasks.value.findIndex((item) => item.id === updated.id)
    if (index >= 0) tasks.value[index] = updated
    ElMessage.success(`“${task.name}”执行成功：${updated.lastMessage ?? ''}`)
  } catch {
    // 失败时后端已落库 FAILED 状态，这里重新拉取列表展示真实状态。
    await loadTasks(true)
  } finally {
    runningId.value = null
  }
}

/** 不同任务对应不同图标与主题色。 */
function taskTheme(taskCode: string): { icon: string; theme: string } {
  if (taskCode === 'SYNC_ORDER_SETTLEMENT') return { icon: 'DocumentAdd', theme: 'blue' }
  if (taskCode === 'SYNC_CUSTOMER_STATS') return { icon: 'DataAnalysis', theme: 'green' }
  return { icon: 'Brush', theme: 'orange' }
}

/** 任务业务说明。 */
function taskDescription(taskCode: string): string {
  if (taskCode === 'SYNC_ORDER_SETTLEMENT') return '扫描已完成但尚未生成结算单的订单，批量补建待审核的订单结算单据。'
  if (taskCode === 'SYNC_CUSTOMER_STATS') return '汇总校验各客户的订单状态与授信额度占用情况，输出超授信客户报告。'
  return '统计并清理 30 天前的过期 API 监控明细，控制监控流水表体积。'
}

function statusLabel(status: SyncTaskStatus): string {
  return SYNC_STATUS_LABELS[status]
}

function statusTag(status: SyncTaskStatus): TagType {
  return SYNC_STATUS_TAG[status]
}

onMounted(() => {
  void loadTasks()
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>数据同步任务</h2>
        <p>内置 3 个可执行真实逻辑的同步任务；执行后自动更新处理条数、耗时、状态与结果说明，并写入系统操作日志。</p>
      </div>
      <div class="page-actions">
        <el-button :loading="loading" @click="loadTasks()"><el-icon><Refresh /></el-icon>刷新状态</el-button>
      </div>
    </div>

    <section v-loading="loading && tasks.length === 0" class="sync-grid">
      <article v-for="task in tasks" :key="task.id" class="sync-card">
        <div class="sync-head">
          <div class="sync-head-left">
            <div class="sync-icon" :class="taskTheme(task.taskCode).theme">
              <el-icon :size="23"><component :is="taskTheme(task.taskCode).icon" /></el-icon>
            </div>
            <div>
              <div class="sync-name">{{ task.name }}</div>
              <div class="sync-code mono">{{ task.taskCode }}</div>
            </div>
          </div>
          <el-tag :type="statusTag(task.lastStatus)" effect="light" round>
            <span v-if="task.lastStatus === 'RUNNING'" class="spin-dot"></span>{{ statusLabel(task.lastStatus) }}
          </el-tag>
        </div>

        <p class="sync-desc">{{ taskDescription(task.taskCode) }}</p>

        <div class="sync-flow">
          <el-icon><Right /></el-icon>
          <span class="mono">{{ task.sourceTarget }}</span>
        </div>

        <div class="sync-stats">
          <div class="sync-stat">
            <span class="s-label">上次处理</span>
            <strong class="s-value">{{ formatNumber(task.processedCount) }}<small> 条</small></strong>
          </div>
          <div class="sync-stat">
            <span class="s-label">执行耗时</span>
            <strong class="s-value">{{ task.lastRunAt ? formatDuration(task.durationMs) : '—' }}</strong>
          </div>
          <div class="sync-stat">
            <span class="s-label">最近执行</span>
            <strong class="s-value s-time">{{ task.lastRunAt ? formatDateTime(task.lastRunAt, true) : '尚未执行' }}</strong>
          </div>
        </div>

        <div class="sync-message" :class="task.lastStatus.toLowerCase()">
          <el-icon><ChatLineSquare /></el-icon>
          <span>{{ task.lastMessage || '尚未执行' }}</span>
        </div>

        <div class="sync-foot">
          <span class="muted">任务编号 TASK-{{ String(task.id).padStart(2, '0') }}</span>
          <el-button
            v-if="userStore.can('ops:sync:run')"
            type="primary"
            :plain="task.lastStatus === 'SUCCESS'"
            :loading="runningId === task.id"
            :disabled="runningId !== null && runningId !== task.id"
            @click="handleRun(task)"
          >
            <el-icon v-if="runningId !== task.id"><VideoPlay /></el-icon>
            {{ runningId === task.id ? '正在同步…' : '立即同步' }}
          </el-button>
          <span v-else class="muted no-perm">仅查看（无执行权限）</span>
        </div>
      </article>
    </section>

    <div v-if="tasks.length === 0 && !loading" class="panel empty-tip">暂无数据同步任务</div>

    <section class="info-grid">
      <div class="info-card">
        <div class="info-icon blue"><el-icon :size="19"><SetUp /></el-icon></div>
        <div>
          <h4>真实业务逻辑</h4>
          <p>每个 TaskCode 对应独立处理器：补建结算单会写入单据与审批留痕，客户核验会真实汇总订单与授信占用，日志清理按 30 天保留策略删除过期流水。</p>
        </div>
      </div>
      <div class="info-card">
        <div class="info-icon green"><el-icon :size="19"><DataBoard /></el-icon></div>
        <div>
          <h4>结果持久化</h4>
          <p>每次执行后更新 ops_sync_tasks 的最近状态、处理条数、耗时、执行时间与结果说明，刷新页面后仍可追溯；执行失败会落库 FAILED 并返回具体原因。</p>
        </div>
      </div>
      <div class="info-card">
        <div class="info-icon orange"><el-icon :size="19"><AlarmClock /></el-icon></div>
        <div>
          <h4>周期化自动执行</h4>
          <p>除页面“立即同步”外，也可在任务调度中心创建 ApiLogCleanupHandler 等任务，由后台调度器按间隔自动执行，执行日志统一留存在调度中心。</p>
        </div>
      </div>
    </section>
  </div>
</template>

<style scoped>
.sync-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 16px;
  min-height: 260px;
}

.sync-card {
  display: flex;
  flex-direction: column;
  gap: 13px;
  padding: 19px 20px 15px;
  background: #fff;
  border: 1px solid rgba(226, 232, 240, 0.9);
  border-radius: var(--esp-radius);
  box-shadow: var(--esp-shadow);
  min-width: 0;
  transition: transform 0.18s ease, box-shadow 0.18s ease;
}

.sync-card:hover {
  transform: translateY(-2px);
  box-shadow: 0 12px 30px rgba(15, 23, 42, 0.07);
}

.sync-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 10px;
}

.sync-head-left {
  display: flex;
  align-items: center;
  gap: 11px;
  min-width: 0;
}

.sync-icon {
  width: 44px;
  height: 44px;
  border-radius: 12px;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
}

.sync-icon.blue { background: #eff6ff; color: #2563eb; }
.sync-icon.green { background: #ecfdf5; color: #059669; }
.sync-icon.orange { background: #fff7ed; color: #ea580c; }

.sync-name {
  font-size: 15px;
  font-weight: 650;
  color: #0f172a;
  line-height: 1.4;
}

.sync-code {
  margin-top: 2px;
  color: #64748b;
  font-size: 11.5px;
  word-break: break-all;
}

.sync-desc {
  margin: 0;
  font-size: 13px;
  line-height: 1.65;
  color: #475569;
  min-height: 42px;
}

.sync-flow {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 8px 10px;
  border-radius: 8px;
  background: #f8fafc;
  border: 1px solid #eef2f7;
  color: #64748b;
  font-size: 11.5px;
  overflow: hidden;
}

.sync-flow span {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.sync-flow .el-icon {
  color: #94a3b8;
  flex-shrink: 0;
}

.sync-stats {
  display: grid;
  grid-template-columns: 0.8fr 0.9fr 1.3fr;
  gap: 8px;
}

.sync-stat {
  padding: 9px 10px;
  border-radius: 9px;
  background: #f8fafc;
  border: 1px solid #eef2f7;
  min-width: 0;
}

.s-label {
  display: block;
  font-size: 11px;
  color: #64748b;
  margin-bottom: 3px;
}

.s-value {
  display: block;
  font-size: 14.5px;
  font-weight: 700;
  color: #0f172a;
  line-height: 1.4;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.s-value small {
  font-size: 11px;
  font-weight: 500;
  color: #94a3b8;
}

.s-time {
  font-size: 11.5px;
  font-weight: 600;
  padding-top: 2px;
}

.sync-message {
  display: flex;
  align-items: flex-start;
  gap: 7px;
  padding: 10px 12px;
  border-radius: 9px;
  font-size: 12.5px;
  line-height: 1.6;
  min-height: 58px;
  background: #f8fafc;
  border: 1px solid #eef2f7;
  color: #64748b;
  word-break: break-word;
}

.sync-message .el-icon {
  margin-top: 2px;
  flex-shrink: 0;
}

.sync-message.success {
  background: #f0fdf4;
  border-color: #bbf7d0;
  color: #166534;
}

.sync-message.failed {
  background: #fef2f2;
  border-color: #fecaca;
  color: #b91c1c;
}

.sync-message.running {
  background: #eff6ff;
  border-color: #bfdbfe;
  color: #1d4ed8;
}

.sync-foot {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  margin-top: auto;
  padding-top: 12px;
  border-top: 1px solid #eef2f7;
  font-size: 12px;
}

.no-perm {
  font-size: 12px;
}

.spin-dot {
  display: inline-block;
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: currentColor;
  margin-right: 5px;
  animation: blink 0.9s ease-in-out infinite;
}

@keyframes blink {
  50% { opacity: 0.25; }
}

@media (max-width: 1280px) {
  .sync-grid {
    grid-template-columns: 1fr;
  }
  .sync-desc {
    min-height: auto;
  }
}

.info-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 14px;
}

.info-card {
  display: flex;
  align-items: flex-start;
  gap: 11px;
  padding: 15px 16px;
  background: #fff;
  border: 1px solid rgba(226, 232, 240, 0.85);
  border-radius: var(--esp-radius);
  box-shadow: var(--esp-shadow);
}

.info-icon {
  width: 36px;
  height: 36px;
  border-radius: 10px;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
}

.info-icon.blue { background: #eff6ff; color: #2563eb; }
.info-icon.green { background: #ecfdf5; color: #059669; }
.info-icon.orange { background: #fff7ed; color: #ea580c; }

.info-card h4 {
  margin: 1px 0 5px;
  font-size: 13.5px;
  font-weight: 650;
  color: #0f172a;
}

.info-card p {
  margin: 0;
  font-size: 12px;
  line-height: 1.65;
  color: #64748b;
}

@media (max-width: 1100px) {
  .info-grid {
    grid-template-columns: 1fr;
  }
}
</style>
