export type LogSeverity = 'DEBUG' | 'INFO' | 'WARN' | 'ERROR'

export type LogAttributes = Record<string, unknown>

/** 与 OTEL 日志数据模型对齐的记录形状；接入 OTEL 时只替换 sink。 */
export interface LogRecord {
  /** 记录时刻的 ISO 8601 时间戳。 */
  timestamp: string
  /** 对齐 OTEL SeverityText。 */
  severity: LogSeverity
  /** 产生记录的模块，形如 `app.error-handler`。 */
  scope: string
  /** 稳定事件名，形如 `<area>.<action>.<result>`。 */
  event: string
  attributes: LogAttributes
  /** 存在 trace 上下文时附带。 */
  traceId?: string
}

/** 错误在日志中的可序列化形状；堆栈只用于诊断，不出现在对外响应里。 */
export interface SerializedError {
  name: string
  message: string
  stack?: string
  /** 非 Error 抛出值的原样内容，交由 sink 做键级脱敏。 */
  details?: unknown
}

export function serializeError(value: unknown): SerializedError {
  if (value instanceof Error) {
    return { name: value.name, message: value.message, stack: value.stack }
  }
  if (typeof value === 'object' && value !== null) {
    return {
      name: value.constructor?.name ?? 'Object',
      message: '抛出的值不是 Error',
      details: value,
    }
  }
  return { name: value === null ? 'null' : typeof value, message: describe(value) }
}

function describe(value: unknown): string {
  if (typeof value === 'function') return '[function]'
  return String(value)
}
