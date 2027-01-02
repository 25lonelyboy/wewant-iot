import { defineComponent, h } from 'vue'
import { afterEach, describe, expect, it } from 'vitest'
import type { RouteRecordRaw } from 'vue-router'

import { getFailureMessages, platformFailureMessages, presentFailure } from '@/shared/failure'
import { ApiProblemError, getWebApiClient } from '@/shared/http'
import type { ProblemDetails } from '@/shared/http'

import {
  createFakeBackend,
  jsonResponse,
  mountFeature,
  problemResponse,
  sessionGrant,
  textResponse,
} from '../index'
import type { MountedFeature, SessionGrant } from '../index'

describe('fake backend', () => {
  it('returns a contract ProblemDetails 404 for unregistered paths', async () => {
    const backend = createFakeBackend()
    const response = await backend.fetch(new Request('http://localhost/api/v1/unknown'))

    expect(response.status).toBe(404)
    expect(response.headers.get('content-type')).toBe('application/problem+json')
    const body = (await response.json()) as ProblemDetails
    expect(body).toMatchObject({
      type: 'about:blank',
      status: 404,
      code: 'platform.request-rejected',
      traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
    })
    expect(body.title).toBeTruthy()
  })

  it('matches handlers by method and pathname and lets later registrations override earlier ones', async () => {
    const backend = createFakeBackend()
    backend
      .on('GET', '/health/ready', () => textResponse('first'))
      .on('get', '/health/ready', () => textResponse('second'))
      .on('POST', '/health/ready', () => textResponse('posted'))

    const readyResponse = await backend.fetch(new Request('http://localhost/health/ready?probe=1'))
    await expect(readyResponse.text()).resolves.toBe('second')
    const postedResponse = await backend.fetch(
      new Request('http://localhost/health/ready', { method: 'POST' }),
    )
    await expect(postedResponse.text()).resolves.toBe('posted')
  })

  it('records requests in order and filters them by pathname', async () => {
    const backend = createFakeBackend()
    backend.on('GET', '/health/ready', () => textResponse('Healthy'))

    await backend.fetch(
      new Request('http://localhost/health/ready?probe=1', {
        headers: { authorization: 'Bearer token-1' },
      }),
    )
    await backend.fetch(new Request('http://localhost/api/v1/auth/refresh', { method: 'POST' }))

    expect(backend.requests).toHaveLength(2)
    expect(
      backend.requests.map((request) => `${request.method} ${new URL(request.url).pathname}`),
    ).toEqual(['GET /health/ready', 'POST /api/v1/auth/refresh'])

    const readinessRequests = backend.requestsTo('/health/ready')
    expect(readinessRequests).toHaveLength(1)
    expect(readinessRequests[0]?.method).toBe('GET')
    expect(readinessRequests[0]?.headers.get('authorization')).toBe('Bearer token-1')
    expect(backend.requestsTo('/api/v1/auth/refresh')[0]?.method).toBe('POST')
    expect(backend.requestsTo('/missing')).toHaveLength(0)
  })
})

describe('contract fixtures', () => {
  it('builds a session grant constrained to the contract with default account and overrides', () => {
    const grant: SessionGrant = sessionGrant()
    expect(grant).toEqual({
      accessToken: 'token-1',
      tokenType: 'Bearer',
      accessTokenExpiresAt: '2026-12-18T00:15:00.000Z',
      account: {
        id: '018f5a00-0000-7000-8000-000000000001',
        username: 'operator',
        displayName: '操作员甲',
        status: 'active',
        passwordChangeRequired: false,
      },
    })

    const forced: SessionGrant = sessionGrant('token-2', {
      passwordChangeRequired: true,
      account: { displayName: '操作员乙' },
    })
    expect(forced.accessToken).toBe('token-2')
    expect(forced.account).toMatchObject({
      id: '018f5a00-0000-7000-8000-000000000001',
      username: 'operator',
      displayName: '操作员乙',
      status: 'active',
      passwordChangeRequired: true,
    })
  })

  it('builds contract ProblemDetails responses with optional fields and headers', async () => {
    const response = problemResponse(500, 'platform.unexpected', {
      title: 'Internal Server Error',
      detail: 'unexpected failure',
      errors: { field: ['invalid'] },
      headers: { 'retry-after': '45' },
    })

    expect(response.status).toBe(500)
    expect(response.headers.get('content-type')).toBe('application/problem+json')
    expect(response.headers.get('retry-after')).toBe('45')
    const body = (await response.json()) as ProblemDetails
    expect(body).toEqual({
      type: 'about:blank',
      title: 'Internal Server Error',
      status: 500,
      detail: 'unexpected failure',
      code: 'platform.unexpected',
      traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
      errors: { field: ['invalid'] },
    })
  })

  it('builds JSON and text responses', async () => {
    const json = jsonResponse({ ok: true })
    expect(json.status).toBe(200)
    expect(json.headers.get('content-type')).toBe('application/json')
    await expect(json.json()).resolves.toEqual({ ok: true })

    const text = textResponse('Healthy', 201)
    expect(text.status).toBe(201)
    expect(text.headers.get('content-type')).toBe('text/plain')
    await expect(text.text()).resolves.toBe('Healthy')
  })
})

describe('mountFeature', () => {
  let mounted: MountedFeature | undefined

  afterEach(() => {
    mounted?.dispose()
    mounted = undefined
  })

  it('mounts only the provided feature routes and renders the feature view', async () => {
    const ProbeView = defineComponent({
      name: 'ProbeView',
      setup: () => () => h('section', { 'data-testid': 'probe-page' }, '探针页面'),
    })
    const routes: RouteRecordRaw[] = [{ path: '/probe', name: 'probe', component: ProbeView }]

    mounted = await mountFeature(routes, { path: '/probe' })

    expect(mounted.root.querySelector('[data-testid="probe-page"]')?.textContent).toBe('探针页面')
    expect(mounted.router.currentRoute.value.name).toBe('probe')
    expect(mounted.router.hasRoute('system-status')).toBe(false)
    expect(mounted.router.resolve('/system-status').matched).toHaveLength(0)
    expect(mounted.router.getRoutes().map((route) => route.path)).toEqual(['/probe'])
  })

  it('injects a fake backend through the current web api client and clears it on dispose', async () => {
    const ProbeView = defineComponent({
      name: 'ProbeView',
      setup: () => () => h('div', '探针'),
    })

    mounted = await mountFeature([{ path: '/probe', name: 'probe', component: ProbeView }], {
      path: '/probe',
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

  it('installs platform failure messages by default and clears them on dispose', async () => {
    const ProbeView = defineComponent({
      name: 'ProbeView',
      setup: () => () => h('div', '探针'),
    })

    mounted = await mountFeature([{ path: '/probe', name: 'probe', component: ProbeView }], {
      path: '/probe',
    })

    expect(getFailureMessages()).toBe(platformFailureMessages)
    expect(
      presentFailure(
        new ApiProblemError(500, {
          type: 'about:blank',
          title: 'Error',
          status: 500,
          code: 'platform.unexpected',
          traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
        }),
      ).message,
    ).toBe('系统出了点问题，请稍后再试')

    mounted.dispose()
    mounted = undefined
    expect(() => getFailureMessages()).toThrow('共享失败文案表尚未安装')
  })

  it('lets a mounted feature inject its own failure message table', async () => {
    const ProbeView = defineComponent({
      name: 'ProbeView',
      setup: () => () => h('div', '探针'),
    })
    const customMessages = { 'platform.unexpected': { message: '自定义通用失败' } }

    mounted = await mountFeature([{ path: '/probe', name: 'probe', component: ProbeView }], {
      path: '/probe',
      failureMessages: customMessages,
    })

    expect(getFailureMessages()).toBe(customMessages)
    expect(
      presentFailure(
        new ApiProblemError(500, {
          type: 'about:blank',
          title: 'Error',
          status: 500,
          code: 'platform.unexpected',
          traceId: '4bf92f3577b34da6a3ce929d0e0e4736',
        }),
      ).message,
    ).toBe('自定义通用失败')

    mounted.dispose()
    mounted = undefined
    expect(() => getFailureMessages()).toThrow('共享失败文案表尚未安装')
  })
})
