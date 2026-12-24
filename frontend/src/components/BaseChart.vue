<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import * as echarts from 'echarts'
import type { EChartsOption } from 'echarts'

// 通用 ECharts 容器：统一初始化、响应式重绘、容器尺寸监听与销毁逻辑。
const props = withDefaults(
  defineProps<{
    option: EChartsOption
    height?: string
    loading?: boolean
  }>(),
  { height: '300px', loading: false }
)

const container = ref<HTMLDivElement | null>(null)
let chart: echarts.ECharts | null = null
let resizeObserver: ResizeObserver | null = null

/** 用最新 option 全量重绘（notMerge=true 防止切换时间维度后残留旧系列）。 */
function renderChart() {
  if (!chart) return
  chart.setOption(props.option, true)
  if (props.loading) {
    chart.showLoading('default', { text: '加载中…', color: '#2563eb', textColor: '#64748b', maskColor: 'rgba(255,255,255,0.7)' })
  } else {
    chart.hideLoading()
  }
}

onMounted(() => {
  if (!container.value) return
  chart = echarts.init(container.value)
  renderChart()
  resizeObserver = new ResizeObserver(() => chart?.resize())
  resizeObserver.observe(container.value)
})

watch(() => props.option, renderChart, { deep: true })
watch(
  () => props.loading,
  (value) => {
    if (!chart) return
    if (value) {
      chart.showLoading('default', { text: '加载中…', color: '#2563eb', textColor: '#64748b', maskColor: 'rgba(255,255,255,0.7)' })
    } else {
      chart.hideLoading()
    }
  }
)

onBeforeUnmount(() => {
  resizeObserver?.disconnect()
  resizeObserver = null
  chart?.dispose()
  chart = null
})
</script>

<template>
  <div ref="container" :style="{ width: '100%', height }" />
</template>
