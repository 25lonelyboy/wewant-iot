import { QueryClient } from '@tanstack/vue-query'
import type { QueryFunctionContext } from '@tanstack/vue-query'
import { afterEach, describe, expect, it } from 'vitest'

import {
  clearWebApiClient,
  createWebApiClient,
  getWebApiClient,
  setWebApiClient,
} from '@/shared/http'
import type { ApiClient } from '@/shared/http'
import { createFakeBackend, textResponse } from '@/shared/testing'
import type { FakeBackend } from '@/shared/testing'

import { readinessQueryKey, readinessQueryOptions } from '../api'

type ReadinessQueryFn = (
  context: QueryFunctionContext<ReturnType<typeof readinessQueryKey>>,
) => Promise<string>

function runQueryFn(signal: AbortSignal): Promise<string> {
  const options = readinessQueryOptions()
  const queryFn = options.queryFn as unknown as ReadinessQueryFn
  return queryFn({
    client: new QueryClient(),
    queryKey: options.queryKey,
    signal,
    meta: undefined,
  })
}

describe('system status data access module', () => {
  const installedClients: ApiClient[] = []

  function installClient(backend: FakeBackend): void {
    const client = createWebApiClient({ fetch: backend.fetch })
    setWebApiClient(client)
    installedClients.push(client)
  }

  afterEach(() => {
    for (const client of installedClients) clearWebApiClient(client)
    installedClients.length = 0
  })

  it('exposes the readiness query key as a feature and resource tuple', () => {
    expect(readinessQueryKey()).toEqual(['system-status', 'readiness'])
  })

  it('builds query options as a pure factory without an installed client or request', () => {
    expect(() => getWebApiClient()).toThrow('共享 HTTP 客户端尚未安装')
    const options = readinessQueryOptions()

    expect(options.queryKey).toEqual(readinessQueryKey())
    expect(typeof options.queryFn).toBe('function')
    expect(() => getWebApiClient()).toThrow('共享 HTTP 客户端尚未安装')
  })

  it('reads the readiness text through the current client', async () => {
    const backend = createFakeBackend().on('GET', '/health/ready', () => textResponse('Healthy'))
    installClient(backend)

    const result = await runQueryFn(new AbortController().signal)

    expect(result).toBe('Healthy')
    const request = backend.requestsTo('/health/ready')[0]
    expect(request?.method).toBe('GET')
    expect(request?.signal).toBeDefined()
  })

  it('forwards the query abort signal to the shared client request', async () => {
    let seenSignal: AbortSignal | undefined
    let markSeen: (() => void) | undefined
    const requestSeen = new Promise<void>((resolve) => {
      markSeen = resolve
    })
    const backend = createFakeBackend().on('GET', '/health/ready', (request) => {
      seenSignal = request.signal
      markSeen?.()
      return new Promise<Response>((_resolve, reject) => {
        request.signal.addEventListener('abort', () => {
          reject(new DOMException('This operation was aborted', 'AbortError'))
        })
      })
    })
    installClient(backend)
    const controller = new AbortController()

    const pending = runQueryFn(controller.signal)
    await requestSeen
    expect(seenSignal?.aborted).toBe(false)
    controller.abort()

    await expect(pending).rejects.toMatchObject({ name: 'AbortError' })
    expect(seenSignal?.aborted).toBe(true)
  })
})
