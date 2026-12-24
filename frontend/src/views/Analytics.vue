<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import type { EChartsOption } from 'echarts'
import { getAnalyticsSummaryApi } from '@/api/analytics'
import BaseChart from '@/components/BaseChart.vue'
import type { AnalyticsSummary } from '@/types'
import { BUSINESS_TYPE_LABELS } from '@/utils/labels'
import { formatMoney, formatMoneyCompact, formatNumber, truncate } from '@/utils/format'

// 业务数据分析：按 7/14/30 天切换，展示 4 个基于真实聚合的图表与关键指标。
const days = ref(14)
const loading = ref(false)
const summary = ref<AnalyticsSummary | null>(null)

const PIE_COLORS = ['#2563eb', '#8b5cf6', '#06b6d4', '#f59e0b', '#10b981', '#ec4899']

/** 加载指定时间维度的分析数据。 */
async function loadSummary() {
  loading.value = true
  try {
    summary.value = await getAnalyticsSummaryApi(days.value)
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    loading.value = false
  }
}

const hasTypeData = computed(() => (summary.value?.typeDistribution.length ?? 0) > 0)
const hasAuditData = computed(() => (summary.value?.approvedCount ?? 0) + (summary.value?.rejectedCount ?? 0) > 0)
const hasTopData = computed(() => (summary.value?.topCustomers.length ?? 0) > 0)

// 图 1：业务类型分布环形图，中心展示单据总量。
const typePieOption = computed<EChartsOption>(() => ({
  color: PIE_COLORS,
  tooltip: {
    trigger: 'item',
    backgroundColor: 'rgba(15, 23, 42, 0.92)',
    borderWidth: 0,
    textStyle: { color: '#f8fafc', fontSize: 12 },
    formatter: '{b}<br/>单据量：{c} 张（{d}%）'
  },
  legend: {
    bottom: 0,
    left: 'center',
    icon: 'circle',
    itemWidth: 8,
    itemHeight: 8,
    itemGap: 16,
    textStyle: { color: '#64748b', fontSize: 12 }
  },
  title: {
    text: formatNumber(summary.value?.totalDocumentCount ?? 0),
    subtext: '单据总量（张）',
    left: 'center',
    top: '34%',
    textStyle: { fontSize: 26, fontWeight: 700, color: '#0f172a' },
    subtextStyle: { fontSize: 12, color: '#94a3b8' },
    itemGap: 4
  },
  series: [
    {
      name: '业务类型',
      type: 'pie',
      radius: ['48%', '67%'],
      center: ['50%', '44%'],
      avoidLabelOverlap: true,
      itemStyle: { borderColor: '#ffffff', borderWidth: 3, borderRadius: 5 },
      label: { show: false },
      labelLine: { show: false },
      emphasis: {
        scale: true,
        scaleSize: 5,
        label: { show: true, formatter: '{b}\n{c} 张', fontSize: 12, fontWeight: 600, color: '#334155', lineHeight: 18 }
      },
      data: (summary.value?.typeDistribution ?? []).map((item) => ({
        name: BUSINESS_TYPE_LABELS[item.type],
        value: item.count
      }))
    }
  ]
}))

// 图 2：订单金额（柱）与单据量（折线）双轴趋势图。
const trendOption = computed<EChartsOption>(() => {
  const points = summary.value?.trend ?? []
  return {
    color: ['#3b82f6', '#f59e0b'],
    tooltip: {
      trigger: 'axis',
      backgroundColor: 'rgba(15, 23, 42, 0.92)',
      borderWidth: 0,
      padding: [10, 14],
      textStyle: { color: '#f8fafc', fontSize: 12 },
      axisPointer: { type: 'shadow', shadowStyle: { color: 'rgba(37, 99, 235, 0.05)' } },
      formatter: (params: any) => {
        const list = Array.isArray(params) ? params : [params]
        const title = list[0]?.axisValueLabel ?? ''
        const lines = list.map((item: any) => {
          const raw = Number(item.value ?? 0)
          const text = item.seriesName === '订单金额' ? formatMoney(raw) : `${formatNumber(raw)} 张`
          return `${item.marker}${item.seriesName}：<b>${text}</b>`
        })
        return `<div style="font-weight:600;margin-bottom:4px">${title}</div>${lines.join('<br/>')}`
      }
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
      data: points.map((item) => item.label),
      axisLine: { lineStyle: { color: '#e2e8f0' } },
      axisTick: { show: false },
      axisLabel: { color: '#94a3b8', fontSize: 11, margin: 12, interval: points.length > 16 ? 2 : 0 }
    },
    yAxis: [
      {
        type: 'value',
        axisLabel: { color: '#94a3b8', fontSize: 11, formatter: (value: number) => formatMoneyCompact(value).replace('¥', '') },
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
        name: '订单金额',
        type: 'bar',
        barMaxWidth: 18,
        data: points.map((item) => Number(item.orderAmount)),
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
              { offset: 1, color: '#bfdbfe' }
            ]
          }
        }
      },
      {
        name: '单据量',
        type: 'line',
        yAxisIndex: 1,
        smooth: true,
        symbol: 'circle',
        symbolSize: 6,
        data: points.map((item) => item.documentCount),
        lineStyle: { width: 2.5, color: '#f59e0b' },
        itemStyle: { color: '#f59e0b', borderColor: '#ffffff', borderWidth: 1.5 }
      }
    ]
  }
})

// 图 3：Top 5 客户成交额横向柱状图（反转让成交额最高的排在最上方）。
const topCustomersOption = computed<EChartsOption>(() => {
  const list = [...(summary.value?.topCustomers ?? [])].reverse()
  return {
    tooltip: {
      trigger: 'axis',
      axisPointer: { type: 'shadow' },
      backgroundColor: 'rgba(15, 23, 42, 0.92)',
      borderWidth: 0,
      padding: [10, 14],
      textStyle: { color: '#f8fafc', fontSize: 12 },
      formatter: (params: any) => {
        const item = Array.isArray(params) ? params[0] : params
        const source = list[item?.dataIndex ?? 0]
        const text = source ? `${source.customerName}<br/>成交额：<b>${formatMoney(source.amount)}</b><br/>已完成订单：${source.orderCount} 笔` : ''
        return text
      }
    },
    grid: { left: 8, right: 78, top: 10, bottom: 6, containLabel: true },
    xAxis: {
      type: 'value',
      axisLabel: { color: '#94a3b8', fontSize: 11, formatter: (value: number) => formatMoneyCompact(value).replace('¥', '') },
      splitLine: { lineStyle: { color: '#eef2f7', type: 'dashed' } }
    },
    yAxis: {
      type: 'category',
      data: list.map((item) => truncate(item.customerName, 10)),
      axisLine: { show: false },
      axisTick: { show: false },
      axisLabel: { color: '#475569', fontSize: 12 }
    },
    series: [
      {
        name: '成交额',
        type: 'bar',
        barWidth: 16,
        data: list.map((item) => Number(item.amount)),
        showBackground: true,
        backgroundStyle: { color: '#f1f5f9', borderRadius: 8 },
        itemStyle: {
          borderRadius: [0, 8, 8, 0],
          color: {
            type: 'linear',
            x: 0,
            y: 0,
            x2: 1,
            y2: 0,
            colorStops: [
              { offset: 0, color: '#8b5cf6' },
              { offset: 1, color: '#3b82f6' }
            ]
          }
        },
        label: {
          show: true,
          position: 'right',
          color: '#475569',
          fontSize: 11.5,
          fontWeight: 600,
          formatter: (params: any) => formatMoneyCompact(Number(params.value ?? 0))
        }
      }
    ]
  }
})

// 图 4：审核结果分布环形图，中心展示通过率。
const auditPieOption = computed<EChartsOption>(() => ({
  color: ['#10b981', '#ef4444'],
  tooltip: {
    trigger: 'item',
    backgroundColor: 'rgba(15, 23, 42, 0.92)',
    borderWidth: 0,
    textStyle: { color: '#f8fafc', fontSize: 12 },
    formatter: '{b}：{c} 次（{d}%）'
  },
  legend: {
    bottom: 0,
    left: 'center',
    icon: 'circle',
    itemWidth: 8,
    itemHeight: 8,
    itemGap: 18,
    textStyle: { color: '#64748b', fontSize: 12 }
  },
  title: {
    text: `${summary.value?.approvalRate ?? 0}%`,
    subtext: '审核通过率',
    left: 'center',
    top: '33%',
    textStyle: { fontSize: 25, fontWeight: 700, color: '#0f172a' },
    subtextStyle: { fontSize: 12, color: '#94a3b8' },
    itemGap: 4
  },
  series: [
    {
      name: '审核结果',
      type: 'pie',
      radius: ['50%', '70%'],
      center: ['50%', '44%'],
      itemStyle: { borderColor: '#ffffff', borderWidth: 3, borderRadius: 5 },
      label: { show: false },
      labelLine: { show: false },
      emphasis: { scale: true, scaleSize: 4 },
      data: [
        { name: '审核通过', value: summary.value?.approvedCount ?? 0 },
        { name: '审核驳回', value: summary.value?.rejectedCount ?? 0 }
      ]
    }
  ]
}))

onMounted(() => {
  void loadSummary()
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h2>业务数据分析</h2>
        <p>基于业务单据与订单表的真实聚合，按时间维度洞察业务结构、成交趋势、重点客户与审批效率。</p>
      </div>
      <div class="page-actions">
        <el-radio-group v-model="days" @change="loadSummary">
          <el-radio-button :value="7">近 7 天</el-radio-button>
          <el-radio-button :value="14">近 14 天</el-radio-button>
          <el-radio-button :value="30">近 30 天</el-radio-button>
        </el-radio-group>
      </div>
    </div>

    <!-- 摘要指标 -->
    <section class="stats-grid">
      <div class="stat-card">
        <div class="stat-icon blue"><el-icon><Document /></el-icon></div>
        <div class="stat-body">
          <div class="stat-label">单据总量</div>
          <div class="stat-value">{{ formatNumber(summary?.totalDocumentCount) }}<small>张</small></div>
          <div class="stat-foot">近 {{ summary?.days ?? days }} 天 · 待审核 {{ summary?.pendingAuditCount ?? 0 }} 张</div>
        </div>
      </div>
      <div class="stat-card">
        <div class="stat-icon green"><el-icon><Wallet /></el-icon></div>
        <div class="stat-body">
          <div class="stat-label">订单总金额</div>
          <div class="stat-value">{{ formatMoneyCompact(summary?.totalOrderAmount) }}</div>
          <div class="stat-foot">近 {{ summary?.days ?? days }} 天有效订单（不含已取消）</div>
        </div>
      </div>
      <div class="stat-card">
        <div class="stat-icon orange"><el-icon><CircleCheck /></el-icon></div>
        <div class="stat-body">
          <div class="stat-label">审核通过率</div>
          <div class="stat-value">{{ summary?.approvalRate ?? 0 }}<small>%</small></div>
          <div class="stat-foot">通过 {{ summary?.approvedCount ?? 0 }} 次 · 驳回 {{ summary?.rejectedCount ?? 0 }} 次</div>
        </div>
      </div>
      <div class="stat-card">
        <div class="stat-icon purple"><el-icon><Timer /></el-icon></div>
        <div class="stat-body">
          <div class="stat-label">平均处理耗时</div>
          <div class="stat-value">{{ summary?.avgProcessHours ?? 0 }}<small>小时</small></div>
          <div class="stat-foot">窗口内办结 {{ summary?.completedDocumentCount ?? 0 }} 张 · 提交至办结</div>
        </div>
      </div>
    </section>

    <section class="chart-grid">
      <!-- 1. 业务类型分布 -->
      <div class="panel chart-card">
        <div class="panel-head">
          <h3 class="panel-title"><span class="title-bar"></span>业务类型分布</h3>
          <span class="panel-sub">按单据数量占比 · {{ summary?.startDate }} 至 {{ summary?.endDate }}</span>
        </div>
        <div class="chart-body">
          <BaseChart v-if="hasTypeData || loading" :option="typePieOption" height="292px" :loading="loading" />
          <div v-else class="empty-tip chart-empty">
            <el-icon :size="28"><PieChart /></el-icon>
            <span>所选时间范围内暂无业务单据</span>
          </div>
        </div>
      </div>

      <!-- 2. 订单金额与单据量趋势 -->
      <div class="panel chart-card">
        <div class="panel-head">
          <h3 class="panel-title"><span class="title-bar"></span>订单金额与单据量趋势</h3>
          <span class="panel-sub">订单金额不含已取消订单</span>
        </div>
        <BaseChart :option="trendOption" height="292px" :loading="loading" />
      </div>

      <!-- 3. Top 5 客户成交额 -->
      <div class="panel chart-card">
        <div class="panel-head">
          <h3 class="panel-title"><span class="title-bar"></span>Top 5 客户成交额</h3>
          <span class="panel-sub">按已完成订单金额聚合</span>
        </div>
        <div class="chart-body">
          <BaseChart v-if="hasTopData || loading" :option="topCustomersOption" height="292px" :loading="loading" />
          <div v-else class="empty-tip chart-empty">
            <el-icon :size="28"><Trophy /></el-icon>
            <span>所选时间范围内暂无已完成订单</span>
          </div>
        </div>
      </div>

      <!-- 4. 审核通过率与平均处理耗时 -->
      <div class="panel chart-card">
        <div class="panel-head">
          <h3 class="panel-title"><span class="title-bar"></span>审核结果与处理效率</h3>
          <span class="panel-sub">通过率 = 通过 /（通过 + 驳回）</span>
        </div>
        <div v-if="hasAuditData || loading" class="audit-layout">
          <div class="audit-chart">
            <BaseChart :option="auditPieOption" height="292px" :loading="loading" />
          </div>
          <div class="audit-stats">
            <div class="efficiency-card">
              <div class="eff-icon"><el-icon :size="19"><Timer /></el-icon></div>
              <div>
                <div class="eff-label">平均处理耗时</div>
                <div class="eff-value">{{ summary?.avgProcessHours ?? 0 }} <small>小时</small></div>
                <div class="eff-sub">从提交审核到确认办结</div>
              </div>
            </div>
            <div class="mini-row">
              <div class="mini-stat">
                <span class="mini-dot green"></span>
                <div>
                  <div class="mini-label">审核通过</div>
                  <div class="mini-value">{{ summary?.approvedCount ?? 0 }} <small>次</small></div>
                </div>
              </div>
              <div class="mini-stat">
                <span class="mini-dot red"></span>
                <div>
                  <div class="mini-label">审核驳回</div>
                  <div class="mini-value">{{ summary?.rejectedCount ?? 0 }} <small>次</small></div>
                </div>
              </div>
            </div>
            <div class="efficiency-note">
              <el-icon><InfoFilled /></el-icon>
              <span>统计口径：审核动作按操作时间归入所选区间；处理耗时按区间内办结单据计算。</span>
            </div>
          </div>
        </div>
        <div v-else class="empty-tip chart-empty">
          <el-icon :size="28"><CircleCheck /></el-icon>
          <span>所选时间范围内暂无审核记录</span>
        </div>
      </div>
    </section>
  </div>
</template>

<style scoped>
.chart-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 16px;
}

.chart-card {
  min-height: 356px;
  min-width: 0;
}

.chart-body {
  min-height: 292px;
}

.chart-empty {
  height: 292px;
}

.audit-layout {
  display: flex;
  align-items: center;
  gap: 8px;
  min-height: 292px;
}

.audit-chart {
  flex: 1.15;
  min-width: 0;
}

.audit-stats {
  flex: 0.85;
  display: flex;
  flex-direction: column;
  gap: 10px;
  padding-right: 4px;
  min-width: 0;
}

.efficiency-card {
  display: flex;
  align-items: center;
  gap: 11px;
  padding: 13px 14px;
  border-radius: 12px;
  background: linear-gradient(135deg, #eff6ff 0%, #f5f3ff 100%);
  border: 1px solid #e0e7ff;
}

.eff-icon {
  width: 38px;
  height: 38px;
  border-radius: 10px;
  display: flex;
  align-items: center;
  justify-content: center;
  background: #ffffff;
  color: #4f46e5;
  flex-shrink: 0;
  box-shadow: 0 4px 10px rgba(79, 70, 229, 0.12);
}

.eff-label {
  font-size: 12px;
  color: #64748b;
}

.eff-value {
  font-size: 22px;
  font-weight: 700;
  color: #0f172a;
  line-height: 1.3;
  font-variant-numeric: tabular-nums;
}

.eff-value small {
  font-size: 12px;
  font-weight: 500;
  color: #64748b;
}

.eff-sub {
  font-size: 11px;
  color: #94a3b8;
  margin-top: 1px;
}

.mini-row {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 10px;
}

.mini-stat {
  display: flex;
  align-items: center;
  gap: 9px;
  padding: 11px 12px;
  border-radius: 10px;
  background: #f8fafc;
  border: 1px solid #eef2f7;
}

.mini-dot {
  width: 9px;
  height: 9px;
  border-radius: 50%;
  flex-shrink: 0;
}

.mini-dot.green {
  background: #10b981;
  box-shadow: 0 0 0 4px rgba(16, 185, 129, 0.12);
}

.mini-dot.red {
  background: #ef4444;
  box-shadow: 0 0 0 4px rgba(239, 68, 68, 0.12);
}

.mini-label {
  font-size: 11.5px;
  color: #64748b;
}

.mini-value {
  font-size: 17px;
  font-weight: 700;
  color: #0f172a;
  line-height: 1.35;
  font-variant-numeric: tabular-nums;
}

.mini-value small {
  font-size: 11px;
  font-weight: 500;
  color: #94a3b8;
}

.efficiency-note {
  display: flex;
  align-items: flex-start;
  gap: 6px;
  font-size: 11.5px;
  line-height: 1.55;
  color: #94a3b8;
  padding: 0 2px;
}

.efficiency-note .el-icon {
  margin-top: 2px;
  flex-shrink: 0;
}

@media (max-width: 1180px) {
  .chart-grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 560px) {
  .audit-layout {
    flex-direction: column;
    align-items: stretch;
  }
  .audit-stats {
    padding: 0 0 6px;
  }
}
</style>
