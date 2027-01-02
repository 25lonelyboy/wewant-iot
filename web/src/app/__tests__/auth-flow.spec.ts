import { nextTick } from 'vue'
import { afterEach, describe, expect, it, vi } from 'vitest'

import type { LogRecord } from '@/shared/logging'
import type { ErrorCode } from '@/shared/http'
import { setLogSink } from '@/shared/logging/sink'

import {
  createFakeBackend,
  jsonResponse,
  mountApp,
  problemResponse,
  sessionGrant,
  textResponse,
} from '../testing'
import type { MountedApp } from '../testing'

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
  let mounted: MountedApp | undefined

  afterEach(() => {
    mounted?.dispose()
    mounted = undefined
    setLogSink(undefined)
  })

  it('redirects unauthenticated visitors to the login page with the original path', async () => {
    mounted = await mountApp({ path: '/system-status?tab=1', session: false })
    const { root, router, backend } = mounted

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('login')
    })
    expect(router.currentRoute.value.query.redirect).toBe('/system-status?tab=1')
    expect(root.querySelector('nav')).toBeNull()
    expect(root.textContent).toContain('登录')
    const refreshRequests = backend.requestsTo('/api/v1/auth/refresh')
    expect(refreshRequests).toHaveLength(1)
    expect(refreshRequests[0]?.method).toBe('POST')
    expect(refreshRequests[0]?.credentials).toBe('include')
  })

  it('logs in, disables submission while pending, toggles password visibility and returns to the original path', async () => {
    const loginGate = deferred<Response>()
    mounted = await mountApp({
      path: '/system-status?tab=1',
      session: false,
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/login', () => loginGate.promise)
          .on('GET', '/health/ready', () => textResponse('Healthy'))
      },
    })
    const { root, router, backend } = mounted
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
    await vi.waitFor(() =>
      expect(backend.requestsTo('/api/v1/auth/login')[0]?.method).toBe('POST'),
    )
    expect(submit?.disabled).toBe(true)

    loginGate.resolve(jsonResponse(sessionGrant('token-login')))
    await vi.waitFor(() => {
      expect(router.currentRoute.value.fullPath).toBe('/system-status?tab=1')
    })
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })

    const loginRequest = backend.requestsTo('/api/v1/auth/login')[0]
    expect(new URL(loginRequest?.url ?? 'about:blank').pathname).toBe('/api/v1/auth/login')
    expect(loginRequest?.credentials).toBe('include')
    expect(loginRequest?.headers.get('authorization')).toBeNull()
    await expect(loginRequest?.json()).resolves.toEqual({
      username: 'operator',
      password: 'correct-horse-battery-staple',
    })
    expect(root.textContent).toContain('操作员甲')
    expect(backend.requestsTo('/health/ready')[0]?.headers.get('authorization')).toBe(
      'Bearer token-login',
    )
  })

  it.each([
    ['platform.invalid-credentials', 401, {}, '登录名或密码不正确'],
    ['platform.validation-failed', 400, {}, '填写内容有误，请检查后重试'],
    ['platform.too-many-attempts', 429, { 'retry-after': '45' }, '尝试太频繁，请在 45 秒后重试'],
    ['platform.too-many-attempts', 429, {}, '尝试太频繁，请稍后再试'],
  ] as [ErrorCode, number, Record<string, string>, string][])(
    'shows the stable Chinese copy for %s',
    async (code, status, headers, expectedCopy) => {
      mounted = await mountApp({
        path: '/login',
        session: false,
        handle: (backend) => {
          backend.on('POST', '/api/v1/auth/login', () =>
            problemResponse(status, code, { headers }),
          )
        },
      })
      const { root, router } = mounted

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

  it('falls back to generic copy when the backend returns an unregistered code', async () => {
    mounted = await mountApp({
      path: '/login',
      session: false,
      handle: (backend) => {
        backend.on('POST', '/api/v1/auth/login', () =>
          problemResponse(500, 'platform.future-code' as ErrorCode),
        )
      },
    })
    const { root } = mounted

    await typeInto(requireInput(root, 'username'), 'operator')
    await typeInto(requireInput(root, 'password'), 'wrong-password')
    root.querySelector<HTMLButtonElement>('button[type="submit"]')?.click()

    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="login-error"]')?.textContent?.trim()).toBe(
        '操作失败，请稍后重试',
      )
    })
  })

  it('rejects protocol-relative, external and login-page redirect targets after login', async () => {
    for (const target of ['//evil.example/path', 'https://evil.example/path', '/login/']) {
      mounted = await mountApp({
        path: `/login?redirect=${encodeURIComponent(target)}`,
        session: false,
        handle: (backend) => {
          backend.on('POST', '/api/v1/auth/login', () => jsonResponse(sessionGrant()))
        },
      })
      const { root, router } = mounted

      await typeInto(requireInput(root, 'username'), 'operator')
      await typeInto(requireInput(root, 'password'), 'passphrase-123456')
      root.querySelector<HTMLButtonElement>('button[type="submit"]')?.click()

      await vi.waitFor(() => {
        expect(router.currentRoute.value.name).toBe('home')
      })
      expect(router.currentRoute.value.fullPath).toBe('/')
      mounted.dispose()
      mounted = undefined
    }
  })

  it('sends authenticated visitors away from the login page to a valid internal redirect', async () => {
    mounted = await mountApp({
      path: '/login?redirect=%2Fsystem-status',
      session: sessionGrant('token-restored'),
      handle: (backend) => {
        backend.on('GET', '/health/ready', () => textResponse('Healthy'))
      },
    })
    const { root, router } = mounted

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
    mounted = await mountApp({ path: '/login', session: sessionGrant('token-restored') })
    const { root, router } = mounted

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('home')
    })
    expect(root.querySelector('[data-testid="login-page"]')).toBeNull()
    expect(root.textContent).toContain('暂无业务页面')
  })

  it('restores the session once before rendering a protected page', async () => {
    const restoreGate = deferred<Response>()
    const backend = createFakeBackend()
    const mounting = mountApp({
      path: '/system-status',
      backend,
      handle: (instance) => {
        instance
          .on('POST', '/api/v1/auth/refresh', () => restoreGate.promise)
          .on('GET', '/health/ready', () => textResponse('Healthy'))
      },
    })

    await vi.waitFor(() => {
      expect(backend.requestsTo('/api/v1/auth/refresh')).toHaveLength(1)
    })
    expect(document.body.querySelector('nav')).toBeNull()
    expect(document.body.querySelector('[data-testid="system-status"]')).toBeNull()
    expect(document.body.querySelector('[data-testid="login-page"]')).toBeNull()

    restoreGate.resolve(jsonResponse(sessionGrant('token-restored')))
    mounted = await mounting
    const { root, router } = mounted
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })
    expect(router.currentRoute.value.fullPath).toBe('/system-status')
    expect(root.textContent).toContain('操作员甲')
    expect(backend.requestsTo('/api/v1/auth/refresh')).toHaveLength(1)
    expect(backend.requestsTo('/health/ready')[0]?.headers.get('authorization')).toBe(
      'Bearer token-restored',
    )
  })

  it('recovers from a business 401 by refreshing and retrying the original request once', async () => {
    let refreshCount = 0
    mounted = await mountApp({
      path: '/system-status',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () => {
            refreshCount += 1
            return jsonResponse(sessionGrant(`token-${refreshCount}`))
          })
          .on('GET', '/health/ready', (request) => {
            const authorization = request.headers.get('authorization')
            if (authorization === 'Bearer token-1') {
              return problemResponse(401, 'platform.unauthenticated')
            }
            if (authorization === 'Bearer token-2') return textResponse('Healthy')
            return problemResponse(404, 'platform.request-rejected')
          })
      },
    })
    const { root, router, backend } = mounted

    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })
    expect(router.currentRoute.value.fullPath).toBe('/system-status')
    expect(refreshCount).toBe(2)
    const readinessRequests = backend.requestsTo('/health/ready')
    expect(readinessRequests).toHaveLength(2)
    expect(readinessRequests[0]?.headers.get('authorization')).toBe('Bearer token-1')
    expect(readinessRequests[1]?.headers.get('authorization')).toBe('Bearer token-2')
    expect(
      backend.requests.map((request) => `${request.method} ${new URL(request.url).pathname}`),
    ).toEqual([
      'POST /api/v1/auth/refresh',
      'GET /health/ready',
      'POST /api/v1/auth/refresh',
      'GET /health/ready',
    ])
  })

  it('clears state and returns to login with the current path when a 401 refresh fails', async () => {
    let refreshCount = 0
    mounted = await mountApp({
      path: '/system-status',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () => {
            refreshCount += 1
            if (refreshCount === 1) {
              return jsonResponse(sessionGrant('token-1'))
            }
            return problemResponse(401, 'platform.unauthenticated')
          })
          .on('GET', '/health/ready', () => problemResponse(401, 'platform.unauthenticated'))
      },
    })
    const { root, router, backend } = mounted

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('login')
    })
    expect(router.currentRoute.value.query.redirect).toBe('/system-status')
    expect(root.querySelector('[data-testid="login-page"]')).not.toBeNull()
    expect(root.querySelector('nav')).toBeNull()
    expect(refreshCount).toBe(2)
    expect(backend.requestsTo('/api/v1/auth/refresh')).toHaveLength(2)
    expect(backend.requestsTo('/health/ready')).toHaveLength(1)
  })

  it('logs out, clears the query cache and returns to login', async () => {
    mounted = await mountApp({
      path: '/system-status',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () => jsonResponse(sessionGrant('token-1')))
          .on('GET', '/health/ready', () => textResponse('Healthy'))
          .on('POST', '/api/v1/auth/logout', () => new Response(null, { status: 204 }))
          .on('POST', '/api/v1/auth/login', () => jsonResponse(sessionGrant('token-2')))
      },
    })
    const { root, router, backend } = mounted

    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })

    await openAccountMenu(root)
    await clickMenuItem(root, 'logout-button')

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('login')
    })
    const logoutRequest = backend.requestsTo('/api/v1/auth/logout')[0]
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
    const readinessRequests = backend.requestsTo('/health/ready')
    expect(readinessRequests).toHaveLength(2)
    expect(readinessRequests[1]?.headers.get('authorization')).toBe('Bearer token-2')
  })

  it('completes local cleanup even when the logout request fails', async () => {
    mounted = await mountApp({
      path: '/system-status',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () => jsonResponse(sessionGrant('token-1')))
          .on('GET', '/health/ready', () => textResponse('Healthy'))
          .on('POST', '/api/v1/auth/logout', () => Promise.reject(new TypeError('Failed to fetch')))
      },
    })
    const { root, router, backend } = mounted

    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })
    await openAccountMenu(root)
    await clickMenuItem(root, 'logout-button')

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('login')
    })
    expect(root.querySelector('[data-testid="login-page"]')).not.toBeNull()
    expect(backend.requestsTo('/api/v1/auth/logout')).toHaveLength(1)

    await router.push('/system-status')
    expect(router.currentRoute.value.name).toBe('login')
  })

  it('keeps access tokens out of browser storage and credentials out of logs', async () => {
    const records: LogRecord[] = []
    setLogSink({ write: (record) => records.push(record) })
    const password = 'Sensitive Passphrase 12345'
    let attempt = 0
    mounted = await mountApp({
      path: '/login',
      session: false,
      handle: (backend) => {
        backend.on('POST', '/api/v1/auth/login', () => {
          attempt += 1
          if (attempt === 1) {
            return problemResponse(401, 'platform.invalid-credentials')
          }
          return jsonResponse(sessionGrant('secret-access-token'))
        })
      },
    })
    const { root, router } = mounted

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
    const failedRecord = records.find((record) => record.event === 'auth.login.failed')
    expect(failedRecord?.attributes.failure).toEqual({
      kind: 'problem',
      status: 401,
      code: 'platform.invalid-credentials',
      traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
    })
  })
})
