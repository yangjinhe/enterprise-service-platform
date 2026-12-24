<script setup lang="ts">
import { reactive, ref, watch } from 'vue'
import { ElMessage } from 'element-plus'
import { auditDocumentApi } from '@/api/documents'
import type { DocumentItem } from '@/types'
import { BUSINESS_TYPE_LABELS, DOC_STATUS_LABELS, DOC_STATUS_TAG } from '@/utils/labels'
import { formatMoney } from '@/utils/format'

// 单据审核对话框：支持审核通过（处理中/直接办结）与驳回（必须填写原因）。
const props = defineProps<{
  modelValue: boolean
  document: DocumentItem | null
}>()

const emit = defineEmits<{
  (event: 'update:modelValue', value: boolean): void
  (event: 'success', value: DocumentItem): void
}>()

const form = reactive({
  approve: true,
  comment: '',
  completeDirectly: false
})
const submitting = ref(false)

// 每次打开时重置表单，避免上一次的审核意见串到下一张单据。
watch(
  () => props.modelValue,
  (open) => {
    if (open) {
      form.approve = true
      form.comment = ''
      form.completeDirectly = false
    }
  }
)

/** 校验并提交审核结果。 */
async function handleSubmit() {
  if (!props.document) return
  const comment = form.comment.trim()
  if (!form.approve && !comment) {
    ElMessage.warning('驳回单据时请填写驳回原因')
    return
  }
  submitting.value = true
  try {
    const updated = await auditDocumentApi(props.document.id, {
      approve: form.approve,
      comment: comment || undefined,
      completeDirectly: form.approve && form.completeDirectly
    })
    if (form.approve) {
      ElMessage.success(form.completeDirectly ? '审核通过并已直接办结' : '审核通过，单据进入处理中')
    } else {
      ElMessage.success('单据已驳回')
    }
    emit('success', updated)
    emit('update:modelValue', false)
  } catch {
    // 错误提示由 Axios 拦截器统一弹出，这里仅结束 loading。
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <el-dialog
    :model-value="modelValue"
    title="审核业务单据"
    width="520px"
    append-to-body
    :close-on-click-modal="false"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <template v-if="document">
      <div class="audit-target">
        <div class="target-top">
          <span class="mono target-no">{{ document.docNo }}</span>
          <el-tag :type="DOC_STATUS_TAG[document.status]" size="small">{{ DOC_STATUS_LABELS[document.status] }}</el-tag>
        </div>
        <div class="target-title">{{ document.title }}</div>
        <div class="target-meta">
          <span>{{ BUSINESS_TYPE_LABELS[document.businessType] }}</span>
          <span>申请人：{{ document.applicantName }}</span>
          <span>金额：{{ document.amount === null ? '—' : formatMoney(document.amount) }}</span>
        </div>
      </div>

      <el-form label-position="top">
        <el-form-item label="审核结果" required>
          <el-radio-group v-model="form.approve" class="result-group">
            <el-radio-button :value="true">
              <el-icon><CircleCheck /></el-icon>
              审核通过
            </el-radio-button>
            <el-radio-button :value="false">
              <el-icon><CircleClose /></el-icon>
              驳回
            </el-radio-button>
          </el-radio-group>
        </el-form-item>

        <el-form-item v-if="form.approve">
          <el-checkbox v-model="form.completeDirectly">通过后直接办结（跳过“处理中”阶段，直接完成）</el-checkbox>
        </el-form-item>

        <el-form-item :label="form.approve ? '审核意见（选填）' : '驳回原因'" :required="!form.approve">
          <el-input
            v-model="form.comment"
            type="textarea"
            :rows="4"
            maxlength="500"
            show-word-limit
            :placeholder="form.approve ? '例如：资料齐全，同意办理' : '请说明驳回原因，便于申请人修改后重新提交'"
          />
        </el-form-item>
      </el-form>
    </template>

    <template #footer>
      <el-button @click="emit('update:modelValue', false)">取消</el-button>
      <el-button :type="form.approve ? 'primary' : 'danger'" :loading="submitting" @click="handleSubmit">
        {{ form.approve ? (form.completeDirectly ? '通过并办结' : '确认通过') : '确认驳回' }}
      </el-button>
    </template>
  </el-dialog>
</template>

<style scoped>
.audit-target {
  padding: 14px 16px;
  margin-bottom: 16px;
  border-radius: 10px;
  background: #f8fafc;
  border: 1px solid #e8eef6;
}

.target-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 6px;
}

.target-no {
  color: #1d4ed8;
  font-weight: 700;
}

.target-title {
  font-size: 15px;
  font-weight: 600;
  color: #0f172a;
  margin-bottom: 6px;
  line-height: 1.45;
}

.target-meta {
  display: flex;
  flex-wrap: wrap;
  gap: 14px;
  font-size: 12.5px;
  color: #64748b;
}

.result-group :deep(.el-radio-button__inner) {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 9px 20px;
}
</style>
