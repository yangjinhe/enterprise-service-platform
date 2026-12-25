<script setup lang="ts">
import { reactive, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage, type FormInstance, type FormRules } from 'element-plus'
import { useUserStore } from '@/stores/user'

// 企业登录页：左侧品牌介绍，右侧登录表单与三组演示账号快捷填充。
const router = useRouter()
const route = useRoute()
const userStore = useUserStore()

const formRef = ref<FormInstance>()
const loading = ref(false)
const activeAccount = ref('admin')
const form = reactive({
  username: 'admin',
  password: 'Admin@123'
})

const rules: FormRules = {
  username: [{ required: true, message: '请输入用户名', trigger: 'blur' }],
  password: [{ required: true, message: '请输入密码', trigger: 'blur' }]
}

const quickAccounts = [
  { key: 'admin', label: '管理员', username: 'admin', password: 'Admin@123', desc: '全部菜单与操作权限', icon: 'Avatar' },
  { key: 'auditor', label: '审核员', username: 'auditor', password: 'Audit@123', desc: '单据审核与办结', icon: 'Stamp' },
  { key: 'operator', label: '业务员', username: 'operator', password: 'Oper@123', desc: '客户、订单与单据提交', icon: 'UserFilled' }
]

const highlights = [
  { icon: 'DocumentChecked', title: '业务单据审批', desc: '草稿、提交、审核、办结全流程在线留痕' },
  { icon: 'OfficeBuilding', title: '客户与订单联动', desc: '授信额度实时校验，订单完结自动生成结算单' },
  { icon: 'DataLine', title: '全链路可观测', desc: 'API 监控、节点巡检、任务调度真实数据采集' },
  { icon: 'Lock', title: 'RBAC 权限体系', desc: '菜单与按钮级权限控制，角色配置即时生效' }
]

/** 点击测试账号卡片后回填表单，并清除已有校验状态。 */
function fillAccount(account: (typeof quickAccounts)[number]) {
  activeAccount.value = account.key
  form.username = account.username
  form.password = account.password
  formRef.value?.clearValidate()
}

/** 校验表单并登录，成功后跳转到 redirect 指定页面或工作台。 */
async function handleLogin() {
  if (!formRef.value) return
  const valid = await formRef.value.validate().catch(() => false)
  if (!valid) return
  loading.value = true
  try {
    await userStore.login({ username: form.username.trim(), password: form.password })
    ElMessage.success(`登录成功，欢迎回来，${userStore.profile?.realName ?? ''}`)
    const redirect = typeof route.query.redirect === 'string' && route.query.redirect.startsWith('/') && !route.query.redirect.startsWith('/login')
      ? route.query.redirect
      : '/dashboard'
    await router.replace(redirect)
  } catch {
    // 错误提示由 Axios 拦截器统一显示。
  } finally {
    loading.value = false
  }
}
</script>

<template>
  <div class="login-page">
    <section class="login-left">
      <div class="grid-glow" aria-hidden="true"></div>
      <div class="orb orb-one" aria-hidden="true"></div>
      <div class="orb orb-two" aria-hidden="true"></div>

      <div class="left-brand">
        <div class="brand-mark">
          <svg viewBox="0 0 64 64" width="34" height="34" aria-hidden="true">
            <defs>
              <linearGradient id="login-logo" x1="0" y1="0" x2="1" y2="1">
                <stop offset="0" stop-color="#60a5fa" />
                <stop offset="1" stop-color="#2563eb" />
              </linearGradient>
            </defs>
            <path d="M32 4 55 17v30L32 60 9 47V17z" fill="url(#login-logo)" />
            <path d="M22 33.5 29 40l13-15" fill="none" stroke="#fff" stroke-width="4.5" stroke-linecap="round" stroke-linejoin="round" />
          </svg>
        </div>
        <div>
          <div class="brand-name">企业级综合业务服务管理平台</div>
          <div class="brand-en">ENTERPRISE SERVICE PLATFORM</div>
        </div>
      </div>

      <div class="left-main">
        <div class="eyebrow"><span class="pulse"></span> 业务 · 服务 · 数据 一体化管理</div>
        <h1>让业务流转与后端服务<br /><span>在同一个平台上有序运行</span></h1>
        <p class="lead">
          覆盖业务单据审批、客户订单管理、数据分析、API 实时监控、服务节点巡检、任务调度与 RBAC 权限管理，
          所有页面均对接真实 MySQL 数据与后端业务逻辑。
        </p>

        <div class="highlight-grid">
          <div v-for="item in highlights" :key="item.title" class="highlight-item">
            <div class="highlight-icon">
              <el-icon :size="20"><component :is="item.icon" /></el-icon>
            </div>
            <div>
              <div class="highlight-title">{{ item.title }}</div>
              <div class="highlight-desc">{{ item.desc }}</div>
            </div>
          </div>
        </div>
      </div>

      <div class="left-foot">
        <span class="tech-chip">ASP.NET Core 8.0</span>
        <span class="tech-chip">Vue 3 + Element Plus</span>
        <span class="tech-chip">MySQL 5.7</span>
        <span class="tech-chip">JWT + RBAC</span>
      </div>
    </section>

    <section class="login-right">
      <div class="login-card">
        <div class="card-heading">
          <div class="mobile-logo">
            <img src="/favicon.svg" alt="logo" width="34" height="34" />
            <span>企业级综合业务服务管理平台</span>
          </div>
          <h2>欢迎回来</h2>
          <p>请使用系统账号登录，开启今天的业务与服务管理工作</p>
        </div>

        <el-form ref="formRef" :model="form" :rules="rules" label-position="top" size="large" @submit.prevent="handleLogin">
          <el-form-item label="用户名" prop="username">
            <el-input v-model="form.username" placeholder="请输入用户名" autocomplete="username" clearable>
              <template #prefix><el-icon><User /></el-icon></template>
            </el-input>
          </el-form-item>
          <el-form-item label="密码" prop="password">
            <el-input
              v-model="form.password"
              type="password"
              placeholder="请输入密码"
              autocomplete="current-password"
              show-password
              @keyup.enter="handleLogin"
            >
              <template #prefix><el-icon><Lock /></el-icon></template>
            </el-input>
          </el-form-item>
          <el-button type="primary" size="large" class="login-btn" :loading="loading" native-type="submit">
            {{ loading ? '正在登录…' : '登 录' }}
          </el-button>
        </el-form>

        <div class="quick-accounts">
          <div class="quick-title">
            <span class="line"></span>
            <span>快捷填充测试账号</span>
            <span class="line"></span>
          </div>
          <div class="quick-grid">
            <button
              v-for="account in quickAccounts"
              :key="account.key"
              type="button"
              class="quick-item"
              :class="{ active: activeAccount === account.key }"
              @click="fillAccount(account)"
            >
              <span class="quick-icon"><el-icon :size="17"><component :is="account.icon" /></el-icon></span>
              <span class="quick-text">
                <strong>{{ account.label }}</strong>
                <small>{{ account.username }} / {{ account.password }}</small>
              </span>
            </button>
          </div>
          <p class="quick-tip">
            <el-icon><InfoFilled /></el-icon>
            点击账号卡片自动填充，登录后可体验不同角色的菜单与按钮权限差异
          </p>
        </div>
      </div>
      <div class="login-copy">© 2026 Enterprise Service Platform · v1.1.0</div>
    </section>
  </div>
</template>

<style scoped>
.login-page {
  display: flex;
  min-height: 100vh;
  background: #f4f7fb;
}

.login-left {
  position: relative;
  width: 54%;
  min-height: 100vh;
  padding: 40px 56px 36px;
  display: flex;
  flex-direction: column;
  justify-content: space-between;
  overflow: hidden;
  color: #fff;
  background:
    radial-gradient(circle at 12% 10%, rgba(59, 130, 246, 0.35), transparent 36%),
    radial-gradient(circle at 90% 85%, rgba(14, 165, 233, 0.22), transparent 42%),
    linear-gradient(145deg, #0b1a35 0%, #102a56 48%, #0c1e3e 100%);
}

.grid-glow {
  position: absolute;
  inset: 0;
  background-image:
    linear-gradient(rgba(148, 197, 255, 0.07) 1px, transparent 1px),
    linear-gradient(90deg, rgba(148, 197, 255, 0.07) 1px, transparent 1px);
  background-size: 44px 44px;
  mask-image: linear-gradient(to bottom right, rgba(0, 0, 0, 0.9), transparent 80%);
  pointer-events: none;
}

.orb {
  position: absolute;
  border-radius: 50%;
  filter: blur(4px);
  pointer-events: none;
}

.orb-one {
  width: 360px;
  height: 360px;
  right: -130px;
  top: -100px;
  border: 1px solid rgba(147, 197, 253, 0.22);
  box-shadow: 0 0 0 46px rgba(147, 197, 253, 0.045), 0 0 0 92px rgba(147, 197, 253, 0.025);
}

.orb-two {
  width: 240px;
  height: 240px;
  left: -90px;
  bottom: 80px;
  background: radial-gradient(circle, rgba(37, 99, 235, 0.32), transparent 68%);
}

.left-brand {
  position: relative;
  z-index: 1;
  display: flex;
  align-items: center;
  gap: 13px;
}

.brand-mark {
  width: 46px;
  height: 46px;
  border-radius: 13px;
  display: flex;
  align-items: center;
  justify-content: center;
  background: rgba(255, 255, 255, 0.08);
  border: 1px solid rgba(255, 255, 255, 0.14);
  box-shadow: inset 0 1px 0 rgba(255, 255, 255, 0.12);
}

.brand-name {
  font-size: 17px;
  font-weight: 650;
  letter-spacing: 0.5px;
}

.brand-en {
  margin-top: 3px;
  font-size: 10px;
  letter-spacing: 2.2px;
  color: #93b4e6;
}

.left-main {
  position: relative;
  z-index: 1;
  max-width: 610px;
  padding: 26px 0;
}

.eyebrow {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  padding: 6px 13px;
  border-radius: 999px;
  font-size: 12.5px;
  color: #bfdbfe;
  background: rgba(59, 130, 246, 0.16);
  border: 1px solid rgba(147, 197, 253, 0.22);
  margin-bottom: 22px;
}

.pulse {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: #4ade80;
  box-shadow: 0 0 0 4px rgba(74, 222, 128, 0.16);
}

.left-main h1 {
  margin: 0;
  font-size: clamp(30px, 3.2vw, 44px);
  line-height: 1.32;
  font-weight: 700;
  letter-spacing: 0.5px;
}

.left-main h1 span {
  background: linear-gradient(90deg, #93c5fd 0%, #67e8f9 100%);
  -webkit-background-clip: text;
  background-clip: text;
  color: transparent;
}

.lead {
  margin: 20px 0 32px;
  max-width: 560px;
  color: #b6c8e4;
  font-size: 14.5px;
  line-height: 1.85;
}

.highlight-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 14px;
}

.highlight-item {
  display: flex;
  gap: 12px;
  padding: 14px 15px;
  border-radius: 13px;
  background: rgba(255, 255, 255, 0.055);
  border: 1px solid rgba(191, 219, 254, 0.12);
  backdrop-filter: blur(6px);
}

.highlight-icon {
  width: 38px;
  height: 38px;
  flex-shrink: 0;
  border-radius: 10px;
  display: flex;
  align-items: center;
  justify-content: center;
  color: #93c5fd;
  background: rgba(37, 99, 235, 0.26);
}

.highlight-title {
  font-size: 14px;
  font-weight: 600;
  margin-bottom: 4px;
  color: #f1f5ff;
}

.highlight-desc {
  font-size: 12px;
  line-height: 1.55;
  color: #9fb5d6;
}

.left-foot {
  position: relative;
  z-index: 1;
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.tech-chip {
  padding: 5px 11px;
  border-radius: 6px;
  font-size: 11.5px;
  color: #a8c2e8;
  background: rgba(255, 255, 255, 0.05);
  border: 1px solid rgba(148, 197, 255, 0.14);
}

.login-right {
  width: 46%;
  min-height: 100vh;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  padding: 36px 40px 24px;
  background:
    radial-gradient(circle at 80% 12%, rgba(191, 219, 254, 0.45), transparent 32%),
    #f5f8fc;
}

.login-card {
  width: 100%;
  max-width: 430px;
  padding: 34px 34px 26px;
  border-radius: 18px;
  background: #fff;
  border: 1px solid rgba(226, 232, 240, 0.9);
  box-shadow: 0 2px 6px rgba(15, 23, 42, 0.03), 0 24px 54px rgba(30, 64, 175, 0.08);
}

.mobile-logo {
  display: none;
  align-items: center;
  gap: 9px;
  margin-bottom: 22px;
  font-weight: 650;
  color: #0f172a;
}

.card-heading h2 {
  margin: 0;
  font-size: 25px;
  font-weight: 700;
  color: #0f172a;
  letter-spacing: 0.3px;
}

.card-heading p {
  margin: 8px 0 24px;
  color: #64748b;
  font-size: 13px;
  line-height: 1.6;
}

.login-btn {
  width: 100%;
  height: 46px;
  margin-top: 4px;
  font-size: 15px;
  letter-spacing: 3px;
  border-radius: 10px;
  background: linear-gradient(90deg, #2563eb, #1d4ed8);
  border: none;
}

.login-btn:hover {
  background: linear-gradient(90deg, #1d4ed8, #1e40af);
}

.quick-accounts {
  margin-top: 24px;
}

.quick-title {
  display: flex;
  align-items: center;
  gap: 10px;
  font-size: 12px;
  color: #94a3b8;
  white-space: nowrap;
}

.quick-title .line {
  height: 1px;
  flex: 1;
  background: #e8eef6;
}

.quick-grid {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 9px;
  margin-top: 14px;
}

.quick-item {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 7px;
  padding: 11px 10px;
  border-radius: 10px;
  border: 1px solid #e6ebf2;
  background: #fbfcfe;
  cursor: pointer;
  text-align: left;
  transition: all 0.18s ease;
  font-family: inherit;
}

.quick-item:hover {
  border-color: #bfdbfe;
  background: #f5f9ff;
  transform: translateY(-1px);
}

.quick-item.active {
  border-color: #3b82f6;
  background: #eff6ff;
  box-shadow: 0 0 0 2px rgba(37, 99, 235, 0.1);
}

.quick-icon {
  width: 28px;
  height: 28px;
  border-radius: 8px;
  display: flex;
  align-items: center;
  justify-content: center;
  color: #2563eb;
  background: #e0edff;
}

.quick-text {
  display: flex;
  flex-direction: column;
  gap: 3px;
  min-width: 0;
}

.quick-text strong {
  font-size: 13px;
  color: #1e293b;
  font-weight: 600;
}

.quick-text small {
  font-size: 10.5px;
  color: #64748b;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
  max-width: 100%;
}

.quick-tip {
  display: flex;
  align-items: flex-start;
  gap: 6px;
  margin: 12px 0 0;
  font-size: 12px;
  line-height: 1.55;
  color: #94a3b8;
}

.quick-tip .el-icon {
  margin-top: 2px;
  flex-shrink: 0;
}

.login-copy {
  margin-top: 22px;
  font-size: 12px;
  color: #94a3b8;
}

@media (max-width: 1080px) {
  .login-left {
    width: 48%;
    padding: 32px 34px;
  }
  .login-right {
    width: 52%;
    padding: 28px 24px;
  }
  .highlight-grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 820px) {
  .login-left {
    display: none;
  }
  .login-right {
    width: 100%;
    padding: 24px 16px;
  }
  .mobile-logo {
    display: flex;
  }
  .login-card {
    padding: 26px 22px 22px;
  }
}
</style>
