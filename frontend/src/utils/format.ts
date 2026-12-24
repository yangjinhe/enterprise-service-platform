// 通用格式化工具：日期、金额、数字与耗时展示。

const pad = (value: number) => String(value).padStart(2, '0')

/** 格式化日期时间为 YYYY-MM-DD HH:mm（可选秒），空值返回占位符。 */
export function formatDateTime(value?: string | null, withSeconds = false): string {
  if (!value) return '—'
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) return '—'
  const base = `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}:${pad(date.getMinutes())}`
  return withSeconds ? `${base}:${pad(date.getSeconds())}` : base
}

/** 仅格式化日期部分为 YYYY-MM-DD。 */
export function formatDate(value?: string | null): string {
  if (!value) return '—'
  const date = new Date(value)
  if (Number.isNaN(date.getTime())) return '—'
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`
}

/** 格式化金额为人民币两位小数。 */
export function formatMoney(value?: number | string | null): string {
  if (value === null || value === undefined || value === '') return '—'
  const num = Number(value)
  if (Number.isNaN(num)) return '—'
  return `¥${num.toLocaleString('zh-CN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`
}

/** 金额紧凑格式：万元以上转为“万”，用于图表坐标轴与 KPI 摘要。 */
export function formatMoneyCompact(value?: number | null): string {
  const num = Number(value ?? 0)
  if (Math.abs(num) >= 100000000) return `¥${(num / 100000000).toFixed(2)}亿`
  if (Math.abs(num) >= 10000) return `¥${(num / 10000).toFixed(1)}万`
  return `¥${num.toLocaleString('zh-CN')}`
}

/** 千分位数字格式。 */
export function formatNumber(value?: number | null): string {
  return Number(value ?? 0).toLocaleString('en-US')
}

/** 格式化毫秒耗时：超过 1000ms 时同时显示秒。 */
export function formatDuration(ms?: number | null): string {
  const value = Number(ms ?? 0)
  if (value >= 1000) return `${(value / 1000).toFixed(2)} s`
  return `${value} ms`
}

/** 把任务间隔秒数转为可读文案。 */
export function formatInterval(seconds: number): string {
  if (seconds >= 3600 && seconds % 3600 === 0) return `${seconds / 3600} 小时`
  if (seconds >= 60 && seconds % 60 === 0) return `${seconds / 60} 分钟`
  return `${seconds} 秒`
}

/** 截断过长文本并追加省略号。 */
export function truncate(value: string | null | undefined, max = 60): string {
  if (!value) return ''
  return value.length > max ? `${value.slice(0, max)}…` : value
}

/** 尝试把 JSON 字符串格式化为缩进文本，失败时原样返回。 */
export function prettyJson(value?: string | null): string {
  if (!value) return '{}'
  try {
    return JSON.stringify(JSON.parse(value), null, 2)
  } catch {
    return value
  }
}
