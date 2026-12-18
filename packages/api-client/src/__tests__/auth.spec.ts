import { describe, expect, it, vi } from 'vitest'

import { ApiProblemError, createApiClient, createAuthMiddleware } from '../index'
import type {
  AccessTokenProvider,
  AuthCoordination,
  AuthLogoutHandler,
  AuthMiddlewareOptions,
  AuthRefreshHandler,
} from '../index'

const baseUrl = 'http://api.local'

function deferred<T>(): {
  promise: Promise<T>
  resolve: (value: T) => void
  reject: (reason: unknown) => void
} {
  let resolve!: (value: T) => void
  let reject!: (reason: unknown) => void
  const promise = new Promise<T>((res, rej) => {
    resolve = res
    reject = rej
  })
  return { promise, resolve, reject }
}

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

function textResponse(text: string, status = 200): Response {
  return new Response(text, { status, headers: { 'content-type': 'text/plain' } })
}

function problemResponse(status: number, code: string): Response {
  return new Response(
    JSON.stringify({
      type: 'about:blank',
      title: 'Error',
      status,
      code,
      traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
    }),
    { status, headers: { 'content-type': 'application/problem+json' } },
  )
}

function requestOf(fetchMock: ReturnType<typeof vi.fn<typeof fetch>>, index = 0): Request {
  return fetchMock.mock.calls[index]?.[0] as Request
}

function authClient(
  fetchMock: ReturnType<typeof vi.fn<typeof fetch>>,
  overrides: Partial<AuthMiddlewareOptions> = {},
) {
  const getAccessToken = vi.fn<AccessTokenProvider>(overrides.getAccessToken ?? (() => 'token-1'))
  const refresh = vi.fn<AuthRefreshHandler>(overrides.refresh ?? (() => Promise.resolve(true)))
  const onLogout = vi.fn<AuthLogoutHandler>(overrides.onLogout ?? (() => undefined))
  const client = createApiClient({ baseUrl, fetch: fetchMock })
  client.use(
    createAuthMiddleware({
      getAccessToken,
      refresh,
      onLogout,
      ...(overrides.coordination ? { coordination: overrides.coordination } : {}),
    }),
  )
  return { client, getAccessToken, refresh, onLogout }
}

describe('createAuthMiddleware', () => {
  it('attaches the in-memory access token as a Bearer header', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const { client } = authClient(fetchMock, { getAccessToken: () => 'token-1' })

    await client.GET('/health/ready')

    expect(requestOf(fetchMock).headers.get('authorization')).toBe('Bearer token-1')
  })

  it('does not override an Authorization header set explicitly by the caller', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(textResponse('Healthy'))
    const { client } = authClient(fetchMock)

    await client.GET('/health/ready', { headers: { authorization: 'Bearer caller-token' } })

    expect(requestOf(fetchMock).headers.get('authorization')).toBe('Bearer caller-token')
  })

  it('uses credentials include on auth endpoints only', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(jsonResponse({}))
      .mockResolvedValueOnce(jsonResponse({ id: 'account-1' }))
      .mockResolvedValueOnce(textResponse('Healthy'))
    const { client } = authClient(fetchMock)

    await client.POST('/api/v1/auth/login', {
      body: { username: 'operator', password: 'correct-horse-battery' },
    })
    await client.GET('/api/v1/auth/me')
    await client.GET('/health/ready')

    expect(requestOf(fetchMock, 0).credentials).toBe('include')
    expect(requestOf(fetchMock, 0).headers.get('authorization')).toBeNull()
    expect(requestOf(fetchMock, 1).credentials).toBe('include')
    expect(requestOf(fetchMock, 1).headers.get('authorization')).toBe('Bearer token-1')
    expect(requestOf(fetchMock, 2).credentials).not.toBe('include')
  })

  it('refreshes once on a 401 and retries the original request with the new token', async () => {
    let token = 'token-1'
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
      .mockResolvedValueOnce(textResponse('Healthy'))
    const refresh = vi.fn<AuthRefreshHandler>(() => {
      token = 'token-2'
      return Promise.resolve(true)
    })
    const { client } = authClient(fetchMock, { getAccessToken: () => token, refresh })

    await expect(client.GET('/health/ready')).resolves.toBe('Healthy')

    expect(refresh).toHaveBeenCalledTimes(1)
    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(requestOf(fetchMock, 0).headers.get('authorization')).toBe('Bearer token-1')
    expect(requestOf(fetchMock, 1).headers.get('authorization')).toBe('Bearer token-2')
    expect(requestOf(fetchMock, 1).url).toBe(`${baseUrl}/health/ready`)
  })

  it('single-flights concurrent 401 responses into one refresh', async () => {
    let token = 'token-1'
    const first = deferred<Response>()
    const second = deferred<Response>()
    const gate = deferred<boolean>()
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockImplementationOnce(() => first.promise)
      .mockImplementationOnce(() => second.promise)
      .mockResolvedValueOnce(textResponse('Healthy'))
      .mockResolvedValueOnce(textResponse('Healthy'))
    const refresh = vi.fn<AuthRefreshHandler>(async () => {
      const renewed = await gate.promise
      if (renewed) token = 'token-2'
      return renewed
    })
    const { client } = authClient(fetchMock, { getAccessToken: () => token, refresh })

    const pending = [
      client.GET('/health/ready'),
      client.GET('/health/ready'),
    ]
    first.resolve(problemResponse(401, 'platform.unauthenticated'))
    second.resolve(problemResponse(401, 'platform.unauthenticated'))
    await vi.waitFor(() => expect(refresh).toHaveBeenCalledTimes(1))

    gate.resolve(true)
    await expect(Promise.all(pending)).resolves.toEqual(['Healthy', 'Healthy'])

    expect(refresh).toHaveBeenCalledTimes(1)
    expect(fetchMock).toHaveBeenCalledTimes(4)
    expect(requestOf(fetchMock, 2).headers.get('authorization')).toBe('Bearer token-2')
    expect(requestOf(fetchMock, 3).headers.get('authorization')).toBe('Bearer token-2')
  })

  it('retries at most once and surfaces a second 401 without looping', async () => {
    let token = 'token-1'
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
    const refresh = vi.fn<AuthRefreshHandler>(() => {
      token = 'token-2'
      return Promise.resolve(true)
    })
    const { client, onLogout } = authClient(fetchMock, { getAccessToken: () => token, refresh })

    const error = await client.GET('/health/ready').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(ApiProblemError)
    expect((error as ApiProblemError).status).toBe(401)
    expect(refresh).toHaveBeenCalledTimes(1)
    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(onLogout).not.toHaveBeenCalled()
  })

  it('calls logout once and does not retry when refresh reports failure', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
    const broadcastLogout = vi.fn<() => void>()
    const { client, refresh, onLogout } = authClient(fetchMock, {
      refresh: () => Promise.resolve(false),
      coordination: { broadcastLogout },
    })

    const error = await client.GET('/health/ready').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(ApiProblemError)
    expect((error as ApiProblemError).status).toBe(401)
    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect(refresh).toHaveBeenCalledTimes(1)
    expect(onLogout).toHaveBeenCalledTimes(1)
    expect(broadcastLogout).toHaveBeenCalledTimes(1)
  })

  it('treats a rejected refresh or serializer as a failed refresh', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
    const coordination: AuthCoordination = {
      serializeRefresh: () => Promise.reject(new Error('lock failed')),
      broadcastLogout: vi.fn<() => void>(),
    }
    const { client, refresh, onLogout } = authClient(fetchMock, { coordination })

    const error = await client.GET('/health/ready').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(ApiProblemError)
    expect(refresh).not.toHaveBeenCalled()
    expect(onLogout).toHaveBeenCalledTimes(1)
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('calls logout once when concurrent 401 responses share a failed refresh', async () => {
    const first = deferred<Response>()
    const second = deferred<Response>()
    const gate = deferred<boolean>()
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockImplementationOnce(() => first.promise)
      .mockImplementationOnce(() => second.promise)
    const refresh = vi.fn<AuthRefreshHandler>(async () => await gate.promise)
    const { client, onLogout } = authClient(fetchMock, { refresh })

    const pending = [
      client.GET('/health/ready').catch((reason: unknown) => reason),
      client.GET('/health/ready').catch((reason: unknown) => reason),
    ]
    first.resolve(problemResponse(401, 'platform.unauthenticated'))
    second.resolve(problemResponse(401, 'platform.unauthenticated'))
    await vi.waitFor(() => expect(refresh).toHaveBeenCalledTimes(1))

    gate.resolve(false)
    const outcomes = await Promise.all(pending)

    expect(outcomes.every((outcome) => outcome instanceof ApiProblemError)).toBe(true)
    expect(refresh).toHaveBeenCalledTimes(1)
    expect(onLogout).toHaveBeenCalledTimes(1)
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it('does not refresh or retry the refresh endpoint itself', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
    const { client, refresh, onLogout } = authClient(fetchMock)

    const error = await client.POST('/api/v1/auth/refresh').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(ApiProblemError)
    expect((error as ApiProblemError).status).toBe(401)
    expect(refresh).not.toHaveBeenCalled()
    expect(onLogout).not.toHaveBeenCalled()
    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect(requestOf(fetchMock).credentials).toBe('include')
    expect(requestOf(fetchMock).headers.get('authorization')).toBeNull()
  })

  it('does not refresh a request whose Authorization was set explicitly', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
    const { client, refresh, onLogout } = authClient(fetchMock)

    const error = await client
      .GET('/health/ready', { headers: { authorization: 'Bearer caller-token' } })
      .catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(ApiProblemError)
    expect(refresh).not.toHaveBeenCalled()
    expect(onLogout).not.toHaveBeenCalled()
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('runs refresh through the injected serializer and skips logout broadcast on success', async () => {
    let token = 'token-1'
    const calls: string[] = []
    const coordination: AuthCoordination = {
      serializeRefresh: async <T>(task: () => Promise<T>): Promise<T> => {
        calls.push('enter')
        const result = await task()
        calls.push('exit')
        return result
      },
      broadcastLogout: vi.fn<() => void>(),
    }
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
      .mockResolvedValueOnce(textResponse('Healthy'))
    const refresh = vi.fn<AuthRefreshHandler>(() => {
      calls.push('refresh')
      token = 'token-2'
      return Promise.resolve(true)
    })
    const { client } = authClient(fetchMock, { getAccessToken: () => token, refresh, coordination })

    await expect(client.GET('/health/ready')).resolves.toBe('Healthy')

    expect(calls).toEqual(['enter', 'refresh', 'exit'])
    expect(coordination.broadcastLogout).not.toHaveBeenCalled()
  })

  it('does not refresh or call logout when the request carried no access token', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
    const { client, refresh, onLogout } = authClient(fetchMock, {
      getAccessToken: () => null,
    })

    const error = await client.GET('/api/v1/auth/me').catch((reason: unknown) => reason)

    expect(error).toBeInstanceOf(ApiProblemError)
    expect(refresh).not.toHaveBeenCalled()
    expect(onLogout).not.toHaveBeenCalled()
    expect(fetchMock).toHaveBeenCalledTimes(1)
    expect(requestOf(fetchMock).headers.get('authorization')).toBeNull()
  })

  it('re-checks the token after acquiring the cross-tab serializer before refreshing', async () => {
    let token = 'token-1'
    const serializeCalls: string[] = []
    const coordination: AuthCoordination = {
      serializeRefresh: <T>(task: () => Promise<T>): Promise<T> => {
        serializeCalls.push('enter')
        token = 'token-2'
        return task()
      },
    }
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
      .mockResolvedValueOnce(textResponse('Healthy'))
    const refresh = vi.fn<AuthRefreshHandler>(() => Promise.resolve(true))
    const { client } = authClient(fetchMock, { getAccessToken: () => token, refresh, coordination })

    await expect(client.GET('/health/ready')).resolves.toBe('Healthy')

    expect(serializeCalls).toEqual(['enter'])
    expect(refresh).not.toHaveBeenCalled()
    expect(requestOf(fetchMock, 1).headers.get('authorization')).toBe('Bearer token-2')
  })

  it('propagates caller cancellation while waiting for refresh', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
    const gate = deferred<boolean>()
    const refresh = vi.fn<AuthRefreshHandler>(async () => await gate.promise)
    const { client } = authClient(fetchMock, { refresh })
    const controller = new AbortController()

    const pending = client
      .GET('/health/ready', { signal: controller.signal })
      .catch((reason: unknown) => reason)
    await vi.waitFor(() => expect(refresh).toHaveBeenCalledTimes(1))
    controller.abort()

    const error = await pending
    expect(error).toMatchObject({ name: 'AbortError' })
    expect(fetchMock).toHaveBeenCalledTimes(1)
    gate.resolve(true)
  })

  it('retries with headers injected by the built-in header middleware', async () => {
    let token = 'token-1'
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
      .mockResolvedValueOnce(textResponse('Healthy'))
    const client = createApiClient({
      baseUrl,
      fetch: fetchMock,
      getHeaders: () => ({ traceparent: 'from-propagator' }),
    })
    client.use(
      createAuthMiddleware({
        getAccessToken: () => token,
        refresh: () => {
          token = 'token-2'
          return Promise.resolve(true)
        },
        onLogout: () => undefined,
      }),
    )

    await expect(client.GET('/health/ready')).resolves.toBe('Healthy')

    expect(requestOf(fetchMock, 0).headers.get('traceparent')).toBe('from-propagator')
    expect(requestOf(fetchMock, 1).headers.get('traceparent')).toBe('from-propagator')
    expect(requestOf(fetchMock, 1).headers.get('authorization')).toBe('Bearer token-2')
  })

  it('replays the original method, body and auth headers when retrying', async () => {
    let token = 'token-1'
    const body = { currentPassword: 'old-password', newPassword: 'new-password' }
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(problemResponse(401, 'platform.unauthenticated'))
      .mockResolvedValueOnce(jsonResponse({}))
    const refresh = vi.fn<AuthRefreshHandler>(() => {
      token = 'token-2'
      return Promise.resolve(true)
    })
    const { client } = authClient(fetchMock, { getAccessToken: () => token, refresh })

    await client.POST('/api/v1/auth/password-changes', { body })

    const retry = requestOf(fetchMock, 1)
    expect(retry.method).toBe('POST')
    await expect(retry.json()).resolves.toEqual(body)
    expect(retry.headers.get('authorization')).toBe('Bearer token-2')
    expect(retry.headers.get('content-type')).toBe('application/json')
    expect(retry.credentials).toBe('include')
  })

  it('retries with a token already rotated by another request instead of refreshing again', async () => {
    let token = 'token-1'
    const first = deferred<Response>()
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockImplementationOnce(() => first.promise)
      .mockResolvedValueOnce(textResponse('Healthy'))
    const refresh = vi.fn<AuthRefreshHandler>(() => Promise.resolve(true))
    const { client } = authClient(fetchMock, { getAccessToken: () => token, refresh })

    const pending = client.GET('/health/ready')
    await vi.waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(1))
    token = 'token-2'
    first.resolve(problemResponse(401, 'platform.unauthenticated'))

    await expect(pending).resolves.toBe('Healthy')
    expect(refresh).not.toHaveBeenCalled()
    expect(requestOf(fetchMock, 1).headers.get('authorization')).toBe('Bearer token-2')
  })
})
