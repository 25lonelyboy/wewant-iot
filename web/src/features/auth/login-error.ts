import {
  ApiProblemError,
  NetworkError,
  TimeoutError,
  UnexpectedResponseError,
  problemCopy,
} from '@/shared/http'

/** 登录失败中文文案：按稳定错误码映射，429 优先展示 Retry-After 等待秒数。 */
export function loginErrorMessage(error: unknown): string {
  if (error instanceof ApiProblemError) {
    if (error.code === 'platform.too-many-attempts' && error.retryAfterSeconds !== undefined) {
      return `尝试太频繁，请在 ${error.retryAfterSeconds} 秒后重试`
    }
    return problemCopy(error.code)
  }
  if (error instanceof TimeoutError) return '请求超时，请稍后重试'
  if (error instanceof NetworkError) return '网络不可达，请稍后重试'
  if (error instanceof UnexpectedResponseError) return '服务返回异常，请稍后重试'
  return '操作失败，请稍后重试'
}
