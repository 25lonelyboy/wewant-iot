import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import ElementPlus from 'element-plus'
import zhCn from 'element-plus/es/locale/lang/zh-cn'
import { createPinia } from 'pinia'
import { createApp, defineComponent, h, nextTick } from 'vue'
import { createMemoryHistory, createRouter, RouterView } from 'vue-router'
import type { RouteRecordRaw, Router } from 'vue-router'

import { clearFailureMessages, platformFailureMessages, setFailureMessages } from '@/shared/failure'
import type { PartialFailureMessages } from '@/shared/failure'
import { clearWebApiClient, createWebApiClient, setWebApiClient } from '@/shared/http'
import type { CurrentAccount, ErrorCode, ProblemDetails, SessionGrant } from '@/shared/http'

export type { CurrentAccount, SessionGrant } from '@/shared/http'

const defaultTraceId = '4bf92f3577b34da6a3ce929d0e0e4736'

const defaultAccount: CurrentAccount = {
  id: '018f5a00-0000-7000-8000-000000000001',
  username: 'operator',
  displayName: '操作员甲',
  status: 'active',
  passwordChangeRequired: false,
}

export interface ProblemResponseOptions {
  title?: string
  detail?: string
  traceId?: string
  errors?: Record<string, string[]>
  headers?: Record<string, string>
}

/** 构造受契约类型约束的 ProblemDetails 响应，供功能与装配测试复用。 */
export function problemResponse(
  status: number,
  code: ErrorCode,
  options: ProblemResponseOptions = {},
): Response {
  const body: ProblemDetails = {
    type: 'about:blank',
    title: options.title ?? 'Error',
    status,
    code,
    traceId: options.traceId ?? defaultTraceId,
  }
  if (options.detail !== undefined) body.detail = options.detail
  if (options.errors !== undefined) body.errors = options.errors
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/problem+json', ...options.headers },
  })
}

export function jsonResponse(
  body: unknown,
  status = 200,
  headers: Record<string, string> = {},
): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json', ...headers },
  })
}

export function textResponse(
  text: string,
  status = 200,
  headers: Record<string, string> = {},
): Response {
  return new Response(text, {
    status,
    headers: { 'content-type': 'text/plain', ...headers },
  })
}

export interface SessionGrantOptions {
  passwordChangeRequired?: boolean
  account?: Partial<CurrentAccount>
}

/** 构造受契约类型约束的 SessionGrant，默认账号与既有测试一致。 */
export function sessionGrant(
  accessToken = 'token-1',
  options: SessionGrantOptions = {},
): SessionGrant {
  const passwordChangeRequired =
    options.passwordChangeRequired ?? options.account?.passwordChangeRequired ?? false
  return {
    accessToken,
    tokenType: 'Bearer',
    accessTokenExpiresAt: '2026-12-18T00:15:00.000Z',
    account: {
      ...defaultAccount,
      ...options.account,
      passwordChangeRequired,
    },
  }
}

export type FakeBackendHandler = (request: Request) => Response | Promise<Response>

export interface FakeBackend {
  fetch: (request: Request) => Promise<Response>
  on(method: string, path: string, handler: FakeBackendHandler): FakeBackend
  requests: Request[]
  requestsTo(pathname: string): Request[]
}

/** 内存假后端：按方法与大写路径匹配，记录请求，未注册路径返回契约内 404。 */
export function createFakeBackend(): FakeBackend {
  const handlers = new Map<string, FakeBackendHandler>()
  const requests: Request[] = []

  const backend: FakeBackend = {
    async fetch(request: Request): Promise<Response> {
      requests.push(request)
      const pathname = new URL(request.url).pathname
      const handler = handlers.get(`${request.method.toUpperCase()} ${pathname}`)
      if (!handler) {
        return problemResponse(404, 'platform.request-rejected', { title: 'Not Found' })
      }
      return handler(request)
    },
    on(method: string, path: string, handler: FakeBackendHandler): FakeBackend {
      handlers.set(`${method.toUpperCase()} ${path}`, handler)
      return backend
    },
    requests,
    requestsTo(pathname: string): Request[] {
      return requests.filter((request) => new URL(request.url).pathname === pathname)
    },
  }

  return backend
}

export interface MountFeatureOptions {
  path?: string
  backend?: FakeBackend
  handle?: (backend: FakeBackend) => void
  failureMessages?: PartialFailureMessages
}

export interface MountedFeature {
  root: HTMLElement
  router: Router
  backend: FakeBackend
  dispose(): void
}

function createFeatureQueryClient(): QueryClient {
  return new QueryClient({
    defaultOptions: {
      queries: {
        retry: false,
        refetchOnWindowFocus: false,
        staleTime: 30_000,
      },
    },
  })
}

/** 只挂传入功能路由的最小壳：无其他功能清单、无认证守卫与布局。 */
export async function mountFeature(
  routes: readonly RouteRecordRaw[],
  options: MountFeatureOptions = {},
): Promise<MountedFeature> {
  const backend = options.backend ?? createFakeBackend()
  options.handle?.(backend)

  const history = createMemoryHistory()
  history.replace(options.path ?? '/')
  const router = createRouter({ history, routes })

  const client = createWebApiClient({ fetch: backend.fetch })
  setWebApiClient(client)
  const failureMessages = options.failureMessages ?? platformFailureMessages
  setFailureMessages(failureMessages)

  const rootComponent = defineComponent({
    name: 'FeatureTestRoot',
    setup: () => () => h(RouterView),
  })
  const app = createApp(rootComponent)
  app.use(createPinia())
  app.use(VueQueryPlugin, { queryClient: createFeatureQueryClient() })
  app.use(ElementPlus, { locale: zhCn })
  app.use(router)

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
    clearWebApiClient(client)
    clearFailureMessages(failureMessages)
    root.remove()
  }

  return { root, router, backend, dispose }
}
