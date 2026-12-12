import { nextTick } from 'vue'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Router } from 'vue-router'
import { createMemoryHistory } from 'vue-router'

import type { LogRecord } from '@/shared/logging'
import { setLogSink } from '@/shared/logging'

import { createAppShell } from '../create-app'
import { createAppRouter } from '../router'

let cleanups: Array<() => void> = []

function captureRecords(): LogRecord[] {
  const records: LogRecord[] = []
  setLogSink({ write: (record) => records.push(record) })
  return records
}

async function mountShell(router: Router = createAppRouter(createMemoryHistory())) {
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
})

describe('全局错误处理', () => {
  it('Vue 全局错误处理器产生结构化记录', async () => {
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

  it('未处理的 Promise 拒绝产生结构化记录，卸载后不再监听', async () => {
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

  it('路由错误产生结构化记录并落到错误页', async () => {
    const records = captureRecords()
    const router = createAppRouter(createMemoryHistory())
    await mountShell(router)

    router.beforeEach((to) => {
      if (to.name === 'system-status') throw new Error('navigation failed')
    })
    await router.push('/system-status').catch(() => undefined)
    await nextTick()

    const record = records.find((item) => item.event === 'router.error.navigation')
    expect(record?.severity).toBe('ERROR')
    expect(record?.attributes).toMatchObject({
      error: { name: 'Error', message: 'navigation failed' },
      from: '/',
      to: '/system-status',
    })
    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('route-error')
    })
  })
})
