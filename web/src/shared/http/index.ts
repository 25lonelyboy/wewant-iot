import { createApiClient } from '@wewant/api-client'
import type { ApiClient, ApiHeaderProvider, components } from '@wewant/api-client'

import { getApiBaseUrl } from '@/shared/config/env'
import { getTraceHeaders } from '@/shared/logging/trace-context'

export interface WebApiClientOptions {
  baseUrl?: string
  fetch?: (request: Request) => Promise<Response>
  getHeaders?: ApiHeaderProvider
}

/**
 * 共享客户端工厂：注入环境源站、请求适配器与头注入器；功能层只从共享模块导入。
 * 源站为空时回落到当前源，保证非浏览器运行环境也能构造绝对 URL；请求目标不变。
 */
export function createWebApiClient(options: WebApiClientOptions = {}): ApiClient {
  return createApiClient({
    baseUrl: options.baseUrl ?? (getApiBaseUrl() || window.location.origin),
    // 请求时才取平台 fetch，环境替换与测试桩在创建后仍然生效；Web 其余位置不引用 fetch。
    fetch: options.fetch ?? ((request) => globalThis.fetch(request)),
    getHeaders: options.getHeaders ?? getTraceHeaders,
  })
}

let currentWebApiClient: ApiClient | undefined

/** 设置当前应用使用的共享客户端；由应用壳在创建客户端后安装。 */
export function setWebApiClient(client: ApiClient): void {
  currentWebApiClient = client
}

/** 仅当客户端仍是当前实例时清除，避免先卸载的壳误清新壳的客户端。 */
export function clearWebApiClient(client: ApiClient): void {
  if (currentWebApiClient === client) currentWebApiClient = undefined
}

/** 请求时取当前应用的共享客户端；未安装时抛错，避免静默落到无效请求。 */
export function getWebApiClient(): ApiClient {
  if (!currentWebApiClient) {
    throw new Error('共享 HTTP 客户端尚未安装：请先由应用壳创建并设置当前实例。')
  }
  return currentWebApiClient
}

export { createAuthMiddleware } from '@wewant/api-client'
export type {
  AccessTokenProvider,
  AuthCoordination,
  AuthLogoutHandler,
  AuthMiddlewareOptions,
  AuthRefreshHandler,
} from '@wewant/api-client'
export { createLogoutBroadcast, createSessionCoordinator } from './auth-coordination'
export type { LogoutBroadcast, SessionCoordinator } from './auth-coordination'
export { problemCopy, problemCopyWithRetryAfter } from './problem-copy'
export {
  ApiProblemError,
  NetworkError,
  TimeoutError,
  UnexpectedResponseError,
} from '@wewant/api-client'
export type { ApiClient, ApiHeaderProvider, ErrorCode, ProblemDetails } from '@wewant/api-client'
export type { components, operations, paths } from '@wewant/api-client'
export type CurrentAccount = components['schemas']['CurrentAccount']
export type SessionGrant = components['schemas']['SessionGrant']
