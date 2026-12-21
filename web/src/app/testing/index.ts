import { nextTick } from 'vue'
import type { App } from 'vue'
import { createMemoryHistory } from 'vue-router'
import type { Router } from 'vue-router'

import { authApiPaths } from '@/features/auth/api'
import type { FeatureRouteManifest } from '@/shared/navigation'
import {
  createFakeBackend,
  jsonResponse,
  problemResponse,
  sessionGrant,
} from '@/shared/testing'
import type { FakeBackend, SessionGrant } from '@/shared/testing'

import { createAppShell } from '../create-app'
import { createAppRouter } from '../router'

export * from '@/shared/testing'

export interface MountAppOptions {
  path?: string
  session?: SessionGrant | false
  backend?: FakeBackend
  handle?: (backend: FakeBackend) => void
  featureManifests?: FeatureRouteManifest[]
}

export interface MountedApp {
  app: App
  root: HTMLElement
  router: Router
  backend: FakeBackend
  dispose(): void
}

/** 挂真实路由与布局的应用壳，经请求适配器注入假后端；默认已登录。 */
export async function mountApp(options: MountAppOptions = {}): Promise<MountedApp> {
  const backend = options.backend ?? createFakeBackend()
  const session = options.session
  backend.on('POST', authApiPaths.refresh, () =>
    session === false
      ? problemResponse(401, 'platform.unauthenticated')
      : jsonResponse(session ?? sessionGrant()),
  )
  options.handle?.(backend)

  const history = createMemoryHistory()
  history.replace(options.path ?? '/')
  const router = createAppRouter(
    history,
    options.featureManifests ? { featureManifests: options.featureManifests } : {},
  )
  const { app } = createAppShell({ router, requestAdapter: { fetch: backend.fetch } })

  const root = document.createElement('div')
  document.body.append(root)
  app.mount(root)
  await router.isReady()
  await nextTick()

  let disposed = false
  const dispose = (): void => {
    if (disposed) return
    disposed = true
    app.unmount()
    root.remove()
  }

  return { app, root, router, backend, dispose }
}
