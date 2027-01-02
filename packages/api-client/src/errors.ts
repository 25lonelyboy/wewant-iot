import type { components } from './schema'

/** RFC 9457 问题响应中平台稳定依赖的成员（ADR-0019）。 */
export type ProblemDetails = components['schemas']['ProblemDetails']

/** 契约登记的稳定错误码联合类型，取自生成的 ProblemDetails.code 枚举。 */
export type ErrorCode = ProblemDetails['code']

/** 后端按契约返回的问题响应；业务分支只依赖 code，不解析人类可读消息。 */
export class ApiProblemError extends Error {
  readonly status: number
  readonly code: ErrorCode
  readonly traceId: string
  readonly title?: string
  readonly detail?: string
  readonly errors?: Record<string, string[]>
  /** 429 响应 `Retry-After` 的等待秒数；缺失或非法时为 undefined。 */
  readonly retryAfterSeconds?: number

  constructor(status: number, problem: ProblemDetails, retryAfterSeconds?: number) {
    super(problem.detail ?? problem.title ?? `HTTP ${status}`)
    this.name = 'ApiProblemError'
    this.status = status
    this.code = problem.code
    this.traceId = problem.traceId
    this.title = problem.title
    this.detail = problem.detail
    this.errors = problem.errors
    this.retryAfterSeconds = retryAfterSeconds
  }
}

/** 请求未到达服务端或连接被中断；与后端问题响应是不同故障类别。 */
export class NetworkError extends Error {
  constructor(cause?: unknown) {
    super('网络请求失败', { cause })
    this.name = 'NetworkError'
  }
}

/** 客户端主动放弃等待；与网络失败是不同故障类别。 */
export class TimeoutError extends Error {
  constructor() {
    super('请求超时')
    this.name = 'TimeoutError'
  }
}

/** 非 2xx 且响应体不符合 ProblemDetails 契约，无法得到稳定 code 与 traceId。 */
export class UnexpectedResponseError extends Error {
  readonly status: number

  constructor(status: number) {
    super(`服务端返回了不符合契约的响应，HTTP ${status}`)
    this.name = 'UnexpectedResponseError'
    this.status = status
  }
}
