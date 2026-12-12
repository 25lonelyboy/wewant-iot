import type { LogAttributes, LogRecord, LogSeverity } from './record'
import { writeLogRecord } from './sink'
import { getTraceId } from './trace-context'

export interface Logger {
  debug(event: string, attributes?: LogAttributes): void
  info(event: string, attributes?: LogAttributes): void
  warn(event: string, attributes?: LogAttributes): void
  error(event: string, attributes?: LogAttributes): void
}

/** 按作用域创建唯一日志入口；记录形状与 OTEL 对齐，脱敏在 sink 层完成。 */
export function createLogger(scope: string): Logger {
  const emit = (severity: LogSeverity, event: string, attributes: LogAttributes = {}): void => {
    const traceId = getTraceId()
    const record: LogRecord = {
      timestamp: new Date().toISOString(),
      severity,
      scope,
      event,
      attributes,
      ...(traceId === undefined ? {} : { traceId }),
    }
    writeLogRecord(record)
  }

  return {
    debug: (event, attributes) => emit('DEBUG', event, attributes),
    info: (event, attributes) => emit('INFO', event, attributes),
    warn: (event, attributes) => emit('WARN', event, attributes),
    error: (event, attributes) => emit('ERROR', event, attributes),
  }
}
