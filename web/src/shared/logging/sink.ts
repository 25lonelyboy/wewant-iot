import type { LogRecord, LogSeverity } from './record'
import { redactLogRecord } from './redact'

export interface LogSink {
  write(record: LogRecord): void
}

interface ConsoleOutput {
  debug(...data: unknown[]): void
  info(...data: unknown[]): void
  warn(...data: unknown[]): void
  error(...data: unknown[]): void
}

const consoleMethod: Record<LogSeverity, keyof ConsoleOutput> = {
  DEBUG: 'debug',
  INFO: 'info',
  WARN: 'warn',
  ERROR: 'error',
}

/** 开发态 sink：按级别写入控制台，写入前在 sink 层脱敏。 */
export function createConsoleSink(output: ConsoleOutput = console): LogSink {
  return {
    write(record) {
      output[consoleMethod[record.severity]](redactLogRecord(record))
    },
  }
}

export const noopSink: LogSink = {
  write() {},
}

export function selectSink(dev: boolean): LogSink {
  return dev ? createConsoleSink() : noopSink
}

const defaultSink = selectSink(import.meta.env.DEV)

let activeSink: LogSink = defaultSink

/** 接入 OTEL 等适配层时替换 sink；传空恢复默认。 */
export function setLogSink(sink: LogSink | undefined): void {
  activeSink = sink ?? defaultSink
}

export function writeLogRecord(record: LogRecord): void {
  activeSink.write(record)
}
