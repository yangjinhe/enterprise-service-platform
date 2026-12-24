import { onBeforeUnmount, onMounted, ref, type Ref } from 'vue'

/**
 * 响应式宽度判断：视口宽度小于 maxWidth 时返回 true，用于在较窄屏幕上隐藏次要表格列，保证主操作列不被挤出视口。
 */
export function useNarrowScreen(maxWidth = 1440): Ref<boolean> {
  const isNarrow = ref(typeof window !== 'undefined' ? window.innerWidth < maxWidth : false)

  const update = () => {
    isNarrow.value = window.innerWidth < maxWidth
  }

  onMounted(() => window.addEventListener('resize', update))
  onBeforeUnmount(() => window.removeEventListener('resize', update))
  return isNarrow
}
