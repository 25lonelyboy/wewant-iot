import { nextTick } from 'vue'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory } from 'vue-router'

import { createAppShell } from '../create-app'
import { createAppRouter } from '../router'
import type { LogRecord } from '@/shared/logging'
import { setLogSink } from '@/shared/logging/sink'

const account = {
  id: '018f5a00-0000-7000-8000-000000000001',
  username: 'operator',
  displayName: '操作员甲',
  status: 'active',
  passwordChangeRequired: false,
}

function sessionGrant(accessToken = 'token-1') {
  return {
    accessToken,
    tokenType: 'Bearer',
    accessTokenExpiresAt: '2026-12-18T00:15:00.000Z',
    account,
  }
}

function jsonResponse(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json' },
  })
}

function problemResponse(
  status: number,
  code: string,
  headers: Record<string, string> = {},
): Response {
  return new Response(
    JSON.stringify({
      type: 'about:blank',
      title: 'Error',
      status,
      code,
      traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
    }),
    { status, headers: { 'content-type': 'application/problem+json', ...headers } },
  )
}

function requestOf(fetchMock: ReturnType<typeof vi.fn<typeof fetch>>, index: number): Request {
  return fetchMock.mock.calls[index]?.[0] as Request
}

function requestsTo(
  fetchMock: ReturnType<typeof vi.fn<typeof fetch>>,
  pathname: string,
): Request[] {
  return fetchMock.mock.calls
    .map((call) => call[0] as Request)
    .filter((request) => new URL(request.url).pathname === pathname)
}

function routeOf(fetchMock: ReturnType<typeof vi.fn<typeof fetch>>): string[] {
  return fetchMock.mock.calls.map((call) => {
    const request = call[0] as Request
    return `${request.method} ${new URL(request.url).pathname}`
  })
}

function createRouterAt(path: string) {
  const history = createMemoryHistory()
  history.replace(path)
  return createAppRouter(history)
}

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

function textResponse(text: string, status = 200): Response {
  return new Response(text, { status, headers: { 'content-type': 'text/plain' } })
}

async function typeInto(input: HTMLInputElement, value: string): Promise<void> {
  input.value = value
  input.dispatchEvent(new Event('input', { bubbles: true }))
  await nextTick()
}

function requireInput(root: ParentNode, name: string): HTMLInputElement {
  const input = root.querySelector<HTMLInputElement>(`input[name="${name}"]`)
  if (!input) throw new Error(`找不到输入框：${name}`)
  return input
}

async function openAccountMenu(root: ParentNode): Promise<void> {
  const trigger = root.querySelector<HTMLElement>('[data-testid="account-menu-trigger"]')
  if (!trigger) throw new Error('找不到账号菜单入口')
  trigger.click()
  await nextTick()
}

async function clickMenuItem(root: ParentNode, testId: string): Promise<void> {
  await vi.waitFor(() => {
    expect(root.querySelector(`[data-testid="${testId}"]`)).not.toBeNull()
  })
  root.querySelector<HTMLElement>(`[data-testid="${testId}"]`)?.click()
  await nextTick()
}

describe('web authentication flow', () => {
  let dispose: (() => void) | undefined

  afterEach(() => {
    dispose?.()
    dispose = undefined
    vi.unstubAllGlobals()
    vi.unstubAllEnvs()
    setLogSink(undefined)
  })

  async function mountAt(path: string) {
    const router = createRouterAt(path)
    const { app } = createAppShell(router)
    const root = document.createElement('div')
    document.body.append(root)
    app.mount(root)
    await router.isReady()
    await nextTick()
    dispose = () => {
      app.unmount()
      root.remove()
    }
    return { root, router }
  }

  it('redirects unauthenticated visitors to the login page with the original path', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValue(problemResponse(401, 'platform.unauthenticated'))
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/system-status?tab=1')

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('login')
    })
    expect(router.currentRoute.value.query.redirect).toBe('/system-status?tab=1')
    expect(root.querySelector('nav')).toBeNull()
    expect(root.textContent).toContain('登录')
    expect(requestOf(fetchMock, 0).method).toBe('POST')
    expect(new URL(requestOf(fetchMock, 0).url).pathname).toBe('/api/v1/auth/refresh')
    expect(requestOf(fetchMock, 0).credentials).toBe('include')
    expect(requestsTo(fetchMock, '/api/v1/auth/refresh')).toHaveLength(1)
  })

  it('logs in, disables submission while pending, toggles password visibility and returns to the original path', async () => {
    const loginGate = deferred<Response>()
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(problemResponse(401, 'platform.unauthenticated'))
      }
      if (pathname === '/api/v1/auth/login') return loginGate.promise
      if (pathname === '/health/ready') return Promise.resolve(textResponse('Healthy'))
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/system-status?tab=1')
    await vi.waitFor(() => expect(router.currentRoute.value.name).toBe('login'))

    const username = root.querySelector<HTMLInputElement>('input[name="username"]')
    const password = root.querySelector<HTMLInputElement>('input[name="password"]')
    const showPassword = root.querySelector<HTMLInputElement>('input[type="checkbox"]')
    expect(username).not.toBeNull()
    expect(password).not.toBeNull()
    expect(showPassword).not.toBeNull()
    expect(password?.type).toBe('password')

    showPassword?.click()
    await nextTick()
    expect(password?.type).toBe('text')

    await typeInto(requireInput(root, 'username'), 'operator')
    await typeInto(requireInput(root, 'password'), 'correct-horse-battery-staple')

    const submit = root.querySelector<HTMLButtonElement>('button[type="submit"]')
    expect(submit).not.toBeNull()
    submit?.click()
    await vi.waitFor(() => expect(requestOf(fetchMock, 1).method).toBe('POST'))
    expect(submit?.disabled).toBe(true)

    loginGate.resolve(jsonResponse(sessionGrant('token-login')))
    await vi.waitFor(() => {
      expect(router.currentRoute.value.fullPath).toBe('/system-status?tab=1')
    })
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })

    const loginRequest = requestOf(fetchMock, 1)
    expect(new URL(loginRequest.url).pathname).toBe('/api/v1/auth/login')
    expect(loginRequest.credentials).toBe('include')
    expect(loginRequest.headers.get('authorization')).toBeNull()
    await expect(loginRequest.json()).resolves.toEqual({
      username: 'operator',
      password: 'correct-horse-battery-staple',
    })
    expect(root.textContent).toContain('操作员甲')
    expect(requestsTo(fetchMock, '/health/ready')[0]?.headers.get('authorization')).toBe(
      'Bearer token-login',
    )
  })

  it.each([
    ['platform.invalid-credentials', 401, {}, '登录名或登录密码不正确'],
    ['platform.validation-failed', 400, {}, '填写内容有误，请检查后重试'],
    ['platform.too-many-attempts', 429, { 'retry-after': '45' }, '尝试太频繁，请在 45 秒后重试'],
  ])(
    'shows the stable Chinese copy for %s',
    async (code, status, headers, expectedCopy) => {
      const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
        const request = input as Request
        const pathname = new URL(request.url).pathname
        if (pathname === '/api/v1/auth/refresh') {
          return Promise.resolve(problemResponse(401, 'platform.unauthenticated'))
        }
        if (pathname === '/api/v1/auth/login') {
          return Promise.resolve(problemResponse(status, code, headers))
        }
        return Promise.resolve(problemResponse(404, 'platform.not-found'))
      })
      vi.stubGlobal('fetch', fetchMock)

      const { root, router } = await mountAt('/login')
      await typeInto(requireInput(root, 'username'), 'operator')
      await typeInto(requireInput(root, 'password'), 'wrong-password')
      root.querySelector<HTMLButtonElement>('button[type="submit"]')?.click()

      await vi.waitFor(() => {
        expect(root.querySelector('[data-testid="login-error"]')?.textContent?.trim()).toBe(
          expectedCopy,
        )
      })
      expect(router.currentRoute.value.name).toBe('login')
      await vi.waitFor(() => {
        expect(root.querySelector<HTMLButtonElement>('button[type="submit"]')?.disabled).toBe(false)
      })
    },
  )

  it('rejects protocol-relative, external and login-page redirect targets after login', async () => {
    for (const target of ['//evil.example/path', 'https://evil.example/path', '/login/']) {
      const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
        const request = input as Request
        const pathname = new URL(request.url).pathname
        if (pathname === '/api/v1/auth/refresh') {
          return Promise.resolve(problemResponse(401, 'platform.unauthenticated'))
        }
        if (pathname === '/api/v1/auth/login') {
          return Promise.resolve(jsonResponse(sessionGrant()))
        }
        return Promise.resolve(problemResponse(404, 'platform.not-found'))
      })
      vi.stubGlobal('fetch', fetchMock)

      const { root, router } = await mountAt(`/login?redirect=${encodeURIComponent(target)}`)
      await typeInto(requireInput(root, 'username'), 'operator')
      await typeInto(requireInput(root, 'password'), 'passphrase-123456')
      root.querySelector<HTMLButtonElement>('button[type="submit"]')?.click()

      await vi.waitFor(() => {
        expect(router.currentRoute.value.name).toBe('home')
      })
      expect(router.currentRoute.value.fullPath).toBe('/')
      dispose?.()
      dispose = undefined
    }
  })

  it('sends authenticated visitors away from the login page to a valid internal redirect', async () => {    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(jsonResponse(sessionGrant('token-restored')))
      }
      if (pathname === '/health/ready') return Promise.resolve(textResponse('Healthy'))
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/login?redirect=%2Fsystem-status')

    await vi.waitFor(() => {
      expect(router.currentRoute.value.fullPath).toBe('/system-status')
    })
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })
    expect(root.querySelector('[data-testid="login-page"]')).toBeNull()
    expect(root.textContent).toContain('操作员甲')
  })

  it('sends authenticated visitors from the login page to home when no redirect is provided', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(jsonResponse(sessionGrant('token-restored')))
      }
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/login')

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('home')
    })
    expect(root.querySelector('[data-testid="login-page"]')).toBeNull()
    expect(root.textContent).toContain('暂无业务页面')
  })

  it('restores the session once before rendering a protected page', async () => {
    const restoreGate = deferred<Response>()
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') return restoreGate.promise
      if (pathname === '/health/ready') return Promise.resolve(textResponse('Healthy'))
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const router = createRouterAt('/system-status')
    const { app } = createAppShell(router)
    const root = document.createElement('div')
    document.body.append(root)
    app.mount(root)
    dispose = () => {
      app.unmount()
      root.remove()
    }
    await vi.waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/auth/refresh')).toHaveLength(1)
    })
    expect(root.querySelector('nav')).toBeNull()
    expect(root.querySelector('[data-testid="system-status"]')).toBeNull()
    expect(root.querySelector('[data-testid="login-page"]')).toBeNull()

    restoreGate.resolve(jsonResponse(sessionGrant('token-restored')))
    await router.isReady()
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })
    expect(router.currentRoute.value.fullPath).toBe('/system-status')
    expect(root.textContent).toContain('操作员甲')
    expect(requestsTo(fetchMock, '/api/v1/auth/refresh')).toHaveLength(1)
    expect(requestsTo(fetchMock, '/health/ready')[0]?.headers.get('authorization')).toBe(
      'Bearer token-restored',
    )
  })

  it('recovers from a business 401 by refreshing and retrying the original request once', async () => {
    let refreshCount = 0
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        refreshCount += 1
        return Promise.resolve(jsonResponse(sessionGrant(`token-${refreshCount}`)))
      }
      if (pathname === '/health/ready') {
        const authorization = request.headers.get('authorization')
        if (authorization === 'Bearer token-1') {
          return Promise.resolve(problemResponse(401, 'platform.unauthenticated'))
        }
        if (authorization === 'Bearer token-2') {
          return Promise.resolve(textResponse('Healthy'))
        }
      }
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/system-status')

    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })
    expect(router.currentRoute.value.fullPath).toBe('/system-status')
    expect(refreshCount).toBe(2)
    const readinessRequests = requestsTo(fetchMock, '/health/ready')
    expect(readinessRequests).toHaveLength(2)
    expect(readinessRequests[0]?.headers.get('authorization')).toBe('Bearer token-1')
    expect(readinessRequests[1]?.headers.get('authorization')).toBe('Bearer token-2')
    expect(routeOf(fetchMock)).toEqual([
      'POST /api/v1/auth/refresh',
      'GET /health/ready',
      'POST /api/v1/auth/refresh',
      'GET /health/ready',
    ])
  })

  it('clears state and returns to login with the current path when a 401 refresh fails', async () => {
    let refreshCount = 0
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        refreshCount += 1
        if (refreshCount === 1) {
          return Promise.resolve(jsonResponse(sessionGrant('token-1')))
        }
        return Promise.resolve(problemResponse(401, 'platform.unauthenticated'))
      }
      if (pathname === '/health/ready') {
        return Promise.resolve(problemResponse(401, 'platform.unauthenticated'))
      }
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/system-status')

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('login')
    })
    expect(router.currentRoute.value.query.redirect).toBe('/system-status')
    expect(root.querySelector('[data-testid="login-page"]')).not.toBeNull()
    expect(root.querySelector('nav')).toBeNull()
    expect(refreshCount).toBe(2)
    expect(requestsTo(fetchMock, '/api/v1/auth/refresh')).toHaveLength(2)
    expect(requestsTo(fetchMock, '/health/ready')).toHaveLength(1)
  })

  it('logs out, clears the query cache and returns to login', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(jsonResponse(sessionGrant('token-1')))
      }
      if (pathname === '/health/ready') return Promise.resolve(textResponse('Healthy'))
      if (pathname === '/api/v1/auth/logout') {
        return Promise.resolve(new Response(null, { status: 204 }))
      }
      if (pathname === '/api/v1/auth/login') {
        return Promise.resolve(jsonResponse(sessionGrant('token-2')))
      }
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/system-status')
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })

    await openAccountMenu(root)
    await clickMenuItem(root, 'logout-button')

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('login')
    })
    const logoutRequest = requestsTo(fetchMock, '/api/v1/auth/logout')[0]
    expect(logoutRequest?.method).toBe('POST')
    expect(logoutRequest?.credentials).toBe('include')
    expect(logoutRequest?.headers.get('authorization')).toBeNull()
    expect(root.querySelector('[data-testid="login-page"]')).not.toBeNull()
    expect(root.querySelector('nav')).toBeNull()

    await typeInto(requireInput(root, 'username'), 'operator')
    await typeInto(requireInput(root, 'password'), 'passphrase-123456')
    root.querySelector<HTMLButtonElement>('button[type="submit"]')?.click()
    await vi.waitFor(() => expect(router.currentRoute.value.name).toBe('home'))

    await router.push('/system-status')
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })
    const readinessRequests = requestsTo(fetchMock, '/health/ready')
    expect(readinessRequests).toHaveLength(2)
    expect(readinessRequests[1]?.headers.get('authorization')).toBe('Bearer token-2')
  })

  it('completes local cleanup even when the logout request fails', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(jsonResponse(sessionGrant('token-1')))
      }
      if (pathname === '/health/ready') return Promise.resolve(textResponse('Healthy'))
      if (pathname === '/api/v1/auth/logout') {
        return Promise.reject(new TypeError('Failed to fetch'))
      }
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/system-status')
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })
    await openAccountMenu(root)
    await clickMenuItem(root, 'logout-button')

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('login')
    })
    expect(root.querySelector('[data-testid="login-page"]')).not.toBeNull()
    expect(requestsTo(fetchMock, '/api/v1/auth/logout')).toHaveLength(1)

    await router.push('/system-status')
    expect(router.currentRoute.value.name).toBe('login')
  })

  it('keeps access tokens out of browser storage and credentials out of logs', async () => {
    const records: LogRecord[] = []
    setLogSink({ write: (record) => records.push(record) })
    const password = 'Sensitive Passphrase 12345'
    let attempt = 0
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(problemResponse(401, 'platform.unauthenticated'))
      }
      if (pathname === '/api/v1/auth/login') {
        attempt += 1
        if (attempt === 1) {
          return Promise.resolve(problemResponse(401, 'platform.invalid-credentials'))
        }
        return Promise.resolve(jsonResponse(sessionGrant('secret-access-token')))
      }
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/login')
    await typeInto(requireInput(root, 'username'), 'operator')
    await typeInto(requireInput(root, 'password'), password)
    root.querySelector<HTMLButtonElement>('button[type="submit"]')?.click()
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="login-error"]')).not.toBeNull()
    })

    root.querySelector<HTMLButtonElement>('button[type="submit"]')?.click()
    await vi.waitFor(() => expect(router.currentRoute.value.name).toBe('home'))

    const sessionEntries = Array.from({ length: sessionStorage.length }, (_, index) => {
      const key = sessionStorage.key(index)
      return [key, key === null ? null : sessionStorage.getItem(key)]
    })
    expect(localStorage.length).toBe(0)
    const serializedStorage = JSON.stringify(sessionEntries)
    expect(serializedStorage).not.toContain('secret-access-token')
    expect(serializedStorage).not.toContain(password)
    const serializedLogs = JSON.stringify(records)
    expect(serializedLogs).not.toContain(password)
    expect(serializedLogs).not.toContain('secret-access-token')
    expect(records.some((record) => record.event === 'auth.login.failed')).toBe(true)
  })
})
