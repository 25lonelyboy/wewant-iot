import { createApiClient, createAuthMiddleware } from '@wewant/api-client'
import type {
  AccessTokenProvider,
  AuthCoordination,
  AuthLogoutHandler,
  AuthRefreshHandler,
} from '@wewant/api-client'

import { apiBaseUrl } from '@/shared/config/env'
import { getTraceHeaders } from '@/shared/logging/trace-context'

/**
 * Web 唯一客户端装配点：注入环境源站与 trace 头，功能层只从这里导入。
 * 源站为空时回落到当前源，保证非浏览器运行环境也能构造绝对 URL；请求目标不变。
 */
export const apiClient = createApiClient({
  baseUrl: apiBaseUrl || window.location.origin,
  // 请求时才取平台 fetch，环境替换与测试桩在导入后仍然生效；Web 其余位置不引用 fetch。
  fetch: (request) => globalThis.fetch(request),
  getHeaders: getTraceHeaders,
})

/** 应用层注入的会话绑定；中间件创建一次，委托到当前应用的令牌、刷新与登出实现。 */
export interface AuthSessionBinding {
  getAccessToken: AccessTokenProvider
  refresh: AuthRefreshHandler
  onLogout: AuthLogoutHandler
  coordination?: AuthCoordination
}

let authBinding: AuthSessionBinding | undefined

/** 装配或清除当前应用的会话绑定；每个应用壳在挂载前设置、卸载时清除。 */
export function configureAuthSession(binding: AuthSessionBinding | undefined): void {
  authBinding = binding
}

apiClient.use(
  createAuthMiddleware({
    getAccessToken: () => authBinding?.getAccessToken() ?? null,
    refresh: async () => (authBinding ? authBinding.refresh() : false),
    onLogout: async () => {
      await authBinding?.onLogout()
    },
    coordination: {
      serializeRefresh: (task) => {
        const serializer = authBinding?.coordination?.serializeRefresh
        return serializer ? serializer(task) : task()
      },
      broadcastLogout: async () => {
        await authBinding?.coordination?.broadcastLogout?.()
      },
    },
  }),
)

export { createLogoutBroadcast, createRefreshSerializer } from './auth-coordination'
export type { LogoutBroadcast, RefreshSerializer } from './auth-coordination'
export { problemCopy, problemCopyWithRetryAfter } from './problem-copy'
export {
  ApiProblemError,
  NetworkError,
  TimeoutError,
  UnexpectedResponseError,
} from '@wewant/api-client'
export type { ApiClient, ProblemDetails } from '@wewant/api-client'
export type { components, operations, paths } from '@wewant/api-client'
