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

  it('renders the ProblemDetails failure state', async () => {
    mounted = await mountApp({
      path: '/system-status',
      handle: (backend) => {
        backend.on('GET', '/health/ready', () =>
          problemResponse(503, 'platform.unavailable', {
            title: 'Service Unavailable',
            detail: 'readiness check failed',
          }),
        )
      },
    })
    const { root } = mounted

    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="system-status-error"]')).not.toBeNull()
    })

    expect(root.querySelector('[data-testid="system-status-error-code"]')?.textContent).toContain(
      'platform.unavailable',
    )
    expect(
      root.querySelector('[data-testid="system-status-error-trace-id"]')?.textContent,
    ).toContain('4bf92f3577b34da6a3ce929d0e0e4736')
  })

  it('renders the HTTP status for a non-contract failure response', async () => {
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

    expect(root.textContent).toContain('响应不符合契约')
    expect(root.textContent).toContain('503')
  })
})
