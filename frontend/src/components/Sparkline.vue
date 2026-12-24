<script setup lang="ts">
import { computed } from 'vue'

// 轻量 SVG 迷你趋势线：用于 KPI 卡片，避免为一个 100px 小图创建完整 ECharts 实例。
const props = withDefaults(
  defineProps<{
    values: number[]
    color?: string
    width?: number
    height?: number
  }>(),
  { color: '#2563eb', width: 112, height: 42 }
)

// 每次实例生成独立渐变 ID，避免同页多个 Sparkline 的渐变定义互相覆盖。
const gradientId = `spark-${Math.random().toString(36).slice(2, 9)}`
const viewBoxWidth = 100
const viewBoxHeight = 36

const points = computed(() => {
  const values = props.values.length > 0 ? props.values : [0, 0]
  const max = Math.max(...values)
  const min = Math.min(...values)
  const span = max - min || 1
  const stepX = viewBoxWidth / Math.max(1, values.length - 1)
  return values.map((value, index) => {
    const x = index * stepX
    // 顶部和底部各留 4 个单位内边距，避免折线贴边被裁切。
    const y = max === min ? viewBoxHeight / 2 : 4 + (1 - (value - min) / span) * (viewBoxHeight - 8)
    return { x, y }
  })
})

/** 平滑折线路径（二次贝塞尔经过相邻点中点），无数据时保持基线。 */
const linePath = computed(() => {
  const list = points.value
  if (list.length === 0) return ''
  let d = `M ${list[0].x} ${list[0].y}`
  for (let i = 1; i < list.length; i++) {
    const prev = list[i - 1]
    const current = list[i]
    const midX = (prev.x + current.x) / 2
    d += ` Q ${prev.x} ${prev.y} ${midX} ${(prev.y + current.y) / 2} T ${current.x} ${current.y}`
  }
  return d
})

const areaPath = computed(() => {
  const list = points.value
  if (list.length === 0) return ''
  return `${linePath.value} L ${list[list.length - 1].x} ${viewBoxHeight} L ${list[0].x} ${viewBoxHeight} Z`
})

const lastPoint = computed(() => points.value[points.value.length - 1] ?? { x: 0, y: 0 })
</script>

<template>
  <svg :width="width" :height="height" :viewBox="`0 0 ${viewBoxWidth} ${viewBoxHeight}`" preserveAspectRatio="none" aria-hidden="true">
    <defs>
      <linearGradient :id="gradientId" x1="0" y1="0" x2="0" y2="1">
        <stop offset="0%" :stop-color="color" stop-opacity="0.24" />
        <stop offset="100%" :stop-color="color" stop-opacity="0.01" />
      </linearGradient>
    </defs>
    <path :d="areaPath" :fill="`url(#${gradientId})`" />
    <path :d="linePath" fill="none" :stroke="color" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" vector-effect="non-scaling-stroke" />
    <circle :cx="lastPoint.x" :cy="lastPoint.y" r="2.6" :fill="color" stroke="#fff" stroke-width="1.4" />
  </svg>
</template>
