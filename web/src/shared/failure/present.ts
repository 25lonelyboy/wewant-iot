import {
  ApiProblemError,
  NetworkError,
  TimeoutError,
  UnexpectedResponseError,
} from '@/shared/http'

import { getFailureMessages } from './messages'
import type { FailureMessage, FailurePresentation, PartialFailureMessages } from './types'

const networkMessage = '网络不可达，请稍后重试'
const timeoutMessage = '请求超时，请稍后重试'
const unexpectedResponseMessage = '服务返回异常，请稍后重试'
const unknownMessage = '操作失败，请稍后重试'

function findMessage(messages: PartialFailureMessages, code: string): FailureMessage | undefined {
  if (!Object.prototype.hasOwnProperty.call(messages, code)) return undefined
  return (messages as Record<string, FailureMessage | undefined>)[code]
}

function resolveMessage(found: FailureMessage | undefined, retryAfterSeconds?: number): string {
  if (!found) return unknownMessage
  if (found.retryAfterMessage !== undefined && retryAfterSeconds !== undefined) {
    return found.retryAfterMessage.replaceAll('{seconds}', String(retryAfterSeconds))
  }
  return found.message
}

/** 把任意错误映射为用户文案与字段错误；结果不含错误码、HTTP 状态与 traceId。 */
export function presentFailure(error: unknown): FailurePresentation {
  const messages = getFailureMessages()
  if (error instanceof ApiProblemError) {
    const message = resolveMessage(findMessage(messages, error.code), error.retryAfterSeconds)
    const fields = error.errors ? Object.keys(error.errors) : []
    return {
      message,
      fieldMessages: Object.fromEntries(fields.map((field) => [field, message])),
    }
  }
  if (error instanceof TimeoutError) return { message: timeoutMessage, fieldMessages: {} }
  if (error instanceof NetworkError) return { message: networkMessage, fieldMessages: {} }
  if (error instanceof UnexpectedResponseError) {
    return { message: unexpectedResponseMessage, fieldMessages: {} }
  }
  return { message: unknownMessage, fieldMessages: {} }
}
