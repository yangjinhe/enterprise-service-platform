import { createRouter, createWebHistory, type RouteRecordRaw } from 'vue-router'
import { useUserStore } from '@/stores/user'

// 路由 meta 扩展：permission 为访问所需权限码，group/title 用于顶栏面包屑。
declare module 'vue-router' {
  interface RouteMeta {
    title?: string
    group?: string
    permission?: string
    public?: boolean
  }
}

const routes: RouteRecordRaw[] = [
  {
    path: '/login',
    name: 'Login',
    component: () => import('@/views/Login.vue'),
    meta: { title: '登录', public: true }
  },
  {
    path: '/',
    component: () => import('@/layout/MainLayout.vue'),
    redirect: '/dashboard',
    children: [
      {
        path: 'dashboard',
        name: 'Dashboard',
        component: () => import('@/views/Dashboard.vue'),
        meta: { title: '综合运行看板', group: '工作台', permission: 'dashboard:view' }
      },
      {
        path: 'documents',
        name: 'Documents',
        component: () => import('@/views/Documents.vue'),
        meta: { title: '业务单据管理', group: '业务核心中心', permission: 'biz:doc:view' }
      },
      {
        path: 'customers',
        name: 'Customers',
        component: () => import('@/views/Customers.vue'),
        meta: { title: '客户管理', group: '业务核心中心', permission: 'biz:customer:view' }
      },
      {
        path: 'orders',
        name: 'Orders',
        component: () => import('@/views/Orders.vue'),
        meta: { title: '订单管理', group: '业务核心中心', permission: 'biz:order:view' }
      },
      {
        path: 'leads',
        name: 'Leads',
        component: () => import('@/views/Leads.vue'),
        meta: { title: '线索管理', group: '业务核心中心', permission: 'biz:lead:view' }
      },
      {
        path: 'opportunities',
        name: 'Opportunities',
        component: () => import('@/views/Opportunities.vue'),
        meta: { title: '商机管理', group: '业务核心中心', permission: 'biz:opportunity:view' }
      },
      {
        path: 'performance',
        name: 'Performance',
        component: () => import('@/views/Performance.vue'),
        meta: { title: '绩效自动核算', group: '业务核心中心', permission: 'perf:view' }
      },
      {
        path: 'analytics',
        name: 'Analytics',
        component: () => import('@/views/Analytics.vue'),
        meta: { title: '业务数据分析', group: '业务核心中心', permission: 'biz:analytics:view' }
      },
      {
        path: 'ops/api-monitor',
        name: 'ApiMonitor',
        component: () => import('@/views/ops/ApiMonitor.vue'),
        meta: { title: 'API 接口监控', group: 'C# 后端服务管理', permission: 'ops:api:view' }
      },
      {
        path: 'ops/nodes',
        name: 'ServiceNodes',
        component: () => import('@/views/ops/ServiceNodes.vue'),
        meta: { title: '服务节点状态', group: 'C# 后端服务管理', permission: 'ops:node:view' }
      },
      {
        path: 'ops/sync-tasks',
        name: 'SyncTasks',
        component: () => import('@/views/ops/SyncTasks.vue'),
        meta: { title: '数据同步任务', group: 'C# 后端服务管理', permission: 'ops:sync:view' }
      },
      {
        path: 'ops/jobs',
        name: 'Jobs',
        component: () => import('@/views/Jobs.vue'),
        meta: { title: '任务调度中心', group: '任务调度', permission: 'ops:job:view' }
      },
      {
        path: 'system/users',
        name: 'SystemUsers',
        component: () => import('@/views/system/Users.vue'),
        meta: { title: '组织与用户', group: '系统管理', permission: 'sys:user:view' }
      },
      {
        path: 'system/roles',
        name: 'SystemRoles',
        component: () => import('@/views/system/Roles.vue'),
        meta: { title: '角色权限配置', group: '系统管理', permission: 'sys:role:view' }
      },
      {
        path: 'system/logs',
        name: 'SystemLogs',
        component: () => import('@/views/system/OperationLogs.vue'),
        meta: { title: '系统操作日志', group: '系统管理', permission: 'sys:log:view' }
      },
      {
        path: '403',
        name: 'Forbidden',
        component: () => import('@/views/Forbidden.vue'),
        meta: { title: '无权限访问', group: '系统' }
      }
    ]
  },
  {
    path: '/:pathMatch(.*)*',
    redirect: '/dashboard'
  }
]

const router = createRouter({
  history: createWebHistory(),
  routes,
  scrollBehavior: () => ({ top: 0 })
})

// 全局路由守卫：登录校验、首次资料拉取与权限码校验；无权限时进入 403 页面。
router.beforeEach(async (to) => {
  document.title = to.meta.title ? `${to.meta.title} · 企业级综合业务服务管理平台` : '企业级综合业务服务管理平台'
  const store = useUserStore()

  if (to.meta.public) {
    if (to.path === '/login' && store.token) return { path: '/dashboard' }
    return true
  }
  if (!store.token) {
    return { path: '/login', query: to.fullPath && to.fullPath !== '/' ? { redirect: to.fullPath } : {} }
  }
  if (!store.profileLoaded) {
    try {
      await store.fetchProfile()
    } catch {
      store.logout()
      return { path: '/login', query: { redirect: to.fullPath } }
    }
  }
  const required = to.meta.permission
  if (required && !store.can(required)) {
    return { path: '/403', query: { from: to.fullPath } }
  }
  return true
})

export default router
