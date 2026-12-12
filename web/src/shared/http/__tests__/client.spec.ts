import { afterEach, describe, expect, it, vi } from 'vitest'

import { setTraceContext, setTraceHeaderInjector } from '@/shared/logging/trace-context'
import type { TraceHeaderInjector } from '@/shared/logging/trace-context'

import { http } from '../client'
import { ApiProblemError, NetworkError, TimeoutError, UnexpectedResponseError } from '../errors'

function jsonResponse(body: unknown, init: ResponseInit = {}): Response {
  const headers = new Headers(init.headers)
  headers.set('content-type', 'application/json')
  return new Response(JSON.stringify(body), { ...init, headers })
}

describe('http.get', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    setTraceContext(undefined)
    setTraceHeaderInjector(undefined)
  })

  it('returns the resource directly for successful responses', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(jsonResponse({ id: 'device-1' }))
    vi.stubGlobal('fetch', fetchMock)

    await expect(http.get('/devices/device-1')).resolves.toEqual({ id: 'device-1' })
    expect(fetchMock).toHaveBeenCalledWith(
      '/devices/device-1',
      expect.objectContaining({ method: 'GET' }),
    )
  })

  it('returns plain-text success responses as-is', async () => {
    vi.stubGlobal(
      'fetch',
      vi
        .fn()
        .mockResolvedValue(
          new Response('Healthy', { status: 200, headers: { 'content-type': 'text/plain' } }),
        ),
    )

    await expect(http.get<string>('/health/ready')).resolves.toBe('Healthy')
  })

  it('maps ProblemDetails to an error carrying the HTTP status, stable code and traceId', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue(
        jsonResponse(
          {
            type: 'about:blank',
            title: 'Service Unavailable',
            status: 503,
            detail: 'readiness check failed',
            code: 'platform.unavailable',
            traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
          },
          { status: 503 },
        ),
      ),
    )

    const error = await http.get('/health/ready').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(ApiProblemError)
    const problem = error as ApiProblemError
    expect(problem.status).toBe(503)
    expect(problem.code).toBe('platform.unavailable')
    expect(problem.traceId).toBe('4bf92f3577b34da6a3ce929d0e0e4736')
  })

  it('keeps the HTTP status for non-ProblemDetails failure responses', async () => {
    vi.stubGlobal(
      'fetch',
      vi
        .fn()
        .mockResolvedValue(
          new Response('Unhealthy', { status: 503, headers: { 'content-type': 'text/plain' } }),
        ),
    )

    const error = await http.get('/health/ready').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(UnexpectedResponseError)
    expect((error as UnexpectedResponseError).status).toBe(503)
  })

  it('reports network failures as a distinct error type', async () => {
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('Failed to fetch')))

    await expect(http.get('/health/ready')).rejects.toBeInstanceOf(NetworkError)
  })

  it('reports timeouts as a distinct error type', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(
        (_url: string, init?: RequestInit) =>
          new Promise<Response>((_resolve, reject) => {
            init?.signal?.addEventListener('abort', () =>
              reject(new DOMException('aborted', 'AbortError')),
            )
          }),
      ),
    )

    await expect(http.get('/health/ready', { timeoutMs: 10 })).rejects.toBeInstanceOf(TimeoutError)
  })

  it('does not attach traceparent without a trace context', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(jsonResponse({ ok: true }))
    vi.stubGlobal('fetch', fetchMock)
    const injector = vi.fn<TraceHeaderInjector>(() => ({ traceparent: 'from-propagator' }))
    setTraceHeaderInjector(injector)

    await http.get('/health/ready')

    expect(injector).not.toHaveBeenCalled()
    expect(fetchMock.mock.calls[0]?.[1]?.headers).toBeUndefined()
  })

  it('merges headers produced by the injector when a trace context exists', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(jsonResponse({ ok: true }))
    vi.stubGlobal('fetch', fetchMock)
    setTraceContext({ traceId: '4bf92f3577b34da6a3ce929d0e0e4736' })
    setTraceHeaderInjector(() => ({ traceparent: 'from-propagator' }))

    await http.get('/health/ready')

    const init = fetchMock.mock.calls[0]?.[1]
    expect(new Headers(init?.headers).get('traceparent')).toBe('from-propagator')
  })

  it('omits trace headers when the injector produces nothing', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(jsonResponse({ ok: true }))
    vi.stubGlobal('fetch', fetchMock)
    setTraceContext({ traceId: '4bf92f3577b34da6a3ce929d0e0e4736' })
    setTraceHeaderInjector(() => undefined)

    await http.get('/health/ready')

    expect(fetchMock.mock.calls[0]?.[1]?.headers).toBeUndefined()
  })

  it('sends no headers when only a trace context exists', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(jsonResponse({ ok: true }))
    vi.stubGlobal('fetch', fetchMock)
    setTraceContext({ traceId: '4bf92f3577b34da6a3ce929d0e0e4736' })

    await http.get('/health/ready')

    expect(fetchMock.mock.calls[0]?.[1]?.headers).toBeUndefined()
  })

  it('propagates AbortError unchanged for cancellation signals', async () => {
    const controller = new AbortController()
    controller.abort()
    vi.stubGlobal(
      'fetch',
      vi.fn(
        (_url: string, init?: RequestInit) =>
          new Promise<Response>((_resolve, reject) => {
            if (init?.signal?.aborted) reject(new DOMException('aborted', 'AbortError'))
          }),
      ),
    )

    await expect(http.get('/health/ready', { signal: controller.signal })).rejects.toMatchObject({
      name: 'AbortError',
    })
  })
})
