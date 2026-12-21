import { createRouter, createWebHistory } from 'vue-router'
import type { RouteRecordRaw, RouterHistory } from 'vue-router'

import { validateRouteManifests } from '@/shared/navigation'
import type { FeatureRouteManifest, FeatureRouteRecord } from '@/shared/navigation'
import { createLogger, serializeError } from '@/shared/logging'

const logger = createLogger('app.router')

const appRoutesSource = 'src/app/router/index.ts'

const homeRoute: FeatureRouteRecord = {
  path: '/',
  name: 'home',
  component: () => import('../pages/HomeView.vue'),
  meta: { nav: { label: '首页', order: 0 } },
}

const routeErrorRoute: FeatureRouteRecord = {
  path: '/route-error',
  name: 'route-error',
  component: () => import('../pages/RouteErrorView.vue'),
}

const notFoundRoute: FeatureRouteRecord = {
  path: '/:pathMatch(.*)*',
  name: 'not-found',
  component: () => import('../pages/NotFoundView.vue'),
}

const discoveredManifests = import.meta.glob<unknown>('../../features/*/routes.ts', {
  eager: true,
  import: 'default',
})

function discoveredFeatureManifests(): FeatureRouteManifest[] {
  return Object.entries(discoveredManifests)
    .sort(([left], [right]) => left.localeCompare(right))
    .map(([file, routes]) => ({
      source: `src/${file.replace(/^(\.\.\/)+/, '')}`,
      routes,
    }))
}

export interface CreateAppRouterOptions {
  /** 仅作测试注入覆盖自动发现；默认使用 `import.meta.glob` 的编译期结果。 */
  featureManifests?: FeatureRouteManifest[]
}

function toRouteRecords(manifest: FeatureRouteManifest): FeatureRouteRecord[] {
  if (!Array.isArray(manifest.routes)) {
    throw new Error(`路由清单 ${manifest.source} 必须是数组。`)
  }
  return manifest.routes as FeatureRouteRecord[]
}

export function createAppRouter(
  history: RouterHistory = createWebHistory(import.meta.env.BASE_URL),
  options: CreateAppRouterOptions = {},
) {
  const manifests = options.featureManifests ?? discoveredFeatureManifests()
  if (import.meta.env.DEV || import.meta.env.MODE === 'test') {
    validateRouteManifests([
      { source: appRoutesSource, routes: [homeRoute, routeErrorRoute, notFoundRoute] },
      ...manifests,
    ])
  }

  const routes: RouteRecordRaw[] = [
    homeRoute,
    routeErrorRoute,
    ...manifests.flatMap(toRouteRecords),
    notFoundRoute,
  ]

  const router = createRouter({ history, routes })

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
