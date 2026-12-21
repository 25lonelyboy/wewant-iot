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

function sessionResponse(): Response {
  return new Response(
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
  )
}

function requestsTo(
  fetchMock: ReturnType<typeof vi.fn<typeof fetch>>,
  pathname: string,
): Request[] {
  return fetchMock.mock.calls
    .map((call) => call[0] as Request)
    .filter((request) => new URL(request.url).pathname === pathname)
}

function authenticatedFetch(
  handler: (request: Request) => Response | Promise<Response> = () =>
    problemResponse(404, {
      type: 'about:blank',
      title: 'Not Found',
      status: 404,
      code: 'platform.not-found',
      traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
    }),
) {
  return vi.fn<typeof fetch>().mockImplementation((input) => {
    const request = input as Request
    if (new URL(request.url).pathname === '/api/v1/auth/refresh') {
      return Promise.resolve(sessionResponse())
    }
    return Promise.resolve(handler(request))
  })
}

describe('app shell and system status page', () => {
  let dispose: (() => void) | undefined

  afterEach(() => {
    dispose?.()
    dispose = undefined
  })

  async function mountAt(path: string, fetchMock: ReturnType<typeof vi.fn<typeof fetch>>) {
    const history = createMemoryHistory()
    history.replace(path)
    const router = createAppRouter(history)
    const { app } = createAppShell({ router, requestAdapter: { fetch: fetchMock } })
    const root = document.createElement('div')
    document.body.append(root)
    app.mount(root)
    await router.isReady()
    await nextTick()
    dispose = () => {
      app.unmount()
      root.remove()
    }
    return root
  }

  it('renders the empty state on the home page', async () => {
    const fetchMock = authenticatedFetch()
    const root = await mountAt('/', fetchMock)

    expect(root.textContent).toContain('暂无业务页面')
    expect(root.textContent).toContain('操作员甲')
  })

  it('renders the 404 page for unknown paths', async () => {
    const fetchMock = authenticatedFetch()
    const root = await mountAt('/no-such-page', fetchMock)

    expect(root.textContent).toContain('页面不存在')
  })

  it('keeps the system status page out of navigation', async () => {
    const fetchMock = authenticatedFetch()
    const root = await mountAt('/', fetchMock)

    expect(root.querySelector('nav')?.textContent ?? '').not.toContain('系统状态')
  })

  it('renders the success state from the real readiness endpoint', async () => {
    const fetchMock = authenticatedFetch((request) => {
      if (new URL(request.url).pathname !== '/health/ready') {
        return problemResponse(404, {
          type: 'about:blank',
          title: 'Not Found',
          status: 404,
          code: 'platform.not-found',
          traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
        })
      }
      return new Response('Healthy', {
        status: 200,
        headers: { 'content-type': 'text/plain' },
      })
    })

    const root = await mountAt('/system-status', fetchMock)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })

    const request = requestsTo(fetchMock, '/health/ready')[0]
    expect(request?.method).toBe('GET')
    expect(request?.headers.get('authorization')).toBe('Bearer token-1')
    expect(root.textContent).toContain('后端已就绪')
    expect(root.textContent).toContain('Healthy')
  })

  it('renders the ProblemDetails failure state', async () => {
    const fetchMock = authenticatedFetch(() =>
      problemResponse(503, {
        type: 'about:blank',
        title: 'Service Unavailable',
        status: 503,
        detail: 'readiness check failed',
        code: 'platform.unavailable',
        traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
      }),
    )

    const root = await mountAt('/system-status', fetchMock)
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
    const fetchMock = authenticatedFetch(
      () =>
        new Response('Unhealthy', {
          status: 503,
          headers: { 'content-type': 'text/plain' },
        }),
    )

    const root = await mountAt('/system-status', fetchMock)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-error"]')).not.toBeNull()
    })

    expect(root.textContent).toContain('响应不符合契约')
    expect(root.textContent).toContain('503')
  })
})
