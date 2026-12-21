import type { QueryClient } from '@tanstack/vue-query'
import type { Pinia } from 'pinia'
import type { InjectionKey } from 'vue'
import type { Router } from 'vue-router'

import { useAuthStore } from '@/features/auth/auth-store'
import { resolveLoginTarget, safeRedirect } from '@/features/auth/redirect'
import {
  createAuthMiddleware,
  createLogoutBroadcast,
  createRefreshSerializer,
} from '@/shared/http'
import type { ApiClient } from '@/shared/http'

/** 应用壳向布局提供的会话入口：退出登录与随壳卸载清理。 */
export interface AuthSession {
  logout(): Promise<void>
  dispose(): void
}

export const authSessionKey: InjectionKey<AuthSession> = Symbol('auth-session')

interface AuthSessionDeps {
  pinia: Pinia
  queryClient: QueryClient
  router: Router
  client: ApiClient
}

export function installAuthSession({
  pinia,
  queryClient,
  router,
  client,
}: AuthSessionDeps): AuthSession {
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

  const logout = async (): Promise<void> => {
    await auth.logout()
    logoutBroadcast.broadcast()
    await clearAndRedirect()
  }

  client.use(
    createAuthMiddleware({
      getAccessToken: () => auth.accessToken,
      refresh: () => auth.renewSession(),
      onLogout: () => clearAndRedirect(router.currentRoute.value.fullPath),
      coordination: {
        serializeRefresh: createRefreshSerializer(),
        broadcastLogout: () => logoutBroadcast.broadcast(),
      },
    }),
  )

  const unsubscribe = logoutBroadcast.subscribe(() => {
    void clearAndRedirect(router.currentRoute.value.fullPath)
  })

  const removeGuard = router.beforeEach(async (to) => {
    const authenticated = await auth.ensureSession()
    const forced = authenticated && auth.passwordChangeRequired
    if (to.meta.public) {
      if (to.name === 'login' && authenticated) {
        if (forced) {
          const redirect = safeRedirect(to.query.redirect)
          return redirect
            ? { name: 'change-password', query: { redirect } }
            : { name: 'change-password' }
        }
        return resolveLoginTarget(to.query.redirect)
      }
      return true
    }
    if (!authenticated) {
      return { name: 'login', query: { redirect: to.fullPath } }
    }
    if (forced && to.name !== 'change-password') {
      return { name: 'change-password', query: { redirect: to.fullPath } }
    }
    return true
  })

  return {
    logout,
    dispose() {
      removeGuard()
      unsubscribe()
      logoutBroadcast.close()
    },
  }
}
