import type { Middleware } from 'openapi-fetch'

import type { paths } from './schema'

/**
 * 鉴权中间件工厂：令牌注入、401 单飞刷新与重试一次，供 Web 与未来移动端各自装配。
 *
 * 公开面与中间件顺序（半单向，ADR-0025）：onRequest 按注册顺序执行（内置头注入
 * getHeaders → 本中间件 → 其他调用方中间件）；onResponse 按注册逆序执行（其他中间件 →
 * 本中间件 → 内置头注入），因此后注册的中间件会先看到 401。本中间件在 onRequest 注入
 * Bearer 并保存重试基线；onResponse 收到 401 时在包内单飞刷新后直接重发原始请求一次，
 * 重发不再次经过中间件链，因此不会递归刷新。包不依赖 Vue 或浏览器专属存储：令牌读取、
 * 刷新调用与登出回调由应用注入；跨标签刷新串行与登出广播通过 AuthCoordination 注入
 * （Web 以 Web Locks 与 BroadcastChannel 实现）。
 *
 * 行为约定：
 * - 仅对本中间件注入 Bearer 的请求处理 401；未携带令牌或调用方显式设置 Authorization
 *   的请求由调用方管理，不注入、不刷新、不重试，避免已清理会话被反复登出。
 * - `/api/v1/auth/` 下的端点强制 `credentials: include`；login、refresh、logout 是匿名
 *   认证端点，不加 Bearer 也不建立重试基线，刷新端点因此不会触发递归刷新。认证端点字面量
 *   由生成契约类型 paths 约束，后端路由变化会使类型检查失败。
 * - 并发 401 共享一次刷新；刷新进入跨标签串行区后先重读令牌，若已被其他请求或标签轮换
 *   则直接用它重试，不再调用刷新；刷新失败调用 onLogout 与 broadcastLogout 各一次并返回原 401。
 */

/** 读取当前内存 access 令牌；无会话时返回空值。每次请求前调用。 */
export type AccessTokenProvider = () => string | null | undefined | Promise<string | null | undefined>

/** 执行一次刷新（调用刷新端点并更新令牌存储）；返回是否已续期，false 或抛错视为失败。 */
export type AuthRefreshHandler = () => Promise<boolean>

/** 刷新失败时通知应用层清理会话（内存令牌、状态与查询缓存等），随后原 401 响应原样返回。 */
export type AuthLogoutHandler = () => void | Promise<void>

/** 跨标签刷新串行化抽象；缺省直接执行任务，Web 注入 Web Locks 实现。 */
export type RefreshSerializer = <T>(task: () => Promise<T>) => Promise<T>

/**
 * 跨标签协调注入点：包不感知 Web Locks 或 BroadcastChannel。
 * Web 以 Web Locks 实现刷新串行、以 BroadcastChannel 实现登出广播，并在应用装配处
 * 订阅其他标签的登出通知完成本地清理；移动端可不注入。
 */
export interface AuthCoordination {
  /** 串行执行刷新任务，确保跨标签同一时刻只有一个刷新请求。 */
  serializeRefresh?: RefreshSerializer
  /** 刷新失败并完成本地 onLogout 后广播登出，供其他标签清理会话。 */
  broadcastLogout?: () => void | Promise<void>
}

export interface AuthMiddlewareOptions {
  getAccessToken: AccessTokenProvider
  refresh: AuthRefreshHandler
  onLogout: AuthLogoutHandler
  coordination?: AuthCoordination
}

const AUTH_NAMESPACE_PREFIX = '/api/v1/auth/'
const ANONYMOUS_AUTH_ENDPOINTS = [
  '/api/v1/auth/login',
  '/api/v1/auth/refresh',
  '/api/v1/auth/logout',
] as const satisfies readonly (keyof paths)[]

type PendingRequest = {
  retryBase: Request
  accessToken: string
}

type RefreshOutcome = { ok: true; token: string } | { ok: false }

/** 创建鉴权中间件并经 ApiClient.use 注册；一个客户端实例配一个中间件实例，内部持有单飞刷新状态与重试基线。 */
export function createAuthMiddleware(options: AuthMiddlewareOptions): Middleware {
  const { getAccessToken, refresh, onLogout, coordination } = options
  const serializeRefresh = coordination?.serializeRefresh ?? runDirectly
  const pending = new Map<string, PendingRequest>()
  let inflightRefresh: Promise<RefreshOutcome> | null = null

  const notifyLogout = async (): Promise<void> => {
    try {
      await onLogout()
    } catch {
      // 本地清理失败不阻止登出广播与原 401 响应返回。
    }
    try {
      await coordination?.broadcastLogout?.()
    } catch {
      // 跨标签广播失败不阻止原 401 响应返回。
    }
  }

  const renewToken = (failedToken: string): Promise<RefreshOutcome> => {
    if (!inflightRefresh) {
      const attempt = (async (): Promise<RefreshOutcome> => {
        try {
          return await serializeRefresh(async () => {
            const current = normalizeToken(await getAccessToken())
            if (current && current !== failedToken) return { ok: true, token: current }
            const renewed = await refresh()
            if (!renewed) return { ok: false }
            const token = normalizeToken(await getAccessToken())
            return token ? { ok: true, token } : { ok: false }
          })
        } catch {
          return { ok: false }
        }
      })()
      inflightRefresh = attempt
        .then(async (outcome) => {
          if (!outcome.ok) await notifyLogout()
          return outcome
        })
        .finally(() => {
          inflightRefresh = null
        })
    }
    return inflightRefresh
  }

  return {
    async onRequest({ request, id }) {
      const pathname = pathnameOf(request.url)
      const callerProvidedAuthorization = request.headers.has('authorization')

      const init: RequestInit = {}
      let changed = false
      let injectedToken: string | undefined

      if (!callerProvidedAuthorization && !isAnonymousAuthEndpoint(pathname)) {
        const token = normalizeToken(await getAccessToken())
        if (token) {
          const headers = new Headers(request.headers)
          headers.set('authorization', `Bearer ${token}`)
          init.headers = headers
          injectedToken = token
          changed = true
        }
      }

      if (isAuthEndpoint(pathname) && request.credentials !== 'include') {
        init.credentials = 'include'
        changed = true
      }

      const next = changed ? new Request(request, init) : request
      if (injectedToken) {
        pending.set(id, { retryBase: next.clone(), accessToken: injectedToken })
      }
      return changed ? next : undefined
    },

    async onResponse({ request, response, options, id }) {
      const entry = pending.get(id)
      pending.delete(id)
      if (response.status !== 401 || !entry) return

      const tokenNow = normalizeToken(await getAccessToken())
      if (tokenNow && tokenNow !== entry.accessToken) {
        return fetchRetry(options.fetch, entry.retryBase, request, tokenNow)
      }

      const outcome = await waitForOutcome(renewToken(entry.accessToken), request.signal)
      if (!outcome.ok) return
      return fetchRetry(options.fetch, entry.retryBase, request, outcome.token)
    },

    onError({ id }) {
      pending.delete(id)
    },
  }
}

function pathnameOf(url: string): string {
  return new URL(url).pathname
}

function isAuthEndpoint(pathname: string): boolean {
  return pathname.includes(AUTH_NAMESPACE_PREFIX)
}

function isAnonymousAuthEndpoint(pathname: string): boolean {
  return ANONYMOUS_AUTH_ENDPOINTS.some(
    (endpoint) => pathname === endpoint || pathname.endsWith(endpoint),
  )
}

function normalizeToken(token: string | null | undefined): string | undefined {
  return token ? token : undefined
}

function runDirectly<T>(task: () => Promise<T>): Promise<T> {
  return task()
}

function fetchRetry(
  fetchImpl: (request: Request) => Promise<Response>,
  retryBase: Request,
  original: Request,
  token: string,
): Promise<Response> {
  const headers = new Headers(original.headers)
  headers.set('authorization', `Bearer ${token}`)
  return fetchImpl(new Request(retryBase, { headers, signal: original.signal }))
}

function waitForOutcome(
  outcome: Promise<RefreshOutcome>,
  signal: AbortSignal,
): Promise<RefreshOutcome> {
  if (signal.aborted) return Promise.reject(abortError(signal))
  return new Promise((resolve, reject) => {
    const onAbort = (): void => reject(abortError(signal))
    signal.addEventListener('abort', onAbort, { once: true })
    outcome.then(
      (value) => {
        signal.removeEventListener('abort', onAbort)
        resolve(value)
      },
      (error: unknown) => {
        signal.removeEventListener('abort', onAbort)
        reject(error instanceof Error ? error : new Error(String(error)))
      },
    )
  })
}

function abortError(signal: AbortSignal): Error {
  const reason = signal.reason as unknown
  return reason instanceof Error ? reason : new DOMException('This operation was aborted', 'AbortError')
}
