import { afterEach, describe, expect, it, vi } from 'vitest'

import { getWebApiClient } from '@/shared/http'

import { mountApp, problemResponse, textResponse } from '../testing'
import type { MountedApp } from '../testing'

describe('app shell and system status page', () => {
  let mounted: MountedApp | undefined

  afterEach(() => {
    mounted?.dispose()
    mounted = undefined
  })

  it('holds the current web api client while mounted and clears it on dispose', async () => {
    mounted = await mountApp({
      path: '/',
      handle: (backend) => {
        backend.on('GET', '/health/ready', () => textResponse('Healthy'))
      },
    })

    await expect(getWebApiClient().GET('/health/ready')).resolves.toBe('Healthy')
    expect(mounted.backend.requestsTo('/health/ready')).toHaveLength(1)

    mounted.dispose()
    mounted = undefined
    expect(() => getWebApiClient()).toThrow('共享 HTTP 客户端尚未安装')
  })

  it('renders the empty state on the home page', async () => {
    mounted = await mountApp({ path: '/' })
    const { root } = mounted

    expect(root.textContent).toContain('暂无业务页面')
    expect(root.textContent).toContain('操作员甲')
  })

  it('renders the 404 page for unknown paths', async () => {
    mounted = await mountApp({ path: '/no-such-page' })
    const { root } = mounted

    expect(root.textContent).toContain('页面不存在')
  })

  it('keeps the system status page out of navigation', async () => {
    mounted = await mountApp({ path: '/' })
    const { root } = mounted

    expect(root.querySelector('nav')?.textContent ?? '').not.toContain('系统状态')
  })

  it('renders the success state from the real readiness endpoint', async () => {
    mounted = await mountApp({
      path: '/system-status',
      handle: (backend) => {
        backend.on('GET', '/health/ready', () => textResponse('Healthy'))
      },
    })
    const { root, backend } = mounted

    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-ok"]')).not.toBeNull()
    })

    const request = backend.requestsTo('/health/ready')[0]
    expect(request?.method).toBe('GET')
    expect(request?.headers.get('authorization')).toBe('Bearer token-1')
    expect(root.textContent).toContain('后端已就绪')
    expect(root.textContent).toContain('Healthy')
  })

  it('renders the unified user copy and a separate diagnostics area for a ProblemDetails failure', async () => {
    mounted = await mountApp({
      path: '/system-status',
      handle: (backend) => {
        backend.on('GET', '/health/ready', () =>
          problemResponse(500, 'platform.unexpected', {
            title: 'Internal Server Error',
            detail: 'readiness check failed',
          }),
        )
      },
    })
    const { root } = mounted

    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-error"]')).not.toBeNull()
    })

    expect(root.querySelector('[data-testid="system-status-error-message"]')?.textContent).toBe(
      '系统出了点问题，请稍后再试',
    )
    expect(root.textContent).not.toContain('后端返回问题响应')
    expect(root.textContent).not.toContain('响应不符合契约')
    expect(root.textContent).not.toContain('readiness check failed')

    const diagnostics = root.querySelector('[data-testid="system-status-diagnostics"]')
    expect(diagnostics?.textContent).toContain('诊断信息')
    expect(diagnostics?.textContent).toContain('HTTP 状态')
    expect(diagnostics?.textContent).toContain('500')
    expect(diagnostics?.textContent).toContain('错误码')
    expect(diagnostics?.textContent).toContain('platform.unexpected')
    expect(diagnostics?.textContent).toContain('traceId')
    expect(diagnostics?.textContent).toContain('4bf92f3577b34da6a3ce929d0e0e4736')
    expect(diagnostics?.textContent).toContain('报障')
    expect(root.querySelector('[data-testid="system-status-error-code"]')?.textContent).toContain(
      'platform.unexpected',
    )
    expect(
      root.querySelector('[data-testid="system-status-error-trace-id"]')?.textContent,
    ).toContain('4bf92f3577b34da6a3ce929d0e0e4736')
  })

  it('renders unified user copy and HTTP status diagnostics for a non-contract failure', async () => {
    mounted = await mountApp({
      path: '/system-status',
      handle: (backend) => {
        backend.on('GET', '/health/ready', () => textResponse('Unhealthy', 503))
      },
    })
    const { root } = mounted

    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-error"]')).not.toBeNull()
    })

    expect(root.querySelector('[data-testid="system-status-error-message"]')?.textContent).toBe(
      '服务返回异常，请稍后重试',
    )
    expect(root.textContent).not.toContain('响应不符合契约')
    expect(root.textContent).not.toContain('Unhealthy')

    const diagnostics = root.querySelector('[data-testid="system-status-diagnostics"]')
    expect(diagnostics?.textContent).toContain('HTTP 状态')
    expect(diagnostics?.textContent).toContain('503')
    expect(diagnostics?.textContent).not.toContain('错误码')
    expect(diagnostics?.textContent).not.toContain('traceId')
  })

  it('renders unified network copy without diagnostics when the readiness request cannot connect', async () => {
    mounted = await mountApp({
      path: '/system-status',
      handle: (backend) => {
        backend.on('GET', '/health/ready', () => Promise.reject(new TypeError('Failed to fetch')))
      },
    })
    const { root } = mounted

    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-error"]')).not.toBeNull()
    })

    expect(root.querySelector('[data-testid="system-status-error-message"]')?.textContent).toBe(
      '网络不可达，请稍后重试',
    )
    expect(root.querySelector('[data-testid="system-status-diagnostics"]')).toBeNull()
  })
})
