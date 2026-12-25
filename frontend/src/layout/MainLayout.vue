<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage, ElMessageBox, type FormInstance, type FormRules } from 'element-plus'
import { changePasswordApi } from '@/api/auth'
import { getOverviewApi } from '@/api/dashboard'
import { useUserStore } from '@/stores/user'
import { formatNumber } from '@/utils/format'

// 主布局：深色侧边栏 + 白色顶栏 + 底部技术栈状态栏，根据权限码动态过滤菜单。
interface MenuLeaf {
  path: string
  title: string
  icon: string
  permission: string
}

interface MenuGroup {
  key: string
  title: string
  icon: string
  path?: string
  permission?: string
  children?: MenuLeaf[]
}

const route = useRoute()
const router = useRouter()
const userStore = useUserStore()

const collapsed = ref(localStorage.getItem('esp_sidebar_collapsed') === '1')
const searchText = ref('')
const now = ref(new Date())
const pendingAuditCount = ref(0)
const latencyMs = ref<number | null>(null)
const envLabel = import.meta.env.MODE === 'production' ? 'Production' : 'Development'

let clockTimer: number | undefined
let pollTimer: number | undefined
let healthTimer: number | undefined

const menuGroups: MenuGroup[] = [
  { key: 'home', title: '首页工作台', icon: 'Odometer', path: '/dashboard', permission: 'dashboard:view' },
  {
    key: 'biz',
    title: '业务核心中心',
    icon: 'Briefcase',
    children: [
      { path: '/documents', title: '业务单据管理', icon: 'Document', permission: 'biz:doc:view' },
      { path: '/customers', title: '客户管理', icon: 'OfficeBuilding', permission: 'biz:customer:view' },
      { path: '/orders', title: '订单管理', icon: 'Tickets', permission: 'biz:order:view' },
      { path: '/leads', title: '线索管理', icon: 'Promotion', permission: 'biz:lead:view' },
      { path: '/opportunities', title: '商机管理', icon: 'Opportunity', permission: 'biz:opportunity:view' },
      { path: '/performance', title: '绩效自动核算', icon: 'DataAnalysis', permission: 'perf:view' },
      { path: '/analytics', title: '业务数据分析', icon: 'TrendCharts', permission: 'biz:analytics:view' }
    ]
  },
  {
    key: 'ops',
    title: 'C# 后端服务管理',
    icon: 'Monitor',
    children: [
      { path: '/ops/api-monitor', title: 'API 接口监控', icon: 'Connection', permission: 'ops:api:view' },
      { path: '/ops/nodes', title: '服务节点状态', icon: 'Cpu', permission: 'ops:node:view' },
      { path: '/ops/sync-tasks', title: '数据同步任务', icon: 'Refresh', permission: 'ops:sync:view' }
    ]
  },
  { key: 'jobs', title: '任务调度中心', icon: 'AlarmClock', path: '/ops/jobs', permission: 'ops:job:view' },
  {
    key: 'sys',
    title: '系统管理',
    icon: 'Setting',
    children: [
      { path: '/system/users', title: '组织与用户', icon: 'User', permission: 'sys:user:view' },
      { path: '/system/roles', title: '角色权限配置', icon: 'Lock', permission: 'sys:role:view' },
      { path: '/system/logs', title: '系统操作日志', icon: 'List', permission: 'sys:log:view' }
    ]
  }
]

// 按当前用户权限码过滤菜单；分组下没有任何可见子项时整组隐藏。
const visibleGroups = computed<MenuGroup[]>(() =>
  menuGroups
    .map((group) => {
      if (group.path) return userStore.can(group.permission ?? '') ? group : null
      const children = (group.children ?? []).filter((child) => userStore.can(child.permission))
      return children.length > 0 ? { ...group, children } : null
    })
    .filter((group): group is MenuGroup => group !== null)
)

const clockText = computed(() => {
  const d = now.value
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())} ${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}`
})

const avatarText = computed(() => (userStore.profile?.realName || userStore.profile?.username || 'U').slice(0, 1))
const roleName = computed(() => userStore.profile?.roleName || '系统用户')

/** 折叠/展开侧边栏并记忆状态。 */
function toggleCollapse() {
  collapsed.value = !collapsed.value
  localStorage.setItem('esp_sidebar_collapsed', collapsed.value ? '1' : '0')
}

/** 顶栏全局单据号搜索：回车跳转到业务单据管理并按单号筛选。 */
function handleGlobalSearch() {
  const docNo = searchText.value.trim()
  if (!docNo) return
  if (!userStore.can('biz:doc:view')) {
    ElMessage.warning('当前账号没有查看业务单据的权限')
    return
  }
  void router.push({ path: '/documents', query: { docNo } })
  searchText.value = ''
}

/** 点击铃铛跳转到待审核单据列表。 */
function goPendingAudit() {
  if (!userStore.can('biz:doc:view')) return
  void router.push({ path: '/documents', query: { status: 'PENDING_AUDIT' } })
}

/** 拉取待审核单据数量用于顶栏铃铛角标。 */
async function refreshPendingCount() {
  try {
    const overview = await getOverviewApi()
    pendingAuditCount.value = overview.pendingAuditCount
  } catch {
    // 角标刷新失败不影响主界面，不额外提示。
  }
}

/** 探测后端健康接口并计算真实往返延迟，用于底部状态栏展示。 */
async function pingHealth() {
  const started = performance.now()
  try {
    const response = await fetch('/api/health', { cache: 'no-store' })
    latencyMs.value = response.ok ? Math.max(1, Math.round(performance.now() - started)) : null
  } catch {
    latencyMs.value = null
  }
}

/** 切换浏览器全屏。 */
function toggleFullscreen() {
  if (document.fullscreenElement) {
    void document.exitFullscreen()
  } else {
    void document.documentElement.requestFullscreen?.()
  }
}

// ---------- 修改密码与退出登录 ----------
const passwordDialogVisible = ref(false)
const passwordSubmitting = ref(false)
const passwordFormRef = ref<FormInstance>()
const passwordForm = reactive({ oldPassword: '', newPassword: '', confirmPassword: '' })
const passwordRules: FormRules = {
  oldPassword: [{ required: true, message: '请输入原密码', trigger: 'blur' }],
  newPassword: [
    { required: true, message: '请输入新密码', trigger: 'blur' },
    { min: 6, max: 64, message: '新密码长度需为 6-64 位', trigger: 'blur' }
  ],
  confirmPassword: [
    { required: true, message: '请再次输入新密码', trigger: 'blur' },
    {
      validator: (_rule, value, callback) => {
        if (value !== passwordForm.newPassword) callback(new Error('两次输入的新密码不一致'))
        else callback()
      },
      trigger: 'blur'
    }
  ]
}

function openPasswordDialog() {
  passwordForm.oldPassword = ''
  passwordForm.newPassword = ''
  passwordForm.confirmPassword = ''
  passwordDialogVisible.value = true
}

/** 校验并提交修改密码，成功后清理登录态并要求重新登录。 */
async function submitPassword() {
  if (!passwordFormRef.value) return
  const valid = await passwordFormRef.value.validate().catch(() => false)
  if (!valid) return
  passwordSubmitting.value = true
  try {
    await changePasswordApi({ oldPassword: passwordForm.oldPassword, newPassword: passwordForm.newPassword })
    passwordDialogVisible.value = false
    ElMessage.success('密码修改成功，请使用新密码重新登录')
    userStore.logout()
    await router.replace('/login')
  } catch {
    // 错误提示由 Axios 拦截器处理。
  } finally {
    passwordSubmitting.value = false
  }
}

/** 处理用户下拉菜单命令。 */
function handleUserCommand(command: string) {
  if (command === 'password') {
    openPasswordDialog()
  } else if (command === 'logout') {
    ElMessageBox.confirm('确定要退出当前账号吗？', '退出登录', {
      confirmButtonText: '退出登录',
      cancelButtonText: '取消',
      type: 'warning'
    })
      .then(async () => {
        userStore.logout()
        await router.replace('/login')
        ElMessage.success('已安全退出')
      })
      .catch(() => undefined)
  }
}

// 顶栏全局搜索与单据页筛选联动：若当前已在单据页且仅查询参数变化，页面内 watch 会处理。
watch(
  () => route.path,
  () => {
    if (!route.path.startsWith('/documents')) searchText.value = ''
    // 路由切换后刷新铃铛角标，使审核、提交等操作后的待审核数量尽快同步。
    void refreshPendingCount()
  }
)

onMounted(() => {
  clockTimer = window.setInterval(() => {
    now.value = new Date()
  }, 1000)
  void refreshPendingCount()
  void pingHealth()
  pollTimer = window.setInterval(() => void refreshPendingCount(), 60000)
  healthTimer = window.setInterval(() => void pingHealth(), 30000)
})

onBeforeUnmount(() => {
  if (clockTimer) window.clearInterval(clockTimer)
  if (pollTimer) window.clearInterval(pollTimer)
  if (healthTimer) window.clearInterval(healthTimer)
})
</script>

<template>
  <div class="layout" :class="{ collapsed }">
    <aside class="sidebar">
      <div class="sidebar-brand" @click="router.push('/dashboard')">
        <img src="/favicon.svg" alt="logo" class="brand-logo" />
        <div v-if="!collapsed" class="brand-text">
          <div class="brand-title">企业级综合业务服务管理平台</div>
          <div class="brand-version">Enterprise Platform <span>v1.1.0</span></div>
        </div>
      </div>

      <div class="sidebar-menu">
        <el-menu
          :default-active="route.path"
          :collapse="collapsed"
          :collapse-transition="false"
          router
          class="side-menu"
        >
          <template v-for="group in visibleGroups" :key="group.key">
            <el-menu-item v-if="group.path" :index="group.path">
              <el-icon><component :is="group.icon" /></el-icon>
              <template #title>{{ group.title }}</template>
            </el-menu-item>
            <el-sub-menu v-else :index="group.key">
              <template #title>
                <el-icon><component :is="group.icon" /></el-icon>
                <span>{{ group.title }}</span>
              </template>
              <el-menu-item v-for="child in group.children" :key="child.path" :index="child.path">
                <el-icon><component :is="child.icon" /></el-icon>
                <template #title>{{ child.title }}</template>
              </el-menu-item>
            </el-sub-menu>
          </template>
        </el-menu>
      </div>

      <div v-if="!collapsed" class="sidebar-foot">
        <div class="side-status">
          <span class="status-dot"></span>
          <span>系统服务运行中</span>
        </div>
        <div class="side-foot-text">ASP.NET Core 8.0 · Vue 3 · MySQL 5.7</div>
      </div>
    </aside>

    <div class="workspace">
      <header class="topbar">
        <div class="topbar-left">
          <button type="button" class="icon-btn" :title="collapsed ? '展开侧边栏' : '收起侧边栏'" @click="toggleCollapse">
            <el-icon :size="19"><component :is="collapsed ? 'Expand' : 'Fold'" /></el-icon>
          </button>
          <nav class="breadcrumb" aria-label="面包屑">
            <span class="crumb-link" @click="router.push('/dashboard')">首页</span>
            <template v-if="route.meta.group">
              <el-icon class="crumb-sep"><ArrowRight /></el-icon>
              <span class="crumb-group">{{ route.meta.group }}</span>
            </template>
            <el-icon class="crumb-sep"><ArrowRight /></el-icon>
            <span class="crumb-current">{{ route.meta.title }}</span>
          </nav>
        </div>

        <div class="topbar-right">
          <el-input
            v-model="searchText"
            class="global-search"
            placeholder="搜索单据号，回车直达…"
            clearable
            @keyup.enter="handleGlobalSearch"
          >
            <template #prefix><el-icon><Search /></el-icon></template>
          </el-input>

          <el-tooltip :content="`待审核单据 ${pendingAuditCount} 张，点击查看`" placement="bottom">
            <el-badge :value="pendingAuditCount" :max="99" :hidden="pendingAuditCount === 0" class="bell-badge">
              <button type="button" class="icon-btn" aria-label="待审核单据" @click="goPendingAudit">
                <el-icon :size="18"><Bell /></el-icon>
              </button>
            </el-badge>
          </el-tooltip>

          <div class="clock">
            <el-icon><Clock /></el-icon>
            <span>{{ clockText }}</span>
          </div>

          <el-tooltip content="切换全屏" placement="bottom">
            <button type="button" class="icon-btn hide-sm" aria-label="切换全屏" @click="toggleFullscreen">
              <el-icon :size="17"><FullScreen /></el-icon>
            </button>
          </el-tooltip>

          <el-dropdown trigger="click" @command="handleUserCommand">
            <div class="user-chip">
              <div class="user-avatar">{{ avatarText }}</div>
              <div class="user-meta">
                <div class="user-name">{{ userStore.profile?.realName || '未登录' }}</div>
                <div class="user-role">{{ roleName }}</div>
              </div>
              <el-tag size="small" effect="plain" round class="role-tag">{{ roleName }}</el-tag>
              <el-icon class="user-caret"><ArrowDown /></el-icon>
            </div>
            <template #dropdown>
              <el-dropdown-menu>
                <el-dropdown-item command="password">
                  <el-icon><Key /></el-icon>修改密码
                </el-dropdown-item>
                <el-dropdown-item command="logout" divided>
                  <el-icon><SwitchButton /></el-icon>退出登录
                </el-dropdown-item>
              </el-dropdown-menu>
            </template>
          </el-dropdown>
        </div>
      </header>

      <main class="content">
        <router-view />
      </main>

      <footer class="app-footer">
        <div class="footer-left">
          <span><b>前端框架:</b> Vue 3 + Vite + Element Plus</span>
          <i></i>
          <span><b>后端服务:</b> C# ASP.NET Core 8.0 WebAPI</span>
          <i></i>
          <span><b>数据库:</b> MySQL 5.7</span>
        </div>
        <div class="footer-right">
          <span><b>运行环境:</b> {{ envLabel }}</span>
          <i></i>
          <span class="latency"><span class="latency-dot" :class="{ offline: latencyMs === null }"></span>延迟: {{ latencyMs === null ? '--' : `${latencyMs} ms` }}</span>
          <i></i>
          <span>待审核: {{ formatNumber(pendingAuditCount) }}</span>
        </div>
      </footer>
    </div>

    <el-dialog v-model="passwordDialogVisible" title="修改密码" width="460px" append-to-body :close-on-click-modal="false">
      <el-form ref="passwordFormRef" :model="passwordForm" :rules="passwordRules" label-position="top">
        <el-form-item label="原密码" prop="oldPassword">
          <el-input v-model="passwordForm.oldPassword" type="password" show-password placeholder="请输入当前密码" autocomplete="current-password" />
        </el-form-item>
        <el-form-item label="新密码" prop="newPassword">
          <el-input v-model="passwordForm.newPassword" type="password" show-password placeholder="请输入 6-64 位新密码" autocomplete="new-password" />
        </el-form-item>
        <el-form-item label="确认新密码" prop="confirmPassword">
          <el-input v-model="passwordForm.confirmPassword" type="password" show-password placeholder="请再次输入新密码" autocomplete="new-password" @keyup.enter="submitPassword" />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="passwordDialogVisible = false">取消</el-button>
        <el-button type="primary" :loading="passwordSubmitting" @click="submitPassword">确认修改</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.layout {
  --side-w: var(--esp-sidebar-width);
  min-height: 100vh;
  background: var(--esp-bg);
}

.layout.collapsed {
  --side-w: var(--esp-sidebar-collapsed);
}

/* ---------- 侧边栏 ---------- */
.sidebar {
  position: fixed;
  inset: 0 auto 0 0;
  width: var(--side-w);
  z-index: 30;
  display: flex;
  flex-direction: column;
  background: linear-gradient(180deg, #12203a 0%, #0f1a2f 45%, #0b1526 100%);
  box-shadow: 2px 0 12px rgba(2, 6, 23, 0.14);
  transition: width 0.22s ease;
  overflow: hidden;
}

.sidebar-brand {
  height: var(--esp-header-height);
  display: flex;
  align-items: center;
  gap: 9px;
  padding: 0 14px;
  cursor: pointer;
  border-bottom: 1px solid rgba(148, 163, 184, 0.12);
  flex-shrink: 0;
}

.brand-logo {
  width: 31px;
  height: 31px;
  flex-shrink: 0;
  filter: drop-shadow(0 3px 6px rgba(37, 99, 235, 0.4));
}

.brand-text {
  min-width: 0;
  overflow: hidden;
}

.brand-title {
  font-size: 12.5px;
  font-weight: 650;
  color: #f1f5ff;
  white-space: nowrap;
  letter-spacing: 0.2px;
}

.brand-version {
  margin-top: 2px;
  font-size: 9.5px;
  letter-spacing: 0.3px;
  color: #7f93b3;
  white-space: nowrap;
}

.brand-version span {
  color: #60a5fa;
  font-weight: 600;
}

.collapsed .sidebar-brand {
  justify-content: center;
  padding: 0;
}

.sidebar-menu {
  flex: 1;
  overflow-y: auto;
  overflow-x: hidden;
  padding: 10px 0;
}

.sidebar-menu::-webkit-scrollbar {
  width: 0;
}

.side-menu {
  border-right: none;
  background: transparent;
}

.side-menu:not(.el-menu--collapse) {
  width: 100%;
}

.side-menu :deep(.el-menu-item),
.side-menu :deep(.el-sub-menu__title) {
  height: 43px;
  line-height: 43px;
  margin: 2px 10px;
  padding-left: 14px !important;
  border-radius: 8px;
  color: #a9b7cd;
  font-size: 13.5px;
  font-weight: 450;
  transition: background 0.18s ease, color 0.18s ease;
}

.side-menu :deep(.el-menu-item .el-icon),
.side-menu :deep(.el-sub-menu__title .el-icon) {
  color: #8fa3c2;
  font-size: 17px;
  margin-right: 9px;
  width: 18px;
}

.side-menu :deep(.el-menu-item:hover),
.side-menu :deep(.el-sub-menu__title:hover) {
  background: rgba(148, 163, 184, 0.09);
  color: #f1f5ff;
}

.side-menu :deep(.el-menu-item:hover .el-icon),
.side-menu :deep(.el-sub-menu__title:hover .el-icon) {
  color: #dbeafe;
}

.side-menu :deep(.el-menu-item.is-active) {
  background: linear-gradient(90deg, #2563eb 0%, #3b82f6 100%);
  color: #ffffff;
  font-weight: 600;
  box-shadow: 0 5px 14px rgba(37, 99, 235, 0.32);
}

.side-menu :deep(.el-menu-item.is-active .el-icon) {
  color: #ffffff;
}

.side-menu :deep(.el-sub-menu .el-menu) {
  background: transparent;
}

.side-menu :deep(.el-sub-menu .el-menu-item) {
  padding-left: 40px !important;
  height: 40px;
  line-height: 40px;
  font-size: 13px;
}

.side-menu :deep(.el-sub-menu .el-menu-item .el-icon) {
  font-size: 15px;
  width: 16px;
  margin-right: 8px;
}

.side-menu :deep(.el-sub-menu.is-active > .el-sub-menu__title) {
  color: #e2e8f5;
}

.side-menu :deep(.el-sub-menu.is-active > .el-sub-menu__title .el-icon) {
  color: #93c5fd;
}

/* 折叠状态下 Element Plus 弹出子菜单使用深色主题，避免默认白底割裂 */
.side-menu :deep(.el-menu--popup) {
  background: #13213b;
  border-radius: 10px;
  padding: 6px 0;
  box-shadow: 0 12px 28px rgba(2, 6, 23, 0.35);
}

.side-menu :deep(.el-menu--popup .el-menu-item) {
  color: #cbd5e1;
  margin: 2px 6px;
  border-radius: 6px;
  height: 38px;
  line-height: 38px;
  padding-left: 14px !important;
}

.side-menu :deep(.el-menu--popup .el-menu-item:hover) {
  background: rgba(148, 163, 184, 0.12);
  color: #fff;
}

.side-menu :deep(.el-menu--popup .el-menu-item.is-active) {
  background: #2563eb;
  color: #fff;
}

.collapsed .side-menu :deep(.el-menu-item),
.collapsed .side-menu :deep(.el-sub-menu__title) {
  margin: 3px 9px;
  padding: 0 !important;
  display: flex;
  justify-content: center;
  align-items: center;
}

.collapsed .side-menu :deep(.el-menu-item .el-icon),
.collapsed .side-menu :deep(.el-sub-menu__title .el-icon) {
  margin-right: 0;
  font-size: 18px;
}

.sidebar-foot {
  padding: 14px 16px 16px;
  border-top: 1px solid rgba(148, 163, 184, 0.12);
  flex-shrink: 0;
}

.side-status {
  display: flex;
  align-items: center;
  gap: 7px;
  font-size: 12px;
  color: #b6c5db;
}

.status-dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: #4ade80;
  box-shadow: 0 0 0 3px rgba(74, 222, 128, 0.14);
}

.side-foot-text {
  margin-top: 7px;
  font-size: 10.5px;
  color: #647a9b;
  white-space: nowrap;
}

/* ---------- 主工作区 ---------- */
.workspace {
  margin-left: var(--side-w);
  min-height: 100vh;
  display: flex;
  flex-direction: column;
  transition: margin-left 0.22s ease;
  padding-bottom: var(--esp-footer-height);
}

.topbar {
  position: sticky;
  top: 0;
  z-index: 20;
  height: var(--esp-header-height);
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  padding: 0 20px;
  background: rgba(255, 255, 255, 0.96);
  border-bottom: 1px solid #e8edf4;
  box-shadow: 0 1px 8px rgba(15, 23, 42, 0.035);
  backdrop-filter: blur(10px);
}

.topbar-left {
  display: flex;
  align-items: center;
  gap: 10px;
  min-width: 0;
}

.icon-btn {
  width: 34px;
  height: 34px;
  border-radius: 9px;
  border: 1px solid transparent;
  background: transparent;
  color: #475569;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
  transition: all 0.16s ease;
  flex-shrink: 0;
}

.icon-btn:hover {
  background: #f1f5f9;
  color: #2563eb;
  border-color: #e2e8f0;
}

.breadcrumb {
  display: flex;
  align-items: center;
  gap: 7px;
  font-size: 13px;
  color: #94a3b8;
  white-space: nowrap;
  overflow: hidden;
}

.crumb-link {
  color: #64748b;
  cursor: pointer;
  transition: color 0.16s;
}

.crumb-link:hover {
  color: #2563eb;
}

.crumb-sep {
  font-size: 10px;
  color: #cbd5e1;
}

.crumb-group {
  color: #64748b;
}

.crumb-current {
  color: #1e293b;
  font-weight: 600;
  overflow: hidden;
  text-overflow: ellipsis;
}

.topbar-right {
  display: flex;
  align-items: center;
  gap: 10px;
  flex-shrink: 0;
}

.global-search {
  width: 232px;
}

.global-search :deep(.el-input__wrapper) {
  border-radius: 9px;
  background: #f8fafc;
  box-shadow: 0 0 0 1px #e6ebf2 inset;
  height: 36px;
}

.global-search :deep(.el-input__wrapper.is-focus) {
  background: #fff;
  box-shadow: 0 0 0 1px #60a5fa inset, 0 0 0 3px rgba(37, 99, 235, 0.08);
}

.bell-badge {
  display: inline-flex;
}

.bell-badge :deep(.el-badge__content) {
  top: 4px;
  right: 6px;
  height: 16px;
  line-height: 16px;
  min-width: 16px;
  padding: 0 4px;
  font-size: 10px;
  border: none;
}

.clock {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 0 6px;
  font-size: 12.5px;
  color: #64748b;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
}

.clock .el-icon {
  color: #94a3b8;
}

.user-chip {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 4px 7px 4px 5px;
  border-radius: 10px;
  cursor: pointer;
  transition: background 0.16s;
  outline: none;
}

.user-chip:hover {
  background: #f1f5f9;
}

.user-avatar {
  width: 32px;
  height: 32px;
  border-radius: 50%;
  display: flex;
  align-items: center;
  justify-content: center;
  color: #fff;
  font-size: 13px;
  font-weight: 650;
  background: linear-gradient(135deg, #3b82f6, #1d4ed8);
  box-shadow: 0 3px 8px rgba(37, 99, 235, 0.28);
  flex-shrink: 0;
}

.user-meta {
  line-height: 1.25;
}

.user-name {
  font-size: 13px;
  font-weight: 600;
  color: #1e293b;
  white-space: nowrap;
}

.user-role {
  font-size: 11px;
  color: #94a3b8;
  white-space: nowrap;
}

.role-tag {
  font-size: 11px;
  border-color: #bfdbfe;
  color: #2563eb;
  background: #eff6ff;
}

.user-caret {
  font-size: 12px;
  color: #94a3b8;
}

.content {
  flex: 1;
  padding: 18px 20px 22px;
  max-width: 1760px;
  width: 100%;
  margin: 0 auto;
}

/* ---------- 底部技术栈状态栏 ---------- */
.app-footer {
  position: fixed;
  left: var(--side-w);
  right: 0;
  bottom: 0;
  z-index: 25;
  height: var(--esp-footer-height);
  padding: 0 20px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  background: #ffffff;
  border-top: 1px solid #e6ebf2;
  color: #7b8799;
  font-size: 11.5px;
  white-space: nowrap;
  overflow: hidden;
  transition: left 0.22s ease;
}

.footer-left,
.footer-right {
  display: flex;
  align-items: center;
  gap: 10px;
  overflow: hidden;
}

.footer-left span,
.footer-right span {
  overflow: hidden;
  text-overflow: ellipsis;
}

.app-footer b {
  font-weight: 500;
  color: #64748b;
}

.app-footer i {
  width: 1px;
  height: 11px;
  background: #e2e8f0;
  flex-shrink: 0;
}

.latency {
  display: inline-flex;
  align-items: center;
  gap: 5px;
}

.latency-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: #22c55e;
  flex-shrink: 0;
}

.latency-dot.offline {
  background: #ef4444;
}

@media (max-width: 1400px) {
  .clock {
    display: none;
  }
}

@media (max-width: 1180px) {
  .global-search {
    width: 180px;
  }
  .role-tag,
  .user-meta {
    display: none;
  }
  .footer-left span:nth-of-type(2),
  .footer-left i:nth-of-type(2) {
    display: none;
  }
}

@media (max-width: 860px) {
  .global-search {
    display: none;
  }
  .hide-sm {
    display: none;
  }
  .content {
    padding: 14px;
  }
  .topbar {
    padding: 0 12px;
  }
  .footer-right {
    display: none;
  }
}
</style>
