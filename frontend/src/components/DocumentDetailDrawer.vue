<script setup lang="ts">
import { ref, watch } from 'vue'
import { getDocumentApi } from '@/api/documents'
import type { DocumentAction, DocumentItem } from '@/types'
import {
  BUSINESS_TYPE_LABELS,
  DOC_ACTION_LABELS,
  DOC_STATUS_LABELS,
  DOC_STATUS_TAG
} from '@/utils/labels'
import { formatDateTime, formatMoney, prettyJson } from '@/utils/format'

// 单据详情抽屉：打开时按 ID 拉取详情，展示基础信息、JSON 载荷与审批流转时间线。
const props = defineProps<{
  modelValue: boolean
  documentId: number | null
}>()

const emit = defineEmits<{
  (event: 'update:modelValue', value: boolean): void
}>()

const loading = ref(false)
const detail = ref<DocumentItem | null>(null)

/** 加载单据详情；ID 无效时清空展示。 */
async function loadDetail() {
  if (!props.documentId) {
    detail.value = null
    return
  }
  loading.value = true
  try {
    detail.value = await getDocumentApi(props.documentId)
  } catch {
    detail.value = null
  } finally {
    loading.value = false
  }
}

// 每次打开（或打开状态下切换到另一张单据）都重新请求，确保看到最新审批状态。
watch(
  () => [props.modelValue, props.documentId] as const,
  ([open]) => {
    if (open) void loadDetail()
  }
)

/** 审批动作对应的时间线节点颜色。 */
function timelineColor(action: DocumentAction): string {
  switch (action) {
    case 'SUBMIT':
      return '#2563eb'
    case 'APPROVE':
      return '#16a34a'
    case 'REJECT':
      return '#dc2626'
    case 'COMPLETE':
      return '#059669'
    default:
      return '#94a3b8'
  }
}

/** 审批动作对应的时间线节点类型。 */
function timelineType(action: DocumentAction): 'primary' | 'success' | 'danger' {
  if (action === 'REJECT') return 'danger'
  if (action === 'SUBMIT') return 'primary'
  return 'success'
}
</script>

<template>
  <el-drawer
    :model-value="modelValue"
    size="620px"
    title="业务单据详情"
    append-to-body
    @update:model-value="emit('update:modelValue', $event)"
  >
    <div v-loading="loading" class="doc-detail">
      <template v-if="detail">
        <div class="detail-hero">
          <div class="hero-top">
            <span class="hero-no mono">{{ detail.docNo }}</span>
            <el-tag :type="DOC_STATUS_TAG[detail.status]" effect="light" round>{{ DOC_STATUS_LABELS[detail.status] }}</el-tag>
          </div>
          <h3>{{ detail.title }}</h3>
          <div class="hero-meta">
            <span>{{ BUSINESS_TYPE_LABELS[detail.businessType] }}</span>
            <span class="dot">·</span>
            <span>申请人：{{ detail.applicantName }}</span>
            <span class="dot">·</span>
            <span>请求服务：{{ detail.requestService }}</span>
          </div>
        </div>

        <el-descriptions :column="2" border size="small" class="detail-desc">
          <el-descriptions-item label="单据编号">{{ detail.docNo }}</el-descriptions-item>
          <el-descriptions-item label="业务类型">{{ BUSINESS_TYPE_LABELS[detail.businessType] }}</el-descriptions-item>
          <el-descriptions-item label="申请人">{{ detail.applicantName }}</el-descriptions-item>
          <el-descriptions-item label="请求服务">
            <span class="mono">{{ detail.requestService }}</span>
          </el-descriptions-item>
          <el-descriptions-item label="单据金额">{{ detail.amount === null ? '—' : formatMoney(detail.amount) }}</el-descriptions-item>
          <el-descriptions-item label="关联订单">
            <span v-if="detail.refOrderNo" class="mono">{{ detail.refOrderNo }}</span>
            <span v-else class="muted">未关联</span>
          </el-descriptions-item>
          <el-descriptions-item label="提交时间">{{ formatDateTime(detail.submittedAt, true) }}</el-descriptions-item>
          <el-descriptions-item label="最后更新">{{ formatDateTime(detail.updatedAt, true) }}</el-descriptions-item>
        </el-descriptions>

        <h4 class="section-title">JSON 扩展载荷</h4>
        <pre class="json-view">{{ prettyJson(detail.payloadJson) }}</pre>

        <h4 class="section-title">审批流转时间线</h4>
        <el-timeline v-if="detail.audits.length > 0" class="audit-timeline">
          <el-timeline-item
            v-for="audit in detail.audits"
            :key="audit.id"
            :timestamp="formatDateTime(audit.createdAt, true)"
            :type="timelineType(audit.action)"
            :color="timelineColor(audit.action)"
            placement="top"
          >
            <div class="audit-card">
              <div class="audit-head">
                <strong>{{ DOC_ACTION_LABELS[audit.action] }}</strong>
                <span class="audit-operator">{{ audit.operatorName }}</span>
              </div>
              <div class="audit-flow">
                <template v-if="audit.fromStatus">
                  <el-tag size="small" type="info" effect="plain">{{ DOC_STATUS_LABELS[audit.fromStatus] }}</el-tag>
                  <el-icon><Right /></el-icon>
                </template>
                <el-tag size="small" :type="DOC_STATUS_TAG[audit.toStatus]" effect="light">{{ DOC_STATUS_LABELS[audit.toStatus] }}</el-tag>
              </div>
              <p v-if="audit.comment" class="audit-comment">{{ audit.comment }}</p>
            </div>
          </el-timeline-item>
        </el-timeline>
        <div v-else class="empty-tip">
          <el-icon :size="26"><DocumentRemove /></el-icon>
          <span>暂无审批流转记录，草稿提交后会自动留痕</span>
        </div>
      </template>
      <div v-else-if="!loading" class="empty-tip">
        <el-icon :size="28"><Document /></el-icon>
        <span>未找到单据信息</span>
      </div>
    </div>
  </el-drawer>
</template>

<style scoped>
.doc-detail {
  min-height: 240px;
}

.detail-hero {
  padding: 16px 18px;
  border-radius: 12px;
  background: linear-gradient(135deg, #eff6ff 0%, #f8fafc 70%);
  border: 1px solid #dbeafe;
  margin-bottom: 16px;
}

.hero-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 8px;
}

.hero-no {
  color: #1d4ed8;
  font-weight: 700;
  letter-spacing: 0.4px;
}

.detail-hero h3 {
  margin: 0 0 8px;
  font-size: 17px;
  color: #0f172a;
  line-height: 1.45;
}

.hero-meta {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  font-size: 12.5px;
  color: #64748b;
}

.hero-meta .dot {
  color: #cbd5e1;
}

.detail-desc {
  margin-bottom: 18px;
}

.section-title {
  margin: 18px 0 10px;
  font-size: 14px;
  font-weight: 650;
  color: #0f172a;
  display: flex;
  align-items: center;
  gap: 8px;
}

.section-title::before {
  content: '';
  width: 3px;
  height: 13px;
  border-radius: 2px;
  background: var(--esp-primary);
}

.audit-timeline {
  padding-left: 4px;
  margin-top: 14px;
}

.audit-card {
  padding: 10px 14px;
  border-radius: 10px;
  background: #f8fafc;
  border: 1px solid #eef2f7;
}

.audit-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 8px;
  color: #0f172a;
  font-size: 13.5px;
}

.audit-operator {
  font-size: 12.5px;
  color: #64748b;
  font-weight: 400;
}

.audit-flow {
  display: flex;
  align-items: center;
  gap: 6px;
  color: #94a3b8;
}

.audit-comment {
  margin: 8px 0 0;
  font-size: 13px;
  color: #475569;
  line-height: 1.55;
}
</style>
