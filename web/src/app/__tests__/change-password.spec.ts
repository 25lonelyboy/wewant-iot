import { nextTick } from 'vue'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory } from 'vue-router'

import { createAppShell } from '../create-app'
import { createAppRouter } from '../router'
import type { LogRecord } from '@/shared/logging'
import { setLogSink } from '@/shared/logging/sink'

function account(passwordChangeRequired = false) {
  return {
    id: '018f5a00-0000-7000-8000-000000000001',
    username: 'operator',
    displayName: '操作员甲',
    status: 'active',
    passwordChangeRequired,
  }
}

function sessionGrant(accessToken: string, passwordChangeRequired = false) {
  return {
    accessToken,
    tokenType: 'Bearer',
    accessTokenExpiresAt: '2026-12-18T00:15:00.000Z',
    account: account(passwordChangeRequired),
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

function textResponse(text: string, status = 200): Response {
  return new Response(text, { status, headers: { 'content-type': 'text/plain' } })
}

function requestsTo(
  fetchMock: ReturnType<typeof vi.fn<typeof fetch>>,
  pathname: string,
): Request[] {
  return fetchMock.mock.calls
    .map((call) => call[0] as Request)
    .filter((request) => new URL(request.url).pathname === pathname)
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

async function fillPasswords(
  root: ParentNode,
  currentPassword: string,
  newPassword: string,
  confirmPassword = newPassword,
): Promise<void> {
  await typeInto(requireInput(root, 'currentPassword'), currentPassword)
  await typeInto(requireInput(root, 'newPassword'), newPassword)
  await typeInto(requireInput(root, 'confirmPassword'), confirmPassword)
}

function submitForm(root: ParentNode): void {
  const submit = root.querySelector<HTMLButtonElement>('button[type="submit"]')
  if (!submit) throw new Error('找不到提交按钮')
  submit.click()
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

function clickButtonByText(root: ParentNode, text: string): void {
  const button = [...root.querySelectorAll<HTMLButtonElement>('button')].find((item) =>
    item.textContent?.includes(text),
  )
  if (!button) throw new Error(`找不到按钮：${text}`)
  button.click()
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

describe('password change flow', () => {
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

  it('redirects a forced password change account to the change password page and returns to the original path after success', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(jsonResponse(sessionGrant('token-1', true)))
      }
      if (pathname === '/api/v1/auth/password-changes') {
        return Promise.resolve(jsonResponse(sessionGrant('token-2')))
      }
      if (pathname === '/health/ready') return Promise.resolve(textResponse('Healthy'))
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/system-status?tab=1')

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('change-password')
    })
    expect(router.currentRoute.value.query.redirect).toBe('/system-status?tab=1')
    expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    expect(root.querySelector('nav')).not.toBeNull()
    expect(requestsTo(fetchMock, '/health/ready')).toHaveLength(0)

    await fillPasswords(root, 'initial-passphrase-123', 'brand-new-passphrase-456')
    submitForm(root)

    await vi.waitFor(() => {
      expect(router.currentRoute.value.fullPath).toBe('/system-status?tab=1')
    })
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })

    const changeRequests = requestsTo(fetchMock, '/api/v1/auth/password-changes')
    expect(changeRequests).toHaveLength(1)
    expect(changeRequests[0]?.method).toBe('POST')
    expect(changeRequests[0]?.credentials).toBe('include')
    expect(changeRequests[0]?.headers.get('authorization')).toBe('Bearer token-1')
    await expect(changeRequests[0]?.json()).resolves.toEqual({
      currentPassword: 'initial-passphrase-123',
      newPassword: 'brand-new-passphrase-456',
    })
    expect(requestsTo(fetchMock, '/health/ready')[0]?.headers.get('authorization')).toBe(
      'Bearer token-2',
    )
  })

  it('keeps a forced password change account on the change password page for other routes and the login page', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      if (new URL(request.url).pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(jsonResponse(sessionGrant('token-1', true)))
      }
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { router } = await mountAt('/system-status')
    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('change-password')
    })

    for (const path of ['/', '/system-status', '/no-such-page', '/login']) {
      await router.push(path)
      await vi.waitFor(() => {
        expect(router.currentRoute.value.name).toBe('change-password')
      })
    }
    expect(requestsTo(fetchMock, '/api/v1/auth/refresh')).toHaveLength(1)
  })

  it('validates required fields and confirmation before calling the password change endpoint', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      if (new URL(request.url).pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(jsonResponse(sessionGrant('token-1')))
      }
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/change-password')
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    })

    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '请输入当前登录密码',
      )
    })

    await typeInto(requireInput(root, 'currentPassword'), 'current-passphrase-123')
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '请输入新登录密码',
      )
    })

    await typeInto(requireInput(root, 'newPassword'), 'new-passphrase-12345')
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '请再次输入新登录密码',
      )
    })

    await typeInto(requireInput(root, 'confirmPassword'), 'new-passphrase-12346')
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '两次输入的新登录密码不一致',
      )
    })

    await typeInto(requireInput(root, 'newPassword'), 'too-short')
    await typeInto(requireInput(root, 'confirmPassword'), 'too-short')
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '新登录密码太短，请再长一些',
      )
    })

    const tooLong = 'x'.repeat(129)
    await typeInto(requireInput(root, 'newPassword'), tooLong)
    await typeInto(requireInput(root, 'confirmPassword'), tooLong)
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '新登录密码太长，请缩短一些',
      )
    })

    await typeInto(requireInput(root, 'newPassword'), 'current-passphrase-123')
    await typeInto(requireInput(root, 'confirmPassword'), 'current-passphrase-123')
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '新登录密码不能与当前登录密码相同',
      )
    })

    expect(requestsTo(fetchMock, '/api/v1/auth/password-changes')).toHaveLength(0)
    expect(router.currentRoute.value.name).toBe('change-password')
  })

  it('disables submission while a password change request is pending', async () => {
    const gate = deferred<Response>()
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(jsonResponse(sessionGrant('token-1')))
      }
      if (pathname === '/api/v1/auth/password-changes') return gate.promise
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root } = await mountAt('/change-password')
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    })
    await fillPasswords(root, 'current-passphrase-123', 'new-passphrase-12345')
    submitForm(root)

    await vi.waitFor(() => {
      expect(requestsTo(fetchMock, '/api/v1/auth/password-changes')).toHaveLength(1)
    })
    const submit = root.querySelector<HTMLButtonElement>('button[type="submit"]')
    expect(submit?.disabled).toBe(true)
    expect(submit?.classList.contains('is-loading')).toBe(true)
    submitForm(root)
    expect(requestsTo(fetchMock, '/api/v1/auth/password-changes')).toHaveLength(1)

    gate.resolve(problemResponse(400, 'platform.current-password-incorrect'))
    await vi.waitFor(() => {
      expect(root.querySelector<HTMLButtonElement>('button[type="submit"]')?.disabled).toBe(false)
    })
  })

  it.each([
    ['platform.current-password-incorrect', '当前登录密码不正确'],
    ['platform.password-too-short', '新登录密码太短，请再长一些'],
    ['platform.password-too-long', '新登录密码太长，请缩短一些'],
    ['platform.password-blocked', '新登录密码太常见或容易猜到，请换一个'],
    ['platform.password-unchanged', '新登录密码不能与当前登录密码相同'],
    ['platform.validation-failed', '填写内容有误，请检查后重试'],
  ])('shows the stable Chinese copy for %s', async (code, expectedCopy) => {
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(jsonResponse(sessionGrant('token-1')))
      }
      if (pathname === '/api/v1/auth/password-changes') {
        return Promise.resolve(problemResponse(400, code))
      }
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/change-password')
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    })
    await fillPasswords(root, 'current-passphrase-123', 'new-passphrase-12345')
    submitForm(root)

    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        expectedCopy,
      )
    })
    expect(router.currentRoute.value.name).toBe('change-password')
    await vi.waitFor(() => {
      expect(root.querySelector<HTMLButtonElement>('button[type="submit"]')?.disabled).toBe(false)
    })
    dispose?.()
    dispose = undefined
  })

  it('changes the password from the account menu and replaces the in-memory access token', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(jsonResponse(sessionGrant('token-1')))
      }
      if (pathname === '/api/v1/auth/password-changes') {
        return Promise.resolve(jsonResponse(sessionGrant('token-2')))
      }
      if (pathname === '/api/v1/auth/logout') {
        return Promise.resolve(new Response(null, { status: 204 }))
      }
      if (pathname === '/health/ready') return Promise.resolve(textResponse('Healthy'))
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/system-status')
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })

    await openAccountMenu(root)
    await clickMenuItem(root, 'change-password-menu-item')
    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('change-password')
    })
    expect(router.currentRoute.value.query.redirect).toBe('/system-status')

    await fillPasswords(root, 'current-passphrase-123', 'new-passphrase-12345')
    submitForm(root)
    await vi.waitFor(() => {
      expect(router.currentRoute.value.fullPath).toBe('/system-status')
    })
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })
    expect(
      requestsTo(fetchMock, '/api/v1/auth/password-changes')[0]?.headers.get('authorization'),
    ).toBe('Bearer token-1')

    clickButtonByText(root, '重新检查')
    await vi.waitFor(() => {
      expect(requestsTo(fetchMock, '/health/ready')).toHaveLength(2)
    })
    expect(requestsTo(fetchMock, '/health/ready')[1]?.headers.get('authorization')).toBe(
      'Bearer token-2',
    )

    await openAccountMenu(root)
    await clickMenuItem(root, 'logout-button')
    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('login')
    })
    expect(requestsTo(fetchMock, '/api/v1/auth/logout')).toHaveLength(1)
    expect(root.querySelector('[data-testid="login-page"]')).not.toBeNull()
  })

  it('redirects to the change password page after login when the account requires it and returns to the original path', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(problemResponse(401, 'platform.unauthenticated'))
      }
      if (pathname === '/api/v1/auth/login') {
        return Promise.resolve(jsonResponse(sessionGrant('token-1', true)))
      }
      if (pathname === '/api/v1/auth/password-changes') {
        return Promise.resolve(jsonResponse(sessionGrant('token-2')))
      }
      if (pathname === '/health/ready') return Promise.resolve(textResponse('Healthy'))
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/system-status?tab=2')
    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('login')
    })
    await typeInto(requireInput(root, 'username'), 'operator')
    await typeInto(requireInput(root, 'password'), 'initial-passphrase-123')
    submitForm(root)

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('change-password')
    })
    expect(router.currentRoute.value.query.redirect).toBe('/system-status?tab=2')
    expect(requestsTo(fetchMock, '/health/ready')).toHaveLength(0)

    await fillPasswords(root, 'initial-passphrase-123', 'brand-new-passphrase-456')
    submitForm(root)
    await vi.waitFor(() => {
      expect(router.currentRoute.value.fullPath).toBe('/system-status?tab=2')
    })
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })
    expect(requestsTo(fetchMock, '/health/ready')[0]?.headers.get('authorization')).toBe(
      'Bearer token-2',
    )
  })

  it('recovers from a 401 on password change by refreshing and retrying once', async () => {
    let refreshCount = 0
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        refreshCount += 1
        return Promise.resolve(jsonResponse(sessionGrant(`token-${refreshCount}`)))
      }
      if (pathname === '/api/v1/auth/password-changes') {
        const authorization = request.headers.get('authorization')
        if (authorization === 'Bearer token-2') {
          return Promise.resolve(jsonResponse(sessionGrant('token-3')))
        }
        return Promise.resolve(problemResponse(401, 'platform.unauthenticated'))
      }
      if (pathname === '/health/ready') return Promise.resolve(textResponse('Healthy'))
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/change-password')
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    })
    await fillPasswords(root, 'current-passphrase-123', 'new-passphrase-12345')
    submitForm(root)

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('home')
    })
    const changeRequests = requestsTo(fetchMock, '/api/v1/auth/password-changes')
    expect(changeRequests).toHaveLength(2)
    expect(changeRequests[0]?.headers.get('authorization')).toBe('Bearer token-1')
    expect(changeRequests[1]?.headers.get('authorization')).toBe('Bearer token-2')
    expect(refreshCount).toBe(2)
    expect(requestsTo(fetchMock, '/api/v1/auth/logout')).toHaveLength(0)
    expect(root.textContent).toContain('操作员甲')
  })

  it('returns to login with the current path when a 401 refresh during password change fails', async () => {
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
      if (pathname === '/api/v1/auth/password-changes') {
        return Promise.resolve(problemResponse(401, 'platform.unauthenticated'))
      }
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/change-password')
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    })
    await fillPasswords(root, 'current-passphrase-123', 'new-passphrase-12345')
    submitForm(root)

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('login')
    })
    expect(router.currentRoute.value.query.redirect).toBe('/change-password')
    expect(root.querySelector('[data-testid="login-page"]')).not.toBeNull()
    expect(refreshCount).toBe(2)
    expect(requestsTo(fetchMock, '/api/v1/auth/password-changes')).toHaveLength(1)
  })

  it('falls back to home for unsafe or self-referencing redirect targets after password change', async () => {
    for (const target of ['//evil.example/path', 'https://evil.example/path', '/change-password']) {
      const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
        const request = input as Request
        const pathname = new URL(request.url).pathname
        if (pathname === '/api/v1/auth/refresh') {
          return Promise.resolve(jsonResponse(sessionGrant('token-1')))
        }
        if (pathname === '/api/v1/auth/password-changes') {
          return Promise.resolve(jsonResponse(sessionGrant('token-2')))
        }
        return Promise.resolve(problemResponse(404, 'platform.not-found'))
      })
      vi.stubGlobal('fetch', fetchMock)

      const { root, router } = await mountAt(
        `/change-password?redirect=${encodeURIComponent(target)}`,
      )
      await vi.waitFor(() => {
        expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
      })
      await fillPasswords(root, 'current-passphrase-123', 'new-passphrase-12345')
      submitForm(root)

      await vi.waitFor(() => {
        expect(router.currentRoute.value.name).toBe('home')
      })
      expect(router.currentRoute.value.fullPath).toBe('/')
      dispose?.()
      dispose = undefined
    }
  })

  it('keeps passwords and tokens out of browser storage, URLs and logs during password change', async () => {
    const records: LogRecord[] = []
    setLogSink({ write: (record) => records.push(record) })
    const currentPassword = 'Current Secret Passphrase 123'
    const newPassword = 'New Secret Passphrase 456'
    const oldToken = 'secret-access-token-1'
    const newToken = 'secret-access-token-2'
    let changeAttempt = 0
    const fetchMock = vi.fn<typeof fetch>().mockImplementation((input) => {
      const request = input as Request
      const pathname = new URL(request.url).pathname
      if (pathname === '/api/v1/auth/refresh') {
        return Promise.resolve(jsonResponse(sessionGrant(oldToken, true)))
      }
      if (pathname === '/api/v1/auth/password-changes') {
        changeAttempt += 1
        if (changeAttempt === 1) {
          return Promise.resolve(problemResponse(400, 'platform.current-password-incorrect'))
        }
        return Promise.resolve(jsonResponse(sessionGrant(newToken)))
      }
      if (pathname === '/health/ready') return Promise.resolve(textResponse('Healthy'))
      return Promise.resolve(problemResponse(404, 'platform.not-found'))
    })
    vi.stubGlobal('fetch', fetchMock)

    const { root, router } = await mountAt('/system-status')
    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('change-password')
    })
    await fillPasswords(root, currentPassword, newPassword)
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')).not.toBeNull()
    })
    expect(router.currentRoute.value.fullPath).not.toContain(currentPassword)
    expect(router.currentRoute.value.fullPath).not.toContain(newPassword)

    submitForm(root)
    await vi.waitFor(() => {
      expect(router.currentRoute.value.fullPath).toBe('/system-status')
    })
    expect(changeAttempt).toBe(2)

    const sessionEntries = Array.from({ length: sessionStorage.length }, (_, index) => {
      const key = sessionStorage.key(index)
      return [key, key === null ? null : sessionStorage.getItem(key)]
    })
    expect(localStorage.length).toBe(0)
    const sensitiveValues = [currentPassword, newPassword, oldToken, newToken]
    const serializedStorage = JSON.stringify(sessionEntries)
    const serializedLogs = JSON.stringify(records)
    const currentUrl = router.currentRoute.value.fullPath
    const browserCookie = document.cookie
    for (const value of sensitiveValues) {
      expect(serializedStorage).not.toContain(value)
      expect(serializedLogs).not.toContain(value)
      expect(currentUrl).not.toContain(value)
      expect(browserCookie).not.toContain(value)
    }
    expect(records.some((record) => record.event === 'auth.password-change.failed')).toBe(true)
    expect(records.some((record) => record.event === 'auth.password-change.succeeded')).toBe(true)
  })
})
