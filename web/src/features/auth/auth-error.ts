import {
  ApiProblemError,
  NetworkError,
  TimeoutError,
  UnexpectedResponseError,
  problemCopyWithRetryAfter,
} from '@/shared/http'

/** 认证操作失败中文文案：按稳定错误码映射，429 优先展示 Retry-After 等待秒数。 */
export function authErrorMessage(error: unknown): string {
  if (error instanceof ApiProblemError) {
    return problemCopyWithRetryAfter(error.code, error.retryAfterSeconds)
  }
  if (error instanceof TimeoutError) return '请求超时，请稍后重试'
  if (error instanceof NetworkError) return '网络不可达，请稍后重试'
  if (error instanceof UnexpectedResponseError) return '服务返回异常，请稍后重试'
  return '操作失败，请稍后重试'
}

/** 日志用失败标识：稳定错误码优先，其余退到错误名，不携带原始异常内容。 */
export function authErrorCode(error: unknown): string {
  if (error instanceof ApiProblemError) return error.code
  if (error instanceof Error) return error.name
  return 'unknown'
}
