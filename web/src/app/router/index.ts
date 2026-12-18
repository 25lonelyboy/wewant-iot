import { createRouter, createWebHistory } from 'vue-router'
import type { RouterHistory } from 'vue-router'

import ChangePasswordView from '@/features/auth/ChangePasswordView.vue'
import LoginView from '@/features/auth/LoginView.vue'
import SystemStatusView from '@/features/system-status/SystemStatusView.vue'
import { createLogger, serializeError } from '@/shared/logging'

import HomeView from '../pages/HomeView.vue'
import NotFoundView from '../pages/NotFoundView.vue'
import RouteErrorView from '../pages/RouteErrorView.vue'

declare module 'vue-router' {
  interface RouteMeta {
    public?: boolean
    standalone?: boolean
  }
}

const logger = createLogger('app.router')

export function createAppRouter(
  history: RouterHistory = createWebHistory(import.meta.env.BASE_URL),
) {
  const router = createRouter({
    history,
    routes: [
      {
        path: '/login',
        name: 'login',
        component: LoginView,
        meta: { public: true, standalone: true },
      },
      { path: '/', name: 'home', component: HomeView },
      {
        path: '/change-password',
        name: 'change-password',
        component: ChangePasswordView,
      },
      { path: '/system-status', name: 'system-status', component: SystemStatusView },
      { path: '/route-error', name: 'route-error', component: RouteErrorView },
      { path: '/:pathMatch(.*)*', name: 'not-found', component: NotFoundView },
    ],
  })

  router.onError((error, to, from) => {
    logger.error('router.navigation.failed', {
      error: serializeError(error),
      from: from.path,
      to: to.path,
    })
    if (router.currentRoute.value.name === 'route-error') return
    void router.replace({ name: 'route-error' })
  })

  return router
}
