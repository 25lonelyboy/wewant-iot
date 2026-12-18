import { nextTick } from 'vue'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Router } from 'vue-router'
import { createMemoryHistory } from 'vue-router'

import type { LogRecord } from '@/shared/logging'
import { createConsoleSink, setLogSink } from '@/shared/logging/sink'

import { createAppShell } from '../create-app'
import { createAppRouter } from '../router'

let cleanups: Array<() => void> = []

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

async function mountShell(router: Router = createAppRouter(createMemoryHistory())) {
  vi.stubGlobal(
    'fetch',
    vi.fn<typeof fetch>().mockImplementation((input) => {
      const pathname = new URL((input as Request).url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(
          new Response(
            JSON.stringify({
              accessToken: 'token-1',
              tokenType: 'Bearer',
              accessTokenExpiresAt: '2026-12-18T00:15:00.000Z',
              account: {
                id: '018f5a00-0000-7000-8000-000000000001',
                username: 'operator',
                displayName: '操作员甲',
                status: 'active',
                passwordChangeRequired: false,
              },
            }),
            { status: 200, headers: { 'content-type': 'application/json' } },
          ),
        )
      }
      return Promise.resolve(
        new Response(
          JSON.stringify({
            type: 'about:blank',
            title: 'Not Found',
            status: 404,
            code: 'platform.not-found',
            traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
          }),
          { status: 404, headers: { 'content-type': 'application/problem+json' } },
        ),
      )
    }),
  )
  const { app } = createAppShell(router)
  const root = document.createElement('div')
  document.body.append(root)
  app.mount(root)
  cleanups.push(() => {
    app.unmount()
    root.remove()
  })
  await router.isReady()
  return app
}

afterEach(() => {
  for (const cleanup of cleanups) cleanup()
  cleanups = []
  setLogSink(undefined)
  vi.unstubAllGlobals()
})

describe('global error handling', () => {
  it('logs Vue global errors as structured records', async () => {
    const records = captureRecords()
    const app = await mountShell()

    app.config.errorHandler?.(new Error('render failed'), null, 'render function')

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
    const app = await mountShell()

    const event = Object.assign(new Event('unhandledrejection'), {
      reason: new Error('promise failed'),
    })
    window.dispatchEvent(event)

    expect(records).toHaveLength(1)
    expect(records[0]?.event).toBe('app.error.unhandled-rejection')
    expect(records[0]?.attributes).toMatchObject({
      error: { name: 'Error', message: 'promise failed' },
    })

    app.unmount()
    window.dispatchEvent(event)
    expect(records).toHaveLength(1)
  })

  it('redacts sensitive keys in non-error rejection values', async () => {
    const output = createConsoleOutput()
    setLogSink(createConsoleSink(output))
    await mountShell()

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
    const router = createAppRouter(createMemoryHistory())
    await mountShell(router)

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
  })
})
