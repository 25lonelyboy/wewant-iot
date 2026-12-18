import type { QueryClient } from '@tanstack/vue-query'
import type { Pinia } from 'pinia'
import type { Router } from 'vue-router'

import { useAuthStore } from '@/features/auth/auth-store'
import { safeRedirect } from '@/features/auth/redirect'
import { configureAuthSession, createLogoutBroadcast, createRefreshSerializer } from '@/shared/http'

interface AuthSessionDeps {
  pinia: Pinia
  queryClient: QueryClient
  router: Router
}

let activeLogout: (() => Promise<void>) | undefined

/** 头部退出登录入口：调用登出接口并完成本地会话、查询缓存与跳转清理。 */
export async function logoutActiveSession(): Promise<void> {
  await activeLogout?.()
}

export function installAuthSession({ pinia, queryClient, router }: AuthSessionDeps) {
  const auth = useAuthStore(pinia)
  const logoutBroadcast = createLogoutBroadcast()

  const clearAndRedirect = async (redirect?: string): Promise<void> => {
    auth.clearSession()
    queryClient.clear()
    if (router.currentRoute.value.name === 'login') return
    await router.replace(
      redirect ? { name: 'login', query: { redirect } } : { name: 'login' },
    )
  }

  const logoutCurrentTab = async (): Promise<void> => {
    await auth.logout()
    logoutBroadcast.broadcast()
    queryClient.clear()
    if (router.currentRoute.value.name === 'login') return
    await router.replace({ name: 'login' })
  }
  activeLogout = logoutCurrentTab

  configureAuthSession({
    getAccessToken: () => auth.accessToken,
    refresh: () => auth.renewSession(),
    onLogout: () => clearAndRedirect(router.currentRoute.value.fullPath),
    coordination: {
      serializeRefresh: createRefreshSerializer(),
      broadcastLogout: () => logoutBroadcast.broadcast(),
    },
  })

  const unsubscribe = logoutBroadcast.subscribe(() => {
    void clearAndRedirect(router.currentRoute.value.fullPath)
  })

  router.beforeEach(async (to) => {
    const authenticated = await auth.ensureSession()
    if (to.meta.public) {
      if (to.name === 'login' && authenticated) {
        const target = safeRedirect(to.query.redirect)
        return target ?? { name: 'home' }
      }
      return true
    }
    if (!authenticated) {
      return { name: 'login', query: { redirect: to.fullPath } }
    }
    return true
  })

  return {
    dispose() {
      unsubscribe()
      logoutBroadcast.close()
      configureAuthSession(undefined)
      if (activeLogout === logoutCurrentTab) activeLogout = undefined
    },
  }
}
