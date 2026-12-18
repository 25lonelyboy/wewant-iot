import { afterEach, describe, expect, expectTypeOf, it, vi } from 'vitest'

import {
  ApiProblemError,
  NetworkError,
  TimeoutError,
  UnexpectedResponseError,
  createApiClient,
} from '../index'
import type { ApiMiddleware } from '../index'

const baseUrl = 'http://api.local'

function jsonResponse(
  body: unknown,
  init: { status?: number; contentType?: string } = {},
): Response {
  return new Response(JSON.stringify(body), {
    status: init.status ?? 200,
    headers: { 'content-type': init.contentType ?? 'application/json' },
  })
}

function textResponse(text: string, status = 200): Response {
  return new Response(text, { status, headers: { 'content-type': 'text/plain' } })
}

function requestOf(fetchMock: ReturnType<typeof vi.fn<typeof fetch>>, index = 0): Request {
  return fetchMock.mock.calls[index]?.[0] as Request
}

function pendingUntilAbort(): typeof fetch {
  return (input) => {
    const request = input as Request
    return new Promise<Response>((_resolve, reject) => {
      if (request.signal.aborted) {
        reject(new DOMException('aborted', 'AbortError'))
        return
      }
      request.signal.addEventListener('abort', () =>
        reject(new DOMException('aborted', 'AbortError')),
      )
    })
  }
}

describe('createApiClient', () => {
  afterEach(() => {
    vi.useRealTimers()
  })

  it('returns the resource directly for JSON success responses', async () => {
    // 当前契约只有文本健康检查；这里用 JSON 响应验证成功体解析路径。
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(jsonResponse({ id: 'device-1' }))
    const client = createApiClient({ baseUrl, fetch: fetchMock })

    const data = (await client.GET('/health/live')) as unknown as { id: string }

    expect(data).toEqual({ id: 'device-1' })
    expect(requestOf(fetchMock).url).toBe(`${baseUrl}/health/live`)
  })

  it('maps a malformed JSON success body to UnexpectedResponseError', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValue(
        new Response('{not-json', {
          status: 200,
          headers: { 'content-type': 'application/json' },
        }),
      )
    const client = createApiClient({ baseUrl, fetch: fetchMock })

    const error = await client.GET('/health/live').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(UnexpectedResponseError)
    expect((error as UnexpectedResponseError).status).toBe(200)
  })

  it('returns undefined for empty success bodies', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 204 }))
    const client = createApiClient({ baseUrl, fetch: fetchMock })

    await expect(client.GET('/health/ready')).resolves.toBeUndefined()
  })

  it('returns plain-text success responses as-is', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const client = createApiClient({ baseUrl, fetch: fetchMock })

    const ready = await client.GET('/health/ready')

    expect(ready).toBe('Healthy')
    expectTypeOf(ready).toEqualTypeOf<string>()
  })

  it('maps ProblemDetails to an error carrying status, stable code and traceId', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(
      jsonResponse(
        {
          type: 'about:blank',
          title: 'Service Unavailable',
          status: 503,
          detail: 'readiness check failed',
          code: 'platform.unavailable',
          traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
        },
        { status: 503, contentType: 'application/problem+json' },
      ),
    )
    const client = createApiClient({ baseUrl, fetch: fetchMock })

    const error = await client.GET('/health/ready').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(ApiProblemError)
    const problem = error as ApiProblemError
    expect(problem.status).toBe(503)
    expect(problem.code).toBe('platform.unavailable')
    expect(problem.traceId).toBe('4bf92f3577b34da6a3ce929d0e0e4736')
  })

  it('carries the Retry-After delay in seconds on ProblemDetails errors', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(
      new Response(
        JSON.stringify({
          type: 'about:blank',
          title: 'Too Many Requests',
          status: 429,
          code: 'platform.too-many-attempts',
          traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
        }),
        {
          status: 429,
          headers: { 'content-type': 'application/problem+json', 'retry-after': '30' },
        },
      ),
    )
    const client = createApiClient({ baseUrl, fetch: fetchMock })

    const error = await client.GET('/health/ready').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(ApiProblemError)
    expect((error as ApiProblemError).retryAfterSeconds).toBe(30)
  })

  it('keeps the HTTP status for non-ProblemDetails failure responses', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Unhealthy', 503))
    const client = createApiClient({ baseUrl, fetch: fetchMock })

    const error = await client.GET('/health/ready').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(UnexpectedResponseError)
    expect((error as UnexpectedResponseError).status).toBe(503)
  })

  it('reports network failures as a distinct error type', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockRejectedValue(new TypeError('Failed to fetch'))
    const client = createApiClient({ baseUrl, fetch: fetchMock })

    await expect(client.GET('/health/ready')).rejects.toBeInstanceOf(NetworkError)
  })

  it('reports the default ten-second timeout as TimeoutError', async () => {
    vi.useFakeTimers()
    const client = createApiClient({ baseUrl, fetch: vi.fn<typeof fetch>(pendingUntilAbort()) })

    const outcome = client.GET('/health/ready').catch((reason: unknown) => reason)
    await vi.advanceTimersByTimeAsync(10_000)
    expect(await outcome).toBeInstanceOf(TimeoutError)
  })

  it('allows a per-call timeout to override the default', async () => {
    vi.useFakeTimers()
    const client = createApiClient({ baseUrl, fetch: vi.fn<typeof fetch>(pendingUntilAbort()) })

    const outcome = client
      .GET('/health/ready', { timeoutMs: 50 })
      .catch((reason: unknown) => reason)
    await vi.advanceTimersByTimeAsync(50)
    expect(await outcome).toBeInstanceOf(TimeoutError)
  })

  it('propagates an already-aborted caller signal unchanged without fetching', async () => {
    const controller = new AbortController()
    controller.abort()
    const fetchMock = vi.fn<typeof fetch>()
    const client = createApiClient({ baseUrl, fetch: fetchMock })

    await expect(
      client.GET('/health/ready', { signal: controller.signal }),
    ).rejects.toMatchObject({ name: 'AbortError' })
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('propagates caller cancellation during a request unchanged', async () => {
    const controller = new AbortController()
    const client = createApiClient({ baseUrl, fetch: vi.fn<typeof fetch>(pendingUntilAbort()) })

    const pending = client.GET('/health/ready', { signal: controller.signal })
    controller.abort()

    await expect(pending).rejects.toMatchObject({ name: 'AbortError' })
  })

  it('merges headers from getHeaders into each request', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const client = createApiClient({
      baseUrl,
      fetch: fetchMock,
      getHeaders: () => ({ traceparent: 'from-propagator' }),
    })

    await client.GET('/health/ready')

    expect(requestOf(fetchMock).headers.get('traceparent')).toBe('from-propagator')
  })

  it('keeps a header explicitly set by the caller', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const client = createApiClient({
      baseUrl,
      fetch: fetchMock,
      getHeaders: () => ({ traceparent: 'from-propagator' }),
    })

    await client.GET('/health/ready', { headers: { traceparent: 'from-caller' } })

    expect(requestOf(fetchMock).headers.get('traceparent')).toBe('from-caller')
  })

  it('adds no injected headers when getHeaders produces nothing', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const client = createApiClient({ baseUrl, fetch: fetchMock, getHeaders: () => undefined })

    await client.GET('/health/ready')

    expect(requestOf(fetchMock).headers.get('traceparent')).toBeNull()
  })

  it('runs caller middleware registered through use', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const client = createApiClient({ baseUrl, fetch: fetchMock })
    const middleware: ApiMiddleware = {
      onRequest({ request }) {
        const headers = new Headers(request.headers)
        headers.set('authorization', 'Bearer token')
        return new Request(request, { headers })
      },
    }

    client.use(middleware)
    await client.GET('/health/ready')

    expect(requestOf(fetchMock).headers.get('authorization')).toBe('Bearer token')
  })
})
