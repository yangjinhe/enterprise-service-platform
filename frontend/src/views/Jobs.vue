<script setup lang="ts">
import { nextTick, onMounted, reactive, ref } from 'vue'
import { ElMessage, ElMessageBox, ElNotification, type FormInstance, type FormRules } from 'element-plus'
import {
  createJobApi,
  getJobLogsApi,
  getJobsApi,
  toggleJobApi,
  triggerJobApi,
  updateJobApi
} from '@/api/ops'
import { useUserStore } from '@/stores/user'
import { useNarrowScreen } from '@/composables/useViewport'
import type { JobItem, JobLogItem, JobLogStatus, TriggerType } from '@/types'
import {
  JOB_HANDLER_OPTIONS,
  JOB_LOG_STATUS_LABELS,
  JOB_STATUS_LABELS,
  JOB_STATUS_TAG,
  TRIGGER_TYPE_LABELS,
  type TagType
} from '@/utils/labels'
import { formatDateTime, formatDuration, formatInterval } from '@/utils/format'

// 任务调度中心：维护定时任务配置、启停开关、立即触发一次，并查看 AUTO/MANUAL 执行日志。
const userStore = useUserStore()
// 较窄视口隐藏处理器明细列，保留名称、排期、结果与操作等核心信息。
const isNarrow = useNarrowScreen(1440)

const jobs = ref<JobItem[]>([])
const loading = ref(false)
const togglingId = ref<number | null>(null)
const triggeringId = ref<number | null>(null)

const intervalPresets = [
  { label: '1 分钟', seconds: 60 },
  { label: '5 分钟', seconds: 300 },
  { label: '30 分钟', seconds: 1800 },
  { label: '1 小时', seconds: 3600 }
]

/** 加载全部定时任务。 */
async function loadJobs() {
  loading.value = true
  try {
    jobs.value = await getJobsApi()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    loading.value = false
  }
}

// ---------- 新增 / 编辑任务 ----------
const dialogVisible = ref(false)
const dialogMode = ref<'create' | 'edit'>('create')
const editingId = ref<number | null>(null)
const editingCode = ref('')
const submitting = ref(false)
const formRef = ref<FormInstance>()
const form = reactive<{
  name: string
  handlerKey: string
  intervalSeconds: number
  isEnabled: boolean
  description: string
}>({
  name: '',
  handlerKey: 'NodeHealthCheckHandler',
  intervalSeconds: 60,
  isEnabled: true,
  description: ''
})

const rules: FormRules = {
  name: [
    { required: true, message: '请输入任务名称', trigger: 'blur' },
    { min: 2, max: 100, message: '任务名称长度需为 2-100 个字符', trigger: 'blur' }
  ],
  handlerKey: [{ required: true, message: '请选择任务处理器', trigger: 'change' }],
  intervalSeconds: [{ required: true, type: 'number', min: 10, max: 86400, message: '执行间隔需在 10-86400 秒之间', trigger: 'change' }]
}

/** 打开新增任务对话框。 */
async function openCreate() {
  dialogMode.value = 'create'
  editingId.value = null
  editingCode.value = ''
  form.name = ''
  form.handlerKey = 'NodeHealthCheckHandler'
  form.intervalSeconds = 60
  form.isEnabled = true
  form.description = ''
  dialogVisible.value = true
  await nextTick()
  formRef.value?.clearValidate()
}

/** 打开编辑任务对话框并回填配置。 */
async function openEdit(row: JobItem) {
  dialogMode.value = 'edit'
  editingId.value = row.id
  editingCode.value = row.jobCode
  form.name = row.name
  form.handlerKey = row.handlerKey
  form.intervalSeconds = row.intervalSeconds
  form.isEnabled = row.isEnabled
  form.description = row.description ?? ''
  dialogVisible.value = true
  await nextTick()
  formRef.value?.clearValidate()
}

/** 点击预设按钮快速填入常用执行间隔。 */
function applyIntervalPreset(seconds: number) {
  form.intervalSeconds = seconds
}

/** 校验并保存任务配置。 */
async function submitForm() {
  if (!formRef.value) return
  const valid = await formRef.value.validate().catch(() => false)
  if (!valid) return
  submitting.value = true
  try {
    const payload = {
      name: form.name.trim(),
      handlerKey: form.handlerKey,
      intervalSeconds: form.intervalSeconds,
      isEnabled: form.isEnabled,
      description: form.description.trim() || null
    }
    if (dialogMode.value === 'create') {
      const created = await createJobApi(payload)
      ElMessage.success(`任务 ${created.jobCode} 已创建，${created.isEnabled ? '已加入调度队列' : '当前为停用状态'}`)
    } else if (editingId.value) {
      const updated = await updateJobApi(editingId.value, payload)
      ElMessage.success(`任务 ${updated.jobCode} 已更新`)
    }
    dialogVisible.value = false
    await loadJobs()
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    submitting.value = false
  }
}

/** 表格开关切换启停状态，失败时回滚开关。 */
async function handleToggle(row: JobItem) {
  if (!userStore.can('ops:job:manage') || togglingId.value !== null) return
  togglingId.value = row.id
  try {
    const updated = await toggleJobApi(row.id)
    Object.assign(row, updated)
    ElMessage.success(updated.isEnabled ? `任务已启用，下次执行时间 ${formatDateTime(updated.nextRunAt, true)}` : '任务已停用')
  } catch {
    row.isEnabled = !row.isEnabled
  } finally {
    togglingId.value = null
  }
}

/** 立即触发一次任务（MANUAL），成功后用通知展示真实输出，并刷新任务状态。 */
async function handleTrigger(row: JobItem) {
  if (triggeringId.value !== null) return
  triggeringId.value = row.id
  try {
    const result = await triggerJobApi(row.id)
    Object.assign(row, result.job)
    ElNotification({
      title: `任务“${row.name}”执行成功`,
      message: result.log.outputMessage,
      type: 'success',
      duration: 5000
    })
  } catch {
    // 失败时上次结果已落库，刷新列表显示出 FAILED 状态。
    await loadJobs()
  } finally {
    triggeringId.value = null
  }
}

// ---------- 执行日志抽屉 ----------
const logsVisible = ref(false)
const logsJob = ref<JobItem | null>(null)
const logs = ref<JobLogItem[]>([])
const logsTotal = ref(0)
const logsPage = ref(1)
const logsPageSize = ref(8)
const logsLoading = ref(false)

/** 打开指定任务的执行日志抽屉。 */
function openLogs(row: JobItem) {
  logsJob.value = row
  logsVisible.value = true
  logsPage.value = 1
  void loadLogs()
}

/** 分页加载当前任务的执行日志。 */
async function loadLogs() {
  if (!logsJob.value) return
  logsLoading.value = true
  try {
    const result = await getJobLogsApi(logsJob.value.id, logsPage.value, logsPageSize.value)
    logs.value = result.items
    logsTotal.value = result.total
  } catch {
    logs.value = []
    logsTotal.value = 0
  } finally {
    logsLoading.value = false
  }
}

/** 格式化 Handler 简称，便于表格紧凑展示。 */
function handlerShortName(handlerKey: string): string {
  const found = JOB_HANDLER_OPTIONS.find((item) => item.value === handlerKey)
  if (!found) return handlerKey
  return found.label.split('（')[0]
}

function jobStatusLabel(status: JobItem['lastStatus']): string {
  return JOB_STATUS_LABELS[status]
}

function jobStatusTag(status: JobItem['lastStatus']): TagType {
  return JOB_STATUS_TAG[status]
}

function logStatusLabel(status: JobLogStatus): string {
  return JOB_LOG_STATUS_LABELS[status]
}

function triggerLabel(type: TriggerType): string {
  return TRIGGER_TYPE_LABELS[type]
}

onMounted(() => {
  void loadJobs()
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>任务调度中心</h2>
        <p>轻量级后台调度器每 10 秒轮询启用任务，到期自动执行；支持维护任务配置、启停、立即触发一次并查看每次执行日志。</p>
      </div>
      <div class="page-actions">
        <el-button :loading="loading" @click="loadJobs"><el-icon><Refresh /></el-icon>刷新</el-button>
        <el-button v-if="userStore.can('ops:job:manage')" type="primary" @click="openCreate">
          <el-icon><Plus /></el-icon>新建任务
        </el-button>
      </div>
    </div>

    <div class="panel">
      <div class="panel-head">
        <h3 class="panel-title"><span class="title-bar"></span>调度任务列表<span class="panel-sub">（启用 {{ jobs.filter((j) => j.isEnabled).length }} / 共 {{ jobs.length }} 个）</span></h3>
        <span class="panel-sub">调度轮询周期 10 秒 · 修改间隔后立即按新周期重排下次执行时间</span>
      </div>

      <el-table v-loading="loading" :data="jobs" style="width: 100%" empty-text="暂无定时任务">
        <el-table-column label="任务编号" width="90">
          <template #default="{ row }"><span class="mono job-code">{{ row.jobCode }}</span></template>
        </el-table-column>
        <el-table-column label="任务名称" min-width="164">
          <template #default="{ row }">
            <div class="cell-main">{{ row.name }}</div>
            <div class="cell-sub">{{ row.description || '暂无描述' }}</div>
          </template>
        </el-table-column>
        <el-table-column v-if="!isNarrow" label="任务处理器" min-width="164">
          <template #default="{ row }">
            <div class="handler-name">{{ handlerShortName(row.handlerKey) }}</div>
            <div class="cell-sub mono">{{ row.handlerKey }}</div>
          </template>
        </el-table-column>
        <el-table-column label="执行间隔" width="92">
          <template #default="{ row }">
            <div class="cell-main">{{ formatInterval(row.intervalSeconds) }}</div>
            <div class="cell-sub">{{ row.intervalSeconds }} 秒</div>
          </template>
        </el-table-column>
        <el-table-column label="启用状态" width="84">
          <template #default="{ row }">
            <el-switch
              v-model="row.isEnabled"
              :loading="togglingId === row.id"
              :disabled="!userStore.can('ops:job:manage') || (togglingId !== null && togglingId !== row.id) || triggeringId === row.id"
              inline-prompt
              active-text="启用"
              inactive-text="停用"
              @change="handleToggle(row)"
            />
          </template>
        </el-table-column>
        <el-table-column label="上次执行" width="152">
          <template #default="{ row }">
            <span v-if="row.lastRunAt">{{ formatDateTime(row.lastRunAt, true) }}</span>
            <span v-else class="muted">尚未执行</span>
          </template>
        </el-table-column>
        <el-table-column label="下次执行" width="152">
          <template #default="{ row }">
            <span v-if="row.isEnabled && row.nextRunAt">{{ formatDateTime(row.nextRunAt, true) }}</span>
            <span v-else class="muted">已停用</span>
          </template>
        </el-table-column>
        <el-table-column label="上次结果" width="82">
          <template #default="{ row }">
            <el-tag :type="jobStatusTag(row.lastStatus)" size="small" effect="light">{{ jobStatusLabel(row.lastStatus) }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="操作" width="192">
          <template #default="{ row }">
            <div class="table-actions">
              <el-button
                v-if="userStore.can('ops:job:trigger')"
                link
                type="primary"
                size="small"
                :loading="triggeringId === row.id"
                :disabled="triggeringId !== null && triggeringId !== row.id"
                @click="handleTrigger(row)"
              >
                立即执行
              </el-button>
              <el-button v-if="userStore.can('ops:job:log')" link type="primary" size="small" @click="openLogs(row)">执行日志</el-button>
              <el-button v-if="userStore.can('ops:job:manage')" link type="primary" size="small" @click="openEdit(row)">编辑</el-button>
            </div>
          </template>
        </el-table-column>
      </el-table>
    </div>

    <!-- 调度机制说明 -->
    <section class="info-grid">
      <div class="info-card">
        <div class="info-icon blue"><el-icon :size="20"><Timer /></el-icon></div>
        <div>
          <h4>自动调度</h4>
          <p>后台 JobSchedulerService 每 10 秒轮询启用任务，NextRunAt 到点后自动执行并写入 AUTO 日志，执行完成后按间隔顺延下次时间。</p>
        </div>
      </div>
      <div class="info-card">
        <div class="info-icon orange"><el-icon :size="20"><VideoPlay /></el-icon></div>
        <div>
          <h4>立即触发一次</h4>
          <p>人工触发写入 MANUAL 日志，停用状态的任务也可手动执行用于验证处理器逻辑；同一任务执行期间再次触发会被拒绝，避免并发重入。</p>
        </div>
      </div>
      <div class="info-card">
        <div class="info-icon green"><el-icon :size="20"><CircleCheck /></el-icon></div>
        <div>
          <h4>失败隔离与留痕</h4>
          <p>每次执行的状态、耗时与输出都会持久化到 ops_job_logs；单个处理器异常会被记录为 FAILED，不会中断调度器后续轮询。</p>
        </div>
      </div>
    </section>

    <!-- 新增 / 编辑任务 -->
    <el-dialog v-model="dialogVisible" :title="dialogMode === 'create' ? '新建定时任务' : '编辑定时任务'" width="600px" append-to-body :close-on-click-modal="false">
      <el-form ref="formRef" :model="form" :rules="rules" label-position="top">
        <div v-if="dialogMode === 'edit'" class="job-code-banner">
          <span>任务编号</span>
          <strong class="mono">{{ editingCode }}</strong>
          <span class="banner-tip">任务编号与 Handler 决定执行逻辑，修改配置后下次执行时间将重新计算</span>
        </div>

        <el-form-item label="任务名称" prop="name">
          <el-input v-model="form.name" maxlength="100" show-word-limit placeholder="例如：节点健康巡检" />
        </el-form-item>

        <el-form-item label="任务处理器（Handler）" prop="handlerKey">
          <el-select v-model="form.handlerKey" placeholder="请选择任务处理器" style="width: 100%">
            <el-option v-for="item in JOB_HANDLER_OPTIONS" :key="item.value" :label="item.label" :value="item.value" />
          </el-select>
        </el-form-item>

        <el-form-item label="执行间隔（秒）" prop="intervalSeconds">
          <el-input-number v-model="form.intervalSeconds" :min="10" :max="86400" :step="10" controls-position="right" style="width: 200px" />
          <span class="interval-preview">约 {{ formatInterval(form.intervalSeconds) }} 执行一次</span>
          <div class="preset-row">
            <span class="muted">快捷设置：</span>
            <el-button v-for="preset in intervalPresets" :key="preset.seconds" link type="primary" size="small" @click="applyIntervalPreset(preset.seconds)">
              {{ preset.label }}
            </el-button>
          </div>
        </el-form-item>

        <el-form-item label="启用状态">
          <el-switch v-model="form.isEnabled" active-text="启用（加入调度队列）" inactive-text="停用（仅保留配置）" />
        </el-form-item>

        <el-form-item label="任务描述（选填）">
          <el-input v-model="form.description" type="textarea" :rows="3" maxlength="500" show-word-limit placeholder="说明任务用途、巡检范围或注意事项" />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="dialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="submitting" @click="submitForm">{{ dialogMode === 'create' ? '创建任务' : '保存修改' }}</el-button>
      </template>
    </el-dialog>

    <!-- 执行日志抽屉 -->
    <el-drawer v-model="logsVisible" size="660px" append-to-body :title="logsJob ? `执行日志 · ${logsJob.name}` : '执行日志'">
      <div v-if="logsJob" class="logs-head">
        <div class="logs-meta">
          <span class="mono logs-code">{{ logsJob.jobCode }}</span>
          <el-tag size="small" effect="plain">{{ handlerShortName(logsJob.handlerKey) }}</el-tag>
          <el-tag size="small" effect="plain">间隔 {{ formatInterval(logsJob.intervalSeconds) }}</el-tag>
          <el-tag :type="jobStatusTag(logsJob.lastStatus)" size="small" effect="light">上次结果：{{ jobStatusLabel(logsJob.lastStatus) }}</el-tag>
        </div>
        <div class="logs-desc">{{ logsJob.description || '暂无任务描述' }}</div>
      </div>

      <div v-loading="logsLoading" class="log-list">
        <div v-for="log in logs" :key="log.id" class="log-item" :class="log.status.toLowerCase()">
          <div class="log-top">
            <div class="log-left">
              <span class="log-time">{{ formatDateTime(log.executedAt, true) }}</span>
              <el-tag size="small" :type="log.triggerType === 'AUTO' ? 'primary' : 'warning'" effect="plain">{{ triggerLabel(log.triggerType) }}</el-tag>
              <el-tag size="small" :type="log.status === 'SUCCESS' ? 'success' : 'danger'" effect="light">{{ logStatusLabel(log.status) }}</el-tag>
            </div>
            <span class="log-duration">耗时 {{ formatDuration(log.durationMs) }}</span>
          </div>
          <div class="log-output">{{ log.outputMessage }}</div>
        </div>
        <div v-if="logs.length === 0 && !logsLoading" class="empty-tip">
          <el-icon :size="28"><DocumentRemove /></el-icon>
          <span>该任务尚未产生执行日志，点击“立即执行”可手动触发一次</span>
        </div>
      </div>

      <div class="pager">
        <el-pagination
          v-model:current-page="logsPage"
          v-model:page-size="logsPageSize"
          :total="logsTotal"
          :page-sizes="[8, 16, 32]"
          layout="total, sizes, prev, pager, next"
          background
          small
          @current-change="loadLogs"
          @size-change="() => { logsPage = 1; loadLogs() }"
        />
      </div>
    </el-drawer>
  </div>
</template>

<style scoped>
.job-code {
  color: #1d4ed8;
  font-weight: 700;
}

.handler-name {
  font-size: 13px;
  font-weight: 550;
  color: #1e293b;
}

.job-code-banner {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
  padding: 10px 12px;
  margin-bottom: 16px;
  border-radius: 9px;
  background: #f8fafc;
  border: 1px solid #e8eef6;
  font-size: 12.5px;
  color: #64748b;
}

.job-code-banner strong {
  color: #1d4ed8;
}

.banner-tip {
  color: #94a3b8;
  font-size: 12px;
}

.interval-preview {
  margin-left: 12px;
  font-size: 12.5px;
  color: #64748b;
}

.preset-row {
  width: 100%;
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 2px;
  margin-top: 4px;
  font-size: 12px;
}

.logs-head {
  padding: 14px 16px;
  border-radius: 11px;
  background: linear-gradient(135deg, #f8fafc 0%, #eff6ff 100%);
  border: 1px solid #e0ebfa;
  margin-bottom: 14px;
}

.logs-meta {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
}

.logs-code {
  color: #1d4ed8;
  font-weight: 700;
  margin-right: 2px;
}

.logs-desc {
  margin-top: 8px;
  font-size: 12.5px;
  line-height: 1.6;
  color: #64748b;
}

.log-list {
  display: flex;
  flex-direction: column;
  gap: 10px;
  min-height: 160px;
}

.log-item {
  padding: 12px 14px;
  border-radius: 11px;
  border: 1px solid #e8eef6;
  background: #fff;
  border-left: 3px solid #22c55e;
}

.log-item.failed {
  border-left-color: #ef4444;
  background: #fffafa;
}

.log-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  flex-wrap: wrap;
  margin-bottom: 8px;
}

.log-left {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 7px;
}

.log-time {
  font-size: 12.5px;
  color: #475569;
  font-variant-numeric: tabular-nums;
}

.log-duration {
  font-size: 12px;
  color: #94a3b8;
}

.log-output {
  font-size: 13px;
  line-height: 1.65;
  color: #334155;
  white-space: pre-wrap;
  word-break: break-word;
  background: #f8fafc;
  border-radius: 8px;
  padding: 9px 11px;
}

.log-item.failed .log-output {
  background: #fef2f2;
  color: #b91c1c;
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
.info-icon.orange { background: #fff7ed; color: #ea580c; }
.info-icon.green { background: #ecfdf5; color: #059669; }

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
