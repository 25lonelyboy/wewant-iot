import { describe, expect, it, vi } from 'vitest'

import type { LogRecord } from '../record'
import { createConsoleSink, noopSink, selectSink } from '../sink'

const record: LogRecord = {
  timestamp: '2026-12-12T08:00:00.000Z',
  severity: 'ERROR',
  scope: 'tests.sink',
  event: 'tests.sink.write',
  attributes: { password: 'secret', status: 503 },
}

describe('log sink', () => {
  const createOutput = () => ({
    debug: vi.fn<(...data: unknown[]) => void>(),
    info: vi.fn<(...data: unknown[]) => void>(),
    warn: vi.fn<(...data: unknown[]) => void>(),
    error: vi.fn<(...data: unknown[]) => void>(),
  })

  it('writes to the console method matching the severity after redaction', () => {
    const output = createOutput()

    createConsoleSink(output).write(record)

    expect(output.error).toHaveBeenCalledWith({ ...record, attributes: { status: 503 } })
    expect(output.debug).not.toHaveBeenCalled()
    expect(output.info).not.toHaveBeenCalled()
    expect(output.warn).not.toHaveBeenCalled()
  })

  it('selects the no-op sink in production', () => {
    expect(selectSink(false)).toBe(noopSink)
  })
})
