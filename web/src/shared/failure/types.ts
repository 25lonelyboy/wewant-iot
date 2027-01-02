import type { ErrorCode } from '@/shared/http'

export type { ErrorCode } from '@/shared/http'

/** 文案表条目：用户文案；限流码可附含 `{seconds}` 占位的等待时间模板。 */
export interface FailureMessage {
  message: string
  retryAfterMessage?: string
}

/** 全量文案表：必须覆盖生成的契约错误码联合。 */
export type FailureMessages = Record<ErrorCode, FailureMessage>

/** 按归属拆分的文案表：共享平台表与功能表均用此约束，多余或未知键编译失败。 */
export type PartialFailureMessages = Partial<Record<ErrorCode, FailureMessage>>

/** 用户呈现结果：只含用户可见信息，不含错误码、HTTP 状态与 traceId。 */
export interface FailurePresentation {
  message: string
  fieldMessages: Record<string, string>
}

export type FailureKind = 'problem' | 'network' | 'timeout' | 'unexpected-response' | 'unknown'

/** 诊断描述：供日志与诊断区使用，不进 i18n。 */
export interface FailureDescription {
  kind: FailureKind
  status?: number
  code?: ErrorCode
  traceId?: string
}
