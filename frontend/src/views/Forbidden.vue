<script setup lang="ts">
import { useRoute, useRouter } from 'vue-router'
import { useUserStore } from '@/stores/user'

// 403 无权限页面：展示当前账号角色与目标地址，引导返回工作台。
const route = useRoute()
const router = useRouter()
const userStore = useUserStore()

const from = typeof route.query.from === 'string' ? route.query.from : ''
</script>

<template>
  <div class="forbidden page">
    <div class="panel forbidden-card">
      <div class="forbidden-icon">
        <el-icon :size="42"><Lock /></el-icon>
      </div>
      <div class="code">403</div>
      <h2>无权限访问该页面</h2>
      <p>
        当前账号 <strong>{{ userStore.profile?.realName }}（{{ userStore.profile?.username }}）</strong>
        的角色为 <el-tag size="small" effect="plain" round>{{ userStore.profile?.roleName }}</el-tag>，尚未被授予访问此功能所需的权限。
      </p>
      <p v-if="from" class="from-path">请求地址：<span class="mono">{{ from }}</span></p>
      <p class="hint">如需访问，请联系超级管理员在「系统管理 → 角色权限配置」中为对应角色分配权限；权限保存后立即生效。</p>
      <div class="forbidden-actions">
        <el-button type="primary" @click="router.replace('/dashboard')"><el-icon><HomeFilled /></el-icon>返回工作台</el-button>
        <el-button @click="router.back()">返回上一页</el-button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.forbidden {
  align-items: center;
  justify-content: center;
  min-height: calc(100vh - 160px);
}

.forbidden-card {
  width: 100%;
  max-width: 620px;
  padding: 40px 36px 34px;
  text-align: center;
  background:
    radial-gradient(circle at 50% 0%, rgba(239, 246, 255, 0.95), transparent 56%),
    #ffffff;
}

.forbidden-icon {
  width: 78px;
  height: 78px;
  margin: 0 auto 12px;
  border-radius: 22px;
  display: flex;
  align-items: center;
  justify-content: center;
  color: #2563eb;
  background: #eff6ff;
  border: 1px solid #dbeafe;
  box-shadow: 0 10px 24px rgba(37, 99, 235, 0.12);
}

.code {
  font-size: 46px;
  font-weight: 800;
  line-height: 1.1;
  letter-spacing: 2px;
  background: linear-gradient(90deg, #1d4ed8, #60a5fa);
  -webkit-background-clip: text;
  background-clip: text;
  color: transparent;
}

.forbidden-card h2 {
  margin: 10px 0 12px;
  font-size: 21px;
  color: #0f172a;
}

.forbidden-card p {
  margin: 8px auto;
  max-width: 500px;
  font-size: 13.5px;
  line-height: 1.8;
  color: #64748b;
}

.forbidden-card p strong {
  color: #334155;
  font-weight: 600;
}

.from-path {
  padding: 7px 12px;
  border-radius: 8px;
  background: #f8fafc;
  border: 1px solid #eef2f7;
  display: inline-block;
}

.hint {
  color: #94a3b8;
  font-size: 12.5px;
}

.forbidden-actions {
  display: flex;
  justify-content: center;
  gap: 10px;
  margin-top: 22px;
}
</style>
