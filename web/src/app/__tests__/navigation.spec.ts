import { createMemoryHistory } from 'vue-router'
import { afterEach, describe, expect, it, vi } from 'vitest'

import navProbeRoutes from '@/features/__tests__/fixtures/nav-probe/routes'
import { collectNavigation } from '@/shared/navigation'

import { createAppRouter } from '../router'
import { mountApp, textResponse } from '../testing'
import type { MountedApp } from '../testing'

describe('feature route manifests and navigation', () => {
  let mounted: MountedApp | undefined

  afterEach(() => {
    mounted?.dispose()
    mounted = undefined
  })

  it('discovers feature route manifests without app-level route imports', () => {
    const router = createAppRouter(createMemoryHistory())

    expect(router.hasRoute('home')).toBe(true)
    expect(router.hasRoute('route-error')).toBe(true)
    expect(router.hasRoute('not-found')).toBe(true)
    expect(router.hasRoute('login')).toBe(true)
    expect(router.hasRoute('change-password')).toBe(true)
    expect(router.hasRoute('system-status')).toBe(true)
    expect(router.resolve('/login').name).toBe('login')
    expect(router.resolve('/change-password').name).toBe('change-password')
    expect(router.resolve('/system-status').name).toBe('system-status')
    expect(router.resolve('/no-such-page').name).toBe('not-found')
    expect(collectNavigation(router.getRoutes())).toEqual([
      { label: '首页', order: 0, path: '/' },
    ])
  })

  it('renders the main navigation from collected routes and keeps non-nav pages out', async () => {
    mounted = await mountApp({ path: '/' })
    const { root } = mounted

    await vi.waitFor(() => {
      expect(root.querySelectorAll('nav a')).toHaveLength(1)
    })
    const nav = root.querySelector('nav')
    expect(nav?.getAttribute('aria-label')).toBe('主导航')
    const links = [...root.querySelectorAll('nav a')].map((link) => ({
      text: link.textContent?.trim(),
      href: link.getAttribute('href'),
    }))
    expect(links).toEqual([{ text: '首页', href: '/' }])
    expect(nav?.textContent ?? '').not.toContain('系统状态')
    expect(nav?.textContent ?? '').not.toContain('修改密码')
    expect(nav?.textContent ?? '').not.toContain('登录')
  })

  it('registers an injected feature manifest and renders its navigation ordered by order', async () => {
    mounted = await mountApp({
      path: '/nav-probe-beta',
      handle: (backend) => {
        backend.on('GET', '/health/ready', () => textResponse('Healthy'))
      },
      featureManifests: [
        {
          source: 'src/features/__tests__/fixtures/nav-probe/routes.ts',
          routes: navProbeRoutes,
        },
      ],
    })
    const { root, router } = mounted

    await vi.waitFor(() => {
      expect(root.querySelector('[data-testid="nav-probe"]')).not.toBeNull()
    })
    expect(router.currentRoute.value.name).toBe('nav-probe-beta')
    expect(router.hasRoute('nav-probe-alpha')).toBe(true)
    expect(collectNavigation(router.getRoutes())).toEqual([
      { label: '首页', order: 0, path: '/' },
      { label: '探针乙', order: 10, path: '/nav-probe-beta' },
      { label: '探针甲', order: 20, path: '/nav-probe-alpha' },
    ])
    const navLabels = [...root.querySelectorAll('nav a')].map((link) =>
      link.textContent?.trim(),
    )
    expect(navLabels).toEqual(['首页', '探针乙', '探针甲'])
  })

  it('validates injected manifests through the shared validation in test mode', () => {
    expect(() =>
      createAppRouter(createMemoryHistory(), {
        featureManifests: [{ source: 'src/features/broken/routes.ts', routes: 'broken' }],
      }),
    ).toThrow(/src\/features\/broken\/routes\.ts/)

    expect(() =>
      createAppRouter(createMemoryHistory(), {
        featureManifests: [
          {
            source: 'src/features/conflict/routes.ts',
            routes: [
              { path: '/', name: 'conflict-home', component: () => Promise.resolve(null) },
            ],
          },
        ],
      }),
    ).toThrow(/路由 path 重复："\/"/)
  })
})
