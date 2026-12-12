import { afterEach, describe, expect, it } from 'vitest'

import { createLogger } from '../logger'
import type { LogRecord } from '../record'
import { setLogSink } from '../sink'
import { setTraceContext } from '../trace-context'

function captureRecords(): LogRecord[] {
  const records: LogRecord[] = []
  setLogSink({ write: (record) => records.push(record) })
  return records
}

afterEach(() => {
  setLogSink(undefined)
  setTraceContext(undefined)
})

describe('createLogger', () => {
  it('产生含时间戳、级别、作用域、事件名与属性的记录', () => {
    const records = captureRecords()

    createLogger('tests.logger').warn('tests.logger.retry', { attempt: 2 })

    expect(records).toHaveLength(1)
    const record = records[0]
    expect(record?.timestamp).toBeTypeOf('string')
    expect(Number.isNaN(Date.parse(record?.timestamp ?? ''))).toBe(false)
    expect(record?.severity).toBe('WARN')
    expect(record?.scope).toBe('tests.logger')
    expect(record?.event).toBe('tests.logger.retry')
    expect(record?.attributes).toEqual({ attempt: 2 })
    expect(record?.traceId).toBeUndefined()
  })

  it('缺省属性为空对象', () => {
    const records = captureRecords()

    createLogger('tests.logger').info('tests.logger.started')

    expect(records[0]?.attributes).toEqual({})
  })

  it('存在 trace 上下文时附带 traceId', () => {
    const records = captureRecords()
    setTraceContext({ traceId: '4bf92f3577b34da6a3ce929d0e0e4736' })

    createLogger('tests.logger').error('tests.logger.failed')

    expect(records[0]?.traceId).toBe('4bf92f3577b34da6a3ce929d0e0e4736')
    expect(records[0]?.severity).toBe('ERROR')
  })
})
