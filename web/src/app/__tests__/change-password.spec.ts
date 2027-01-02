import { nextTick } from 'vue'
import { afterEach, describe, expect, it, vi } from 'vitest'

import type { LogRecord } from '@/shared/logging'
import type { ErrorCode } from '@/shared/http'
import { setLogSink } from '@/shared/logging/sink'

import {
  jsonResponse,
  mountApp,
  problemResponse,
  sessionGrant,
  textResponse,
} from '../testing'
import type { MountedApp } from '../testing'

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
  let mounted: MountedApp | undefined

  afterEach(() => {
    mounted?.dispose()
    mounted = undefined
    setLogSink(undefined)
  })

  it('redirects a forced password change account to the change password page and returns to the original path after success', async () => {
    mounted = await mountApp({
      path: '/system-status?tab=1',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () =>
            jsonResponse(sessionGrant('token-1', { passwordChangeRequired: true })),
          )
          .on('POST', '/api/v1/auth/password-changes', () =>
            jsonResponse(sessionGrant('token-2')),
          )
          .on('GET', '/health/ready', () => textResponse('Healthy'))
      },
    })
    const { root, router, backend } = mounted

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('change-password')
    })
    expect(router.currentRoute.value.query.redirect).toBe('/system-status?tab=1')
    expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    expect(root.querySelector('nav')).not.toBeNull()
    expect(backend.requestsTo('/health/ready')).toHaveLength(0)

    await fillPasswords(root, 'initial-passphrase-123', 'brand-new-passphrase-456')
    submitForm(root)

    await vi.waitFor(() => {
      expect(router.currentRoute.value.fullPath).toBe('/system-status?tab=1')
    })
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })

    const changeRequests = backend.requestsTo('/api/v1/auth/password-changes')
    expect(changeRequests).toHaveLength(1)
    expect(changeRequests[0]?.method).toBe('POST')
    expect(changeRequests[0]?.credentials).toBe('include')
    expect(changeRequests[0]?.headers.get('authorization')).toBe('Bearer token-1')
    await expect(changeRequests[0]?.json()).resolves.toEqual({
      currentPassword: 'initial-passphrase-123',
      newPassword: 'brand-new-passphrase-456',
    })
    expect(backend.requestsTo('/health/ready')[0]?.headers.get('authorization')).toBe(
      'Bearer token-2',
    )
  })

  it('keeps a forced password change account on the change password page for other routes and the login page', async () => {
    mounted = await mountApp({
      path: '/system-status',
      handle: (backend) => {
        backend.on('POST', '/api/v1/auth/refresh', () =>
          jsonResponse(sessionGrant('token-1', { passwordChangeRequired: true })),
        )
      },
    })
    const { router, backend } = mounted
    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('change-password')
    })

    for (const path of ['/', '/system-status', '/no-such-page', '/login']) {
      await router.push(path)
      await vi.waitFor(() => {
        expect(router.currentRoute.value.name).toBe('change-password')
      })
    }
    expect(backend.requestsTo('/api/v1/auth/refresh')).toHaveLength(1)
  })

  it('validates required fields and confirmation before calling the password change endpoint', async () => {
    mounted = await mountApp({ path: '/change-password' })
    const { root, router, backend } = mounted
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    })

    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '请输入当前密码',
      )
    })

    await typeInto(requireInput(root, 'currentPassword'), 'current-passphrase-123')
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '请输入新密码',
      )
    })

    await typeInto(requireInput(root, 'newPassword'), 'new-passphrase-12345')
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '请再次输入新密码',
      )
    })

    await typeInto(requireInput(root, 'confirmPassword'), 'new-passphrase-12346')
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '两次输入的新密码不一致',
      )
    })

    await typeInto(requireInput(root, 'newPassword'), 'too-short')
    await typeInto(requireInput(root, 'confirmPassword'), 'too-short')
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '新密码太短，请再长一些',
      )
    })

    const tooLong = 'x'.repeat(129)
    await typeInto(requireInput(root, 'newPassword'), tooLong)
    await typeInto(requireInput(root, 'confirmPassword'), tooLong)
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '新密码太长，请缩短一些',
      )
    })

    await typeInto(requireInput(root, 'newPassword'), 'current-passphrase-123')
    await typeInto(requireInput(root, 'confirmPassword'), 'current-passphrase-123')
    submitForm(root)
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
        '新密码不能与当前密码相同',
      )
    })

    expect(backend.requestsTo('/api/v1/auth/password-changes')).toHaveLength(0)
    expect(router.currentRoute.value.name).toBe('change-password')
  })

  it('disables submission while a password change request is pending', async () => {
    const gate = deferred<Response>()
    mounted = await mountApp({
      path: '/change-password',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () => jsonResponse(sessionGrant('token-1')))
          .on('POST', '/api/v1/auth/password-changes', () => gate.promise)
      },
    })
    const { root, backend } = mounted
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    })
    await fillPasswords(root, 'current-passphrase-123', 'new-passphrase-12345')
    submitForm(root)

    await vi.waitFor(() => {
      expect(backend.requestsTo('/api/v1/auth/password-changes')).toHaveLength(1)
    })
    const submit = root.querySelector<HTMLButtonElement>('button[type="submit"]')
    expect(submit?.disabled).toBe(true)
    expect(submit?.classList.contains('is-loading')).toBe(true)
    submitForm(root)
    expect(backend.requestsTo('/api/v1/auth/password-changes')).toHaveLength(1)

    gate.resolve(problemResponse(400, 'platform.current-password-incorrect'))
    await vi.waitFor(() => {
      expect(root.querySelector<HTMLButtonElement>('button[type="submit"]')?.disabled).toBe(false)
    })
  })

  it.each([
    ['platform.current-password-incorrect', '当前密码不正确'],
    ['platform.password-too-short', '新密码太短，请再长一些'],
    ['platform.password-too-long', '新密码太长，请缩短一些'],
    ['platform.password-too-weak', '新密码太常见或容易猜到，请换一个'],
    ['platform.password-unchanged', '新密码不能与当前密码相同'],
    ['platform.validation-failed', '填写内容有误，请检查后重试'],
  ] as [ErrorCode, string][])('shows the stable Chinese copy for %s', async (code, expectedCopy) => {
    mounted = await mountApp({
      path: '/change-password',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () => jsonResponse(sessionGrant('token-1')))
          .on('POST', '/api/v1/auth/password-changes', () => problemResponse(400, code))
      },
    })
    const { root, router } = mounted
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
  })

  it('shows the current password error inline next to the current password field', async () => {
    mounted = await mountApp({
      path: '/change-password',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () => jsonResponse(sessionGrant('token-1')))
          .on('POST', '/api/v1/auth/password-changes', () =>
            problemResponse(400, 'platform.current-password-incorrect', {
              errors: { currentPassword: ['The current password is incorrect.'] },
            }),
          )
      },
    })
    const { root } = mounted
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    })
    await fillPasswords(root, 'current-passphrase-123', 'new-passphrase-12345')
    submitForm(root)

    await vi.waitFor(() => {
      expect(
        root.querySelector('[data-testid="change-password-field-error-currentPassword"]')
          ?.textContent,
      ).toBe('当前密码不正确')
    })
    expect(root.querySelector('[data-testid="change-password-field-error-newPassword"]')).toBeNull()
    expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
      '当前密码不正确',
    )
    expect(root.textContent).not.toContain('The current password is incorrect.')
  })

  it.each([
    ['platform.password-too-short', '新密码太短，请再长一些'],
    ['platform.password-too-long', '新密码太长，请缩短一些'],
    ['platform.password-too-weak', '新密码太常见或容易猜到，请换一个'],
    ['platform.password-unchanged', '新密码不能与当前密码相同'],
  ] as [ErrorCode, string][])(
    'shows %s inline next to the new password field',
    async (code, expectedCopy) => {
      mounted = await mountApp({
        path: '/change-password',
        handle: (backend) => {
          backend
            .on('POST', '/api/v1/auth/refresh', () => jsonResponse(sessionGrant('token-1')))
            .on('POST', '/api/v1/auth/password-changes', () =>
              problemResponse(400, code, {
                errors: { newPassword: ['The new password is invalid.'] },
              }),
            )
        },
      })
      const { root } = mounted
      await vi.waitFor(() => {
        expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
      })
      await fillPasswords(root, 'current-passphrase-123', 'new-passphrase-12345')
      submitForm(root)

      await vi.waitFor(() => {
        expect(
          root.querySelector('[data-testid="change-password-field-error-newPassword"]')
            ?.textContent,
        ).toBe(expectedCopy)
      })
      expect(
        root.querySelector('[data-testid="change-password-field-error-currentPassword"]'),
      ).toBeNull()
      expect(root.textContent).not.toContain('The new password is invalid.')
    },
  )

  it('marks both fields for validation failures without showing backend messages', async () => {
    mounted = await mountApp({
      path: '/change-password',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () => jsonResponse(sessionGrant('token-1')))
          .on('POST', '/api/v1/auth/password-changes', () =>
            problemResponse(400, 'platform.validation-failed', {
              errors: {
                currentPassword: ['Current password is required.'],
                newPassword: ['New password is required.'],
              },
            }),
          )
      },
    })
    const { root } = mounted
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    })
    await fillPasswords(root, 'current-passphrase-123', 'new-passphrase-12345')
    submitForm(root)

    await vi.waitFor(() => {
      expect(
        root.querySelector('[data-testid="change-password-field-error-currentPassword"]')
          ?.textContent,
      ).toBe('填写内容有误，请检查后重试')
      expect(
        root.querySelector('[data-testid="change-password-field-error-newPassword"]')
          ?.textContent,
      ).toBe('填写内容有误，请检查后重试')
    })
    expect(root.querySelector('[data-testid="change-password-error"]')?.textContent?.trim()).toBe(
      '填写内容有误，请检查后重试',
    )
    expect(root.textContent).not.toContain('Current password is required.')
    expect(root.textContent).not.toContain('New password is required.')
  })

  it.each([
    [{ 'retry-after': '30' }, '尝试太频繁，请在 30 秒后重试'],
    [{}, '尝试太频繁，请稍后再试'],
  ] as [Record<string, string>, string][])(
    'uses the retry-after template when password changes are throttled',
    async (headers, expectedCopy) => {
      mounted = await mountApp({
        path: '/change-password',
        handle: (backend) => {
          backend
            .on('POST', '/api/v1/auth/refresh', () => jsonResponse(sessionGrant('token-1')))
            .on('POST', '/api/v1/auth/password-changes', () =>
              problemResponse(429, 'platform.too-many-attempts', { headers }),
            )
        },
      })
      const { root } = mounted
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
    },
  )

  it('shows daily Chinese password policy copy and local validation errors inline', async () => {
    mounted = await mountApp({ path: '/change-password' })
    const { root } = mounted
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    })

    const policy = root.querySelector('[data-testid="change-password-policy"]')?.textContent ?? ''
    expect(policy).toContain('15–128 个字符')
    expect(policy).not.toContain('Unicode')
    expect(policy).not.toContain('码点')

    submitForm(root)
    await vi.waitFor(() => {
      expect(
        root.querySelector('[data-testid="change-password-field-error-currentPassword"]')
          ?.textContent,
      ).toBe('请输入当前密码')
    })

    await typeInto(requireInput(root, 'currentPassword'), 'current-passphrase-123')
    submitForm(root)
    await vi.waitFor(() => {
      expect(
        root.querySelector('[data-testid="change-password-field-error-newPassword"]')
          ?.textContent,
      ).toBe('请输入新密码')
    })

    await typeInto(requireInput(root, 'newPassword'), 'new-passphrase-12345')
    await typeInto(requireInput(root, 'confirmPassword'), 'different-passphrase-999')
    submitForm(root)
    await vi.waitFor(() => {
      expect(
        root.querySelector('[data-testid="change-password-field-error-confirmPassword"]')
          ?.textContent,
      ).toBe('两次输入的新密码不一致')
    })
  })

  it('changes the password from the account menu and replaces the in-memory access token', async () => {
    mounted = await mountApp({
      path: '/system-status',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () => jsonResponse(sessionGrant('token-1')))
          .on('POST', '/api/v1/auth/password-changes', () =>
            jsonResponse(sessionGrant('token-2')),
          )
          .on('POST', '/api/v1/auth/logout', () => new Response(null, { status: 204 }))
          .on('GET', '/health/ready', () => textResponse('Healthy'))
      },
    })
    const { root, router, backend } = mounted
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
      backend.requestsTo('/api/v1/auth/password-changes')[0]?.headers.get('authorization'),
    ).toBe('Bearer token-1')

    clickButtonByText(root, '重新检查')
    await vi.waitFor(() => {
      expect(backend.requestsTo('/health/ready')).toHaveLength(2)
    })
    expect(backend.requestsTo('/health/ready')[1]?.headers.get('authorization')).toBe(
      'Bearer token-2',
    )

    await openAccountMenu(root)
    await clickMenuItem(root, 'logout-button')
    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('login')
    })
    expect(backend.requestsTo('/api/v1/auth/logout')).toHaveLength(1)
    expect(root.querySelector('[data-testid="login-page"]')).not.toBeNull()
  })

  it('redirects to the change password page after login when the account requires it and returns to the original path', async () => {
    mounted = await mountApp({
      path: '/system-status?tab=2',
      session: false,
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/login', () =>
            jsonResponse(sessionGrant('token-1', { passwordChangeRequired: true })),
          )
          .on('POST', '/api/v1/auth/password-changes', () =>
            jsonResponse(sessionGrant('token-2')),
          )
          .on('GET', '/health/ready', () => textResponse('Healthy'))
      },
    })
    const { root, router, backend } = mounted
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
    expect(backend.requestsTo('/health/ready')).toHaveLength(0)

    await fillPasswords(root, 'initial-passphrase-123', 'brand-new-passphrase-456')
    submitForm(root)
    await vi.waitFor(() => {
      expect(router.currentRoute.value.fullPath).toBe('/system-status?tab=2')
    })
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })
    expect(backend.requestsTo('/health/ready')[0]?.headers.get('authorization')).toBe(
      'Bearer token-2',
    )
  })

  it('recovers from a 401 on password change by refreshing and retrying once', async () => {
    let refreshCount = 0
    mounted = await mountApp({
      path: '/change-password',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () => {
            refreshCount += 1
            return jsonResponse(sessionGrant(`token-${refreshCount}`))
          })
          .on('POST', '/api/v1/auth/password-changes', (request) => {
            const authorization = request.headers.get('authorization')
            if (authorization === 'Bearer token-2') {
              return jsonResponse(sessionGrant('token-3'))
            }
            return problemResponse(401, 'platform.unauthenticated')
          })
          .on('GET', '/health/ready', () => textResponse('Healthy'))
      },
    })
    const { root, router, backend } = mounted
    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
    })
    await fillPasswords(root, 'current-passphrase-123', 'new-passphrase-12345')
    submitForm(root)

    await vi.waitFor(() => {
      expect(router.currentRoute.value.name).toBe('home')
    })
    const changeRequests = backend.requestsTo('/api/v1/auth/password-changes')
    expect(changeRequests).toHaveLength(2)
    expect(changeRequests[0]?.headers.get('authorization')).toBe('Bearer token-1')
    expect(changeRequests[1]?.headers.get('authorization')).toBe('Bearer token-2')
    expect(refreshCount).toBe(2)
    expect(backend.requestsTo('/api/v1/auth/logout')).toHaveLength(0)
    expect(root.textContent).toContain('操作员甲')
  })

  it('returns to login with the current path when a 401 refresh during password change fails', async () => {
    let refreshCount = 0
    mounted = await mountApp({
      path: '/change-password',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () => {
            refreshCount += 1
            if (refreshCount === 1) {
              return jsonResponse(sessionGrant('token-1'))
            }
            return problemResponse(401, 'platform.unauthenticated')
          })
          .on('POST', '/api/v1/auth/password-changes', () =>
            problemResponse(401, 'platform.unauthenticated'),
          )
      },
    })
    const { root, router, backend } = mounted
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
    expect(backend.requestsTo('/api/v1/auth/password-changes')).toHaveLength(1)
  })

  it('falls back to home for unsafe or self-referencing redirect targets after password change', async () => {
    for (const target of ['//evil.example/path', 'https://evil.example/path', '/change-password']) {
      mounted = await mountApp({
        path: `/change-password?redirect=${encodeURIComponent(target)}`,
        handle: (backend) => {
          backend
            .on('POST', '/api/v1/auth/refresh', () => jsonResponse(sessionGrant('token-1')))
            .on('POST', '/api/v1/auth/password-changes', () =>
              jsonResponse(sessionGrant('token-2')),
            )
        },
      })
      const { root, router } = mounted
      await vi.waitFor(() => {
        expect(root.querySelector('[data-testid="change-password-page"]')).not.toBeNull()
      })
      await fillPasswords(root, 'current-passphrase-123', 'new-passphrase-12345')
      submitForm(root)

      await vi.waitFor(() => {
        expect(router.currentRoute.value.name).toBe('home')
      })
      expect(router.currentRoute.value.fullPath).toBe('/')
      mounted.dispose()
      mounted = undefined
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
    mounted = await mountApp({
      path: '/system-status',
      handle: (backend) => {
        backend
          .on('POST', '/api/v1/auth/refresh', () =>
            jsonResponse(sessionGrant(oldToken, { passwordChangeRequired: true })),
          )
          .on('POST', '/api/v1/auth/password-changes', () => {
            changeAttempt += 1
            if (changeAttempt === 1) {
              return problemResponse(400, 'platform.current-password-incorrect')
            }
            return jsonResponse(sessionGrant(newToken))
          })
          .on('GET', '/health/ready', () => textResponse('Healthy'))
      },
    })
    const { root, router } = mounted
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
    const failedRecord = records.find((record) => record.event === 'auth.password-change.failed')
    expect(failedRecord?.attributes.failure).toEqual({
      kind: 'problem',
      status: 400,
      code: 'platform.current-password-incorrect',
      traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
    })
    expect(records.some((record) => record.event === 'auth.password-change.succeeded')).toBe(true)
  })
})
