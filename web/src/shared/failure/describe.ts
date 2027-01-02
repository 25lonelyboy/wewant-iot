import {
  ApiProblemError,
  NetworkError,
  TimeoutError,
  UnexpectedResponseError,
} from '@/shared/http'

import type { FailureDescription } from './types'

/** 提取诊断描述：只供结构化日志与运维诊断区使用，不进入用户文案与 i18n。 */
export function describeFailure(error: unknown): FailureDescription {
  if (error instanceof ApiProblemError) {
    return { kind: 'problem', status: error.status, code: error.code, traceId: error.traceId }
  }
  if (error instanceof UnexpectedResponseError) {
    return { kind: 'unexpected-response', status: error.status }
  }
  if (error instanceof TimeoutError) return { kind: 'timeout' }
  if (error instanceof NetworkError) return { kind: 'network' }
  return { kind: 'unknown' }
}
