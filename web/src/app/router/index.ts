import { createRouter, createWebHistory } from 'vue-router'
import type { RouterHistory } from 'vue-router'

import SystemStatusView from '@/features/system-status/SystemStatusView.vue'
import { createLogger, serializeError } from '@/shared/logging'

import HomeView from '../pages/HomeView.vue'
import NotFoundView from '../pages/NotFoundView.vue'
import RouteErrorView from '../pages/RouteErrorView.vue'

const logger = createLogger('app.router')

export function createAppRouter(
  history: RouterHistory = createWebHistory(import.meta.env.BASE_URL),
) {
  const router = createRouter({
    history,
    routes: [
      { path: '/', name: 'home', component: HomeView },
      { path: '/system-status', name: 'system-status', component: SystemStatusView },
      { path: '/route-error', name: 'route-error', component: RouteErrorView },
      { path: '/:pathMatch(.*)*', name: 'not-found', component: NotFoundView },
    ],
  })

  router.onError((error, to, from) => {
    logger.error('router.error.navigation', {
      error: serializeError(error),
      from: from.fullPath,
      to: to.fullPath,
    })
    if (router.currentRoute.value.name === 'route-error') return
    void router.replace({ name: 'route-error' })
  })

  return router
}
