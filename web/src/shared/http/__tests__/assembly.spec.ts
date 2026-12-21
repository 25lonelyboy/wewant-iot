import { afterEach, describe, expect, it, vi } from 'vitest'

import { setTraceContext, setTraceHeaderInjector } from '@/shared/logging/trace-context'

import {
  ApiProblemError,
  clearWebApiClient,
  createWebApiClient,
  getWebApiClient,
  setWebApiClient,
} from '../index'
import type { ApiClient } from '../index'

function textResponse(text: string, status = 200): Response {
  return new Response(text, { status, headers: { 'content-type': 'text/plain' } })
}

function problemResponse(status: number, body: Record<string, unknown>): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/problem+json' },
  })
}

function requestOf(fetchMock: ReturnType<typeof vi.fn<typeof fetch>>, index = 0): Request {
  return fetchMock.mock.calls[index]?.[0] as Request
}

describe('web api assembly', () => {
  const installedClients: ApiClient[] = []

  function activate(client: ApiClient): ApiClient {
    setWebApiClient(client)
    installedClients.push(client)
    return client
  }

  afterEach(() => {
    for (const client of installedClients) clearWebApiClient(client)
    installedClients.length = 0
    vi.unstubAllEnvs()
    vi.unstubAllGlobals()
    setTraceContext(undefined)
    setTraceHeaderInjector(undefined)
  })

  it('requests against the current origin when no base URL is configured', async () => {
    vi.stubEnv('VITE_API_BASE_URL', '')
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const client = createWebApiClient({ fetch: fetchMock })

    await expect(client.GET('/health/ready')).resolves.toBe('Healthy')
    expect(requestOf(fetchMock).url).toBe(`${window.location.origin}/health/ready`)
  })

  it('reads VITE_API_BASE_URL at client creation without resetting modules', async () => {
    vi.stubEnv('VITE_API_BASE_URL', 'http://api.local/root/')
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const client = createWebApiClient({ fetch: fetchMock })

    await client.GET('/health/ready')

    expect(requestOf(fetchMock).url).toBe('http://api.local/root/health/ready')
  })

  it('resolves the default fetch at request time', async () => {
    vi.stubEnv('VITE_API_BASE_URL', '')
    const client = createWebApiClient()
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    vi.stubGlobal('fetch', fetchMock)

    await expect(client.GET('/health/ready')).resolves.toBe('Healthy')
    expect(requestOf(fetchMock).url).toBe(`${window.location.origin}/health/ready`)
  })

  it('injects trace headers maintained by the shared trace context', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const client = createWebApiClient({ fetch: fetchMock })
    setTraceContext({ traceId: '4bf92f3577b34da6a3ce929d0e0e4736' })
    setTraceHeaderInjector(() => ({ traceparent: 'from-propagator' }))

    await client.GET('/health/ready')

    expect(requestOf(fetchMock).headers.get('traceparent')).toBe('from-propagator')
  })

  it('does not ask for headers without a trace context', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const client = createWebApiClient({ fetch: fetchMock })
    const injector = vi.fn<() => Record<string, string>>(() => ({ traceparent: 'from-propagator' }))
    setTraceHeaderInjector(injector)

    await client.GET('/health/ready')

    expect(injector).not.toHaveBeenCalled()
    expect(requestOf(fetchMock).headers.get('traceparent')).toBeNull()
  })

  it('attaches no trace headers when the injector produces nothing', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const client = createWebApiClient({ fetch: fetchMock })
    setTraceContext({ traceId: '4bf92f3577b34da6a3ce929d0e0e4736' })
    setTraceHeaderInjector(() => undefined)

    await client.GET('/health/ready')

    expect(requestOf(fetchMock).headers.get('traceparent')).toBeNull()
  })

  it('uses an injected fetch and header provider instead of the defaults', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const globalFetch = vi.fn<typeof fetch>().mockRejectedValue(new Error('unexpected global fetch'))
    vi.stubGlobal('fetch', globalFetch)
    const client = createWebApiClient({
      fetch: fetchMock,
      getHeaders: () => ({ 'x-trace-id': 'injected' }),
    })

    await expect(client.GET('/health/ready')).resolves.toBe('Healthy')

    expect(globalFetch).not.toHaveBeenCalled()
    expect(requestOf(fetchMock).headers.get('x-trace-id')).toBe('injected')
  })

  it('maps ProblemDetails to an error carrying status, code and traceId', async () => {
    const client = createWebApiClient({
      fetch: vi.fn<typeof fetch>().mockResolvedValue(
        problemResponse(503, {
          type: 'about:blank',
          title: 'Service Unavailable',
          status: 503,
          detail: 'readiness check failed',
          code: 'platform.unavailable',
          traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
        }),
      ),
    })

    const error = await client.GET('/health/ready').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(ApiProblemError)
    const problem = error as ApiProblemError
    expect(problem.status).toBe(503)
    expect(problem.code).toBe('platform.unavailable')
    expect(problem.traceId).toBe('4bf92f3577b34da6a3ce929d0e0e4736')
  })

  it('throws when no current web api client is installed', () => {
    expect(() => getWebApiClient()).toThrow('共享 HTTP 客户端尚未安装')
  })

  it('returns the current client and ignores clearing another instance', () => {
    const first = activate(createWebApiClient({ fetch: vi.fn<typeof fetch>() }))
    const second = createWebApiClient({ fetch: vi.fn<typeof fetch>() })

    expect(getWebApiClient()).toBe(first)
    clearWebApiClient(second)
    expect(getWebApiClient()).toBe(first)

    clearWebApiClient(first)
    expect(() => getWebApiClient()).toThrow('共享 HTTP 客户端尚未安装')
  })
})
