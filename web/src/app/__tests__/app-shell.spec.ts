import { nextTick } from 'vue'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory } from 'vue-router'

import { createAppShell } from '../create-app'
import { createAppRouter } from '../router'

function problemResponse(status: number, body: Record<string, unknown>): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/problem+json' },
  })
}

function requestOf(fetchMock: ReturnType<typeof vi.fn<typeof fetch>>, index = 0): Request {
  return fetchMock.mock.calls[index]?.[0] as Request
}

describe('app shell and system status page', () => {
  let dispose: (() => void) | undefined

  afterEach(() => {
    dispose?.()
    dispose = undefined
    vi.unstubAllGlobals()
  })

  async function mountAt(path: string) {
    const router = createAppRouter(createMemoryHistory())
    const { app } = createAppShell(router)
    const root = document.createElement('div')
    document.body.append(root)
    app.mount(root)
    await router.isReady()
    await router.push(path)
    await nextTick()
    dispose = () => {
      app.unmount()
      root.remove()
    }
    return root
  }

  it('renders the empty state on the home page', async () => {
    const root = await mountAt('/')

    expect(root.textContent).toContain('暂无业务页面')
  })

  it('renders the 404 page for unknown paths', async () => {
    const root = await mountAt('/no-such-page')

    expect(root.textContent).toContain('页面不存在')
  })

  it('keeps the system status page out of navigation', async () => {
    const root = await mountAt('/')

    expect(root.querySelector('nav')?.textContent ?? '').not.toContain('系统状态')
  })

  it('renders the success state from the real readiness endpoint', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValue(
        new Response('Healthy', { status: 200, headers: { 'content-type': 'text/plain' } }),
      )
    vi.stubGlobal('fetch', fetchMock)

    const root = await mountAt('/system-status')
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })

    const request = requestOf(fetchMock)
    expect(new URL(request.url).pathname).toBe('/health/ready')
    expect(request.method).toBe('GET')
    expect(root.textContent).toContain('后端已就绪')
    expect(root.textContent).toContain('Healthy')
  })

  it('renders the ProblemDetails failure state', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        problemResponse(503, {
          type: 'about:blank',
          title: 'Service Unavailable',
          status: 503,
          detail: 'readiness check failed',
          code: 'platform.unavailable',
          traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
        }),
      ),
    )

    const root = await mountAt('/system-status')
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-error"]')).not.toBeNull()
    })

    expect(root.querySelector('[data-testid="system-status-error-code"]')?.textContent).toContain(
      'platform.unavailable',
    )
    expect(
      root.querySelector('[data-testid="system-status-error-trace-id"]')?.textContent,
    ).toContain('4bf92f3577b34da6a3ce929d0e0e4736')
  })

  it('renders the HTTP status for a non-contract failure response', async () => {
    vi.stubGlobal(
      'fetch',
      vi
        .fn<typeof fetch>()
        .mockResolvedValue(
          new Response('Unhealthy', { status: 503, headers: { 'content-type': 'text/plain' } }),
        ),
    )

    const root = await mountAt('/system-status')
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-error"]')).not.toBeNull()
    })

    expect(root.textContent).toContain('响应不符合契约')
    expect(root.textContent).toContain('503')
  })
})
