import { afterEach, describe, expect, it, vi } from 'vitest'

import { setTraceContext, setTraceHeaderInjector } from '@/shared/logging/trace-context'

import { ApiProblemError, apiClient } from '../index'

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
  afterEach(() => {
    vi.unstubAllGlobals()
    vi.unstubAllEnvs()
    setTraceContext(undefined)
    setTraceHeaderInjector(undefined)
  })

  it('requests against the current origin when no base URL is configured', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    vi.stubGlobal('fetch', fetchMock)

    await expect(apiClient.GET('/health/ready')).resolves.toBe('Healthy')
    expect(requestOf(fetchMock).url).toBe(`${window.location.origin}/health/ready`)
  })

  it('uses VITE_API_BASE_URL as the base URL', async () => {
    vi.stubEnv('VITE_API_BASE_URL', 'http://api.local/root/')
    vi.resetModules()
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    vi.stubGlobal('fetch', fetchMock)

    const { apiClient: configuredApi } = await import('../index')
    await configuredApi.GET('/health/ready')

    expect(requestOf(fetchMock).url).toBe('http://api.local/root/health/ready')
  })

  it('injects trace headers maintained by the shared trace context', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    vi.stubGlobal('fetch', fetchMock)
    setTraceContext({ traceId: '4bf92f3577b34da6a3ce929d0e0e4736' })
    setTraceHeaderInjector(() => ({ traceparent: 'from-propagator' }))

    await apiClient.GET('/health/ready')

    expect(requestOf(fetchMock).headers.get('traceparent')).toBe('from-propagator')
  })

  it('does not ask for headers without a trace context', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    vi.stubGlobal('fetch', fetchMock)
    const injector = vi.fn<() => Record<string, string>>(() => ({ traceparent: 'from-propagator' }))
    setTraceHeaderInjector(injector)

    await apiClient.GET('/health/ready')

    expect(injector).not.toHaveBeenCalled()
    expect(requestOf(fetchMock).headers.get('traceparent')).toBeNull()
  })

  it('attaches no trace headers when the injector produces nothing', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    vi.stubGlobal('fetch', fetchMock)
    setTraceContext({ traceId: '4bf92f3577b34da6a3ce929d0e0e4736' })
    setTraceHeaderInjector(() => undefined)

    await apiClient.GET('/health/ready')

    expect(requestOf(fetchMock).headers.get('traceparent')).toBeNull()
  })

  it('maps ProblemDetails to an error carrying status, code and traceId', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn<typeof fetch>().mockResolvedValue(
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

    const error = await apiClient.GET('/health/ready').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(ApiProblemError)
    const problem = error as ApiProblemError
    expect(problem.status).toBe(503)
    expect(problem.code).toBe('platform.unavailable')
    expect(problem.traceId).toBe('4bf92f3577b34da6a3ce929d0e0e4736')
  })
})
