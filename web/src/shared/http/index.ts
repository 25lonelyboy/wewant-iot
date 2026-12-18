import { createApiClient } from '@wewant/api-client'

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

export { problemCopy } from './problem-copy'
export {
  ApiProblemError,
  NetworkError,
  TimeoutError,
  UnexpectedResponseError,
} from '@wewant/api-client'
export type { ApiClient, ProblemDetails } from '@wewant/api-client'
export type { components, operations, paths } from '@wewant/api-client'
