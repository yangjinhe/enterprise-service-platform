<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useNarrowScreen } from '@/composables/useViewport'
import { getOperationLogsApi } from '@/api/system'
import type { OperationLogItem } from '@/types'
import { OPERATION_LOG_MODULES } from '@/utils/labels'
import { formatDateTime, formatDuration, prettyJson } from '@/utils/format'

// 系统操作日志：查询由全局审计过滤器自动记录的写操作（POST/PUT/DELETE），入参摘要已自动脱敏密码字段。
const logs = ref<OperationLogItem[]>([])
// 较窄视口隐藏入参摘要列（行详情对话框可查看完整脱敏 JSON），保证请求、结果与操作列完整显示。
const isNarrow = useNarrowScreen(1440)
const total = ref(0)
const page = ref(1)
const pageSize = ref(10)
const loading = ref(false)
const filters = reactive<{
  username: string
  module: string
  isSuccess: boolean | ''
}>({
  username: '',
  module: '',
  isSuccess: ''
})
const dateRange = ref<string[] | null>([])

const detailVisible = ref(false)
const detail = ref<OperationLogItem | null>(null)

/** 按筛选条件分页加载操作日志。 */
async function loadLogs() {
  loading.value = true
  try {
    const result = await getOperationLogsApi({
      page: page.value,
      pageSize: pageSize.value,
      username: filters.username.trim(),
      module: filters.module,
      isSuccess: filters.isSuccess,
      startDate: dateRange.value?.[0] ?? '',
      endDate: dateRange.value?.[1] ?? ''
    })
    logs.value = result.items
    total.value = result.total
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    loading.value = false
  }
}

function handleSearch() {
  page.value = 1
  void loadLogs()
}

function handleReset() {
  filters.username = ''
  filters.module = ''
  filters.isSuccess = ''
  dateRange.value = []
  page.value = 1
  void loadLogs()
}

/** 打开日志详情对话框。 */
function openDetail(row: OperationLogItem) {
  detail.value = row
  detailVisible.value = true
}

function methodTagType(method: string): 'primary' | 'success' | 'warning' | 'danger' | 'info' {
  switch (method) {
    case 'POST':
      return 'success'
    case 'PUT':
      return 'warning'
    case 'DELETE':
      return 'danger'
    case 'GET':
      return 'primary'
    default:
      return 'info'
  }
}

/** 详情对话框里格式化入参摘要 JSON；非 JSON 文本原样展示。 */
function formatSummary(summary: string | null): string {
  if (!summary) return '（无请求体）'
  return prettyJson(summary)
}

onMounted(() => {
  void loadLogs()
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>系统操作日志</h2>
        <p>全局审计过滤器自动记录所有写操作的操作人、模块、请求路径、脱敏入参、执行结果与耗时；支持按操作人、模块、结果与时间范围筛选。</p>
      </div>
    </div>

    <div class="panel">
      <div class="filter-bar">
        <el-input v-model="filters.username" class="w-160" placeholder="操作人用户名" clearable @keyup.enter="handleSearch">
          <template #prefix><el-icon><User /></el-icon></template>
        </el-input>
        <el-select v-model="filters.module" class="w-160" placeholder="业务模块" clearable>
          <el-option v-for="module in OPERATION_LOG_MODULES" :key="module" :label="module" :value="module" />
        </el-select>
        <el-select v-model="filters.isSuccess" class="w-120" placeholder="执行结果" clearable>
          <el-option label="成功" :value="true" />
          <el-option label="失败" :value="false" />
        </el-select>
        <el-date-picker
          v-model="dateRange"
          type="daterange"
          value-format="YYYY-MM-DD"
          range-separator="至"
          start-placeholder="开始日期"
          end-placeholder="结束日期"
          unlink-panels
          style="width: 260px"
        />
        <el-button type="primary" @click="handleSearch"><el-icon><Search /></el-icon>查询</el-button>
        <el-button @click="handleReset">重置</el-button>
        <div class="grow"></div>
        <span class="muted total-tip">共 {{ total }} 条日志</span>
      </div>
    </div>

    <div class="panel">
      <div class="panel-head">
        <h3 class="panel-title"><span class="title-bar"></span>操作日志列表<span class="panel-sub">（最新操作优先，密码等敏感字段已脱敏为 ***）</span></h3>
      </div>

      <el-table v-loading="loading" :data="logs" style="width: 100%" empty-text="没有符合条件的操作日志">
        <el-table-column label="操作时间" width="158">
          <template #default="{ row }">{{ formatDateTime(row.createdAt, true) }}</template>
        </el-table-column>
        <el-table-column label="操作人" width="90">
          <template #default="{ row }">
            <span class="operator-name">{{ row.username }}</span>
          </template>
        </el-table-column>
        <el-table-column label="模块" width="86">
          <template #default="{ row }"><span class="module-text">{{ row.module }}</span></template>
        </el-table-column>
        <el-table-column prop="action" label="操作" width="110" show-overflow-tooltip />
        <el-table-column label="请求" min-width="220" show-overflow-tooltip>
          <template #default="{ row }">
            <el-tag :type="methodTagType(row.httpMethod)" size="small" effect="light" class="method-tag">{{ row.httpMethod }}</el-tag>
            <span class="mono path-text">{{ row.requestPath }}</span>
          </template>
        </el-table-column>
        <el-table-column v-if="!isNarrow" label="入参摘要" min-width="190" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-if="row.requestSummary" class="mono summary-text">{{ row.requestSummary }}</span>
            <span v-else class="muted">—</span>
          </template>
        </el-table-column>
        <el-table-column label="结果" width="72">
          <template #default="{ row }">
            <el-tag :type="row.isSuccess ? 'success' : 'danger'" size="small" effect="light">{{ row.isSuccess ? '成功' : '失败' }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column label="耗时" width="78" align="right">
          <template #default="{ row }"><span class="duration">{{ formatDuration(row.elapsedMs) }}</span></template>
        </el-table-column>
        <el-table-column label="客户端 IP" width="118">
          <template #default="{ row }"><span class="mono ip-text">{{ row.clientIp || '—' }}</span></template>
        </el-table-column>
        <el-table-column label="操作" width="64">
          <template #default="{ row }">
            <el-button link type="primary" size="small" @click="openDetail(row)">详情</el-button>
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
          @current-change="loadLogs"
          @size-change="() => { page = 1; loadLogs() }"
        />
      </div>
    </div>

    <el-dialog v-model="detailVisible" title="操作日志详情" width="660px" append-to-body>
      <template v-if="detail">
        <el-descriptions :column="2" border size="small" class="log-desc">
          <el-descriptions-item label="操作时间">{{ formatDateTime(detail.createdAt, true) }}</el-descriptions-item>
          <el-descriptions-item label="操作人">{{ detail.username }}{{ detail.userId ? `（ID: ${detail.userId}）` : '（未登录/匿名）' }}</el-descriptions-item>
          <el-descriptions-item label="业务模块">{{ detail.module }}</el-descriptions-item>
          <el-descriptions-item label="操作动作">{{ detail.action }}</el-descriptions-item>
          <el-descriptions-item label="请求方法">
            <el-tag :type="methodTagType(detail.httpMethod)" size="small" effect="light">{{ detail.httpMethod }}</el-tag>
          </el-descriptions-item>
          <el-descriptions-item label="执行耗时">{{ formatDuration(detail.elapsedMs) }}</el-descriptions-item>
          <el-descriptions-item label="请求路径" :span="2"><span class="mono">{{ detail.requestPath }}</span></el-descriptions-item>
          <el-descriptions-item label="客户端 IP">{{ detail.clientIp || '—' }}</el-descriptions-item>
          <el-descriptions-item label="执行结果">
            <el-tag :type="detail.isSuccess ? 'success' : 'danger'" size="small" effect="light">{{ detail.isSuccess ? '成功' : '失败' }}</el-tag>
          </el-descriptions-item>
        </el-descriptions>

        <div v-if="!detail.isSuccess" class="error-banner">
          <el-icon><CircleCloseFilled /></el-icon>
          <div>
            <div class="error-title">失败原因</div>
            <div class="error-text">{{ detail.errorMsg || '未记录错误信息' }}</div>
          </div>
        </div>

        <h4 class="detail-title">请求入参摘要（敏感字段已脱敏）</h4>
        <pre class="json-view">{{ formatSummary(detail.requestSummary) }}</pre>
      </template>
      <template #footer>
        <el-button type="primary" @click="detailVisible = false">关闭</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.total-tip {
  font-size: 12.5px;
}

.operator-name {
  font-weight: 550;
  color: #1e293b;
}

.module-text {
  color: #475569;
}

.method-tag {
  margin-right: 6px;
  vertical-align: 1px;
}

.path-text {
  color: #334155;
}

.summary-text {
  color: #64748b;
  font-size: 12px;
}

.duration {
  font-variant-numeric: tabular-nums;
  color: #475569;
}

.ip-text {
  color: #64748b;
  font-size: 12px;
}

.log-desc {
  margin-bottom: 14px;
}

.error-banner {
  display: flex;
  align-items: flex-start;
  gap: 9px;
  padding: 11px 13px;
  margin-bottom: 14px;
  border-radius: 10px;
  background: #fef2f2;
  border: 1px solid #fecaca;
  color: #b91c1c;
}

.error-banner .el-icon {
  font-size: 18px;
  margin-top: 1px;
  flex-shrink: 0;
}

.error-title {
  font-size: 12.5px;
  font-weight: 650;
  margin-bottom: 3px;
}

.error-text {
  font-size: 12.5px;
  line-height: 1.55;
  word-break: break-word;
}

.detail-title {
  margin: 14px 0 8px;
  font-size: 13.5px;
  font-weight: 650;
  color: #0f172a;
}
</style>
