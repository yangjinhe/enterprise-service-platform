import { defineStore } from 'pinia'
import { getProfileApi, loginApi } from '@/api/auth'
import type { LoginResponse, UserProfile } from '@/types'
import { PROFILE_KEY, TOKEN_KEY } from '@/utils/storage'

/** 从 localStorage 读取缓存的用户资料，用于首屏渲染，最终以 /auth/profile 返回为准。 */
function readCachedProfile(): UserProfile | null {
  try {
    const raw = localStorage.getItem(PROFILE_KEY)
    return raw ? (JSON.parse(raw) as UserProfile) : null
  } catch {
    return null
  }
}

interface UserState {
  token: string
  profile: UserProfile | null
  profileLoaded: boolean
}

/** 用户登录态与权限码 Store：token 持久化到 localStorage，权限判断统一走 can()。 */
export const useUserStore = defineStore('user', {
  state: (): UserState => ({
    token: localStorage.getItem(TOKEN_KEY) || '',
    profile: readCachedProfile(),
    profileLoaded: false
  }),

  getters: {
    isLoggedIn: (state): boolean => Boolean(state.token),
    permissions: (state): string[] => state.profile?.permissions ?? [],
    /** 返回权限判断函数，用于模板与路由守卫中检查权限码。 */
    can: (state) => (code: string): boolean => state.profile?.permissions.includes(code) ?? false
  },

  actions: {
    /** 缓存用户资料到状态与 localStorage。 */
    setProfile(profile: UserProfile) {
      this.profile = profile
      localStorage.setItem(PROFILE_KEY, JSON.stringify(profile))
    },

    /** 调用登录接口，保存 token 与登录响应中的用户资料。 */
    async login(payload: { username: string; password: string }): Promise<LoginResponse> {
      const result = await loginApi(payload)
      this.token = result.token
      localStorage.setItem(TOKEN_KEY, result.token)
      this.setProfile(result.user)
      this.profileLoaded = true
      return result
    },

    /** 拉取最新用户资料与权限码，刷新缓存。 */
    async fetchProfile(): Promise<UserProfile | null> {
      if (!this.token) return null
      const profile = await getProfileApi()
      this.setProfile(profile)
      this.profileLoaded = true
      return profile
    },

    /** 清理登录态与本地缓存。 */
    logout() {
      this.token = ''
      this.profile = null
      this.profileLoaded = false
      localStorage.removeItem(TOKEN_KEY)
      localStorage.removeItem(PROFILE_KEY)
    }
  }
})
