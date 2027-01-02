import { nextTick } from 'vue'
import { afterEach, describe, expect, it, vi } from 'vitest'

import type { LogRecord } from '@/shared/logging'
import { createConsoleSink, setLogSink } from '@/shared/logging/sink'

import { mountApp } from '../testing'
import type { MountedApp } from '../testing'

let mounted: MountedApp | undefined

function captureRecords(): LogRecord[] {
  const records: LogRecord[] = []
  setLogSink({ write: (record) => records.push(record) })
  return records
}

function createConsoleOutput() {
  return {
    debug: vi.fn<(...data: unknown[]) => void>(),
    info: vi.fn<(...data: unknown[]) => void>(),
    warn: vi.fn<(...data: unknown[]) => void>(),
    error: vi.fn<(...data: unknown[]) => void>(),
  }
}

afterEach(() => {
  mounted?.dispose()
  mounted = undefined
  setLogSink(undefined)
})

describe('global error handling', () => {
  it('logs Vue global errors as structured records', async () => {
    const records = captureRecords()
    mounted = await mountApp()

    mounted.app.config.errorHandler?.(new Error('render failed'), null, 'render function')

    expect(records).toHaveLength(1)
    expect(records[0]?.severity).toBe('ERROR')
    expect(records[0]?.event).toBe('app.error.unhandled')
    expect(records[0]?.attributes).toMatchObject({
      error: { name: 'Error', message: 'render failed' },
      info: 'render function',
    })
  })

  it('logs unhandled rejections as structured records and stops listening after unmount', async () => {
    const records = captureRecords()
    mounted = await mountApp()

    const event = Object.assign(new Event('unhandledrejection'), {
      reason: new Error('promise failed'),
    })
    window.dispatchEvent(event)

    expect(records).toHaveLength(1)
    expect(records[0]?.event).toBe('app.error.unhandled-rejection')
    expect(records[0]?.attributes).toMatchObject({
      error: { name: 'Error', message: 'promise failed' },
    })

    mounted.app.unmount()
    window.dispatchEvent(event)
    expect(records).toHaveLength(1)
  })

  it('redacts sensitive keys in non-error rejection values', async () => {
    const output = createConsoleOutput()
    setLogSink(createConsoleSink(output))
    mounted = await mountApp()

    window.dispatchEvent(
      Object.assign(new Event('unhandledrejection'), {
        reason: { password: 'p@ss', code: 'E_FAIL' },
      }),
    )

    const record = output.error.mock.calls[0]?.[0] as LogRecord | undefined
    expect(record?.event).toBe('app.error.unhandled-rejection')
    expect(record?.attributes).toMatchObject({
      error: {
        name: 'Object',
        message: '抛出的值不是 Error',
        details: { code: 'E_FAIL' },
      },
    })
    expect(JSON.stringify(record?.attributes)).not.toContain('p@ss')
  })

  it('logs router failures and lands on the error page', async () => {
    const records = captureRecords()
    mounted = await mountApp()
    const { router } = mounted

    router.beforeEach((to) => {
      if (to.name === 'system-status') throw new Error('navigation failed')
    })
    await router
      .push({ path: '/system-status', query: { token: 'secret' } })
      .catch(() => undefined)
    await nextTick()

    const record = records.find((item) => item.event === 'router.navigation.failed')
    expect(record?.severity).toBe('ERROR')
    expect(record?.attributes).toMatchObject({
      error: { name: 'Error', message: 'navigation failed' },
      from: '/',
      to: '/system-status',
    })
    expect(JSON.stringify(record?.attributes)).not.toContain('secret')
    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('route-error')
    })
    await vi.waitFor(() => {
      expect(mounted?.root.textContent).toContain('页面加载失败')
    })
    expect(mounted.root.textContent).toContain('请稍后重试，或返回首页继续。')
    expect(mounted.root.textContent).not.toContain('navigation failed')
    expect(JSON.stringify(records)).not.toContain('secret')
  })
})
