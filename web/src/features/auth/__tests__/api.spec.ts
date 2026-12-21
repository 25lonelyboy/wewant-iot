import { afterEach, describe, expect, it } from 'vitest'

import {
  ApiProblemError,
  clearWebApiClient,
  createWebApiClient,
  setWebApiClient,
} from '@/shared/http'
import type { ApiClient, components } from '@/shared/http'
import { createFakeBackend, jsonResponse, problemResponse, sessionGrant } from '@/shared/testing'
import type { FakeBackend } from '@/shared/testing'

import { changePasswordRequest, loginRequest, logoutRequest, refreshSessionRequest } from '../api'
import type { CurrentAccount, SessionGrant } from '../api'

async function requestBody(request: Request | undefined): Promise<unknown> {
  return JSON.parse((await request?.text()) ?? 'null') as unknown
}

describe('auth data access module', () => {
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

  it('exports contract type aliases constrained by generated schemas', () => {
    const grant: SessionGrant = sessionGrant('token-1')
    const account: CurrentAccount = grant.account
    const viaSchemaGrant: components['schemas']['SessionGrant'] = grant
    const viaSchemaAccount: components['schemas']['CurrentAccount'] = account

    expect(viaSchemaGrant.accessToken).toBe('token-1')
    expect(viaSchemaAccount.username).toBe('operator')
  })

  it('sends each auth command through the current shared client', async () => {
    const backend = createFakeBackend()
      .on('POST', '/api/v1/auth/login', () => jsonResponse(sessionGrant('token-login')))
      .on('POST', '/api/v1/auth/refresh', () => jsonResponse(sessionGrant('token-refresh')))
      .on('POST', '/api/v1/auth/logout', () => new Response(null, { status: 204 }))
      .on('POST', '/api/v1/auth/password-changes', () =>
        jsonResponse(sessionGrant('token-password')),
      )
    installClient(backend)

    await expect(loginRequest('operator', 'secret-1')).resolves.toMatchObject({
      accessToken: 'token-login',
    })
    await expect(refreshSessionRequest()).resolves.toMatchObject({
      accessToken: 'token-refresh',
    })
    await expect(logoutRequest()).resolves.toBeUndefined()
    await expect(changePasswordRequest('secret-1', 'new-secret-2')).resolves.toMatchObject({
      accessToken: 'token-password',
    })

    const login = backend.requestsTo('/api/v1/auth/login')[0]
    expect(login?.method).toBe('POST')
    expect(await requestBody(login)).toEqual({ username: 'operator', password: 'secret-1' })

    const refresh = backend.requestsTo('/api/v1/auth/refresh')[0]
    expect(refresh?.method).toBe('POST')

    const logout = backend.requestsTo('/api/v1/auth/logout')[0]
    expect(logout?.method).toBe('POST')

    const changePassword = backend.requestsTo('/api/v1/auth/password-changes')[0]
    expect(changePassword?.method).toBe('POST')
    expect(await requestBody(changePassword)).toEqual({
      currentPassword: 'secret-1',
      newPassword: 'new-secret-2',
    })
  })

  it('maps problem responses to ApiProblemError without producing copy', async () => {
    const backend = createFakeBackend().on('POST', '/api/v1/auth/login', () =>
      problemResponse(401, 'platform.invalid-credentials'),
    )
    installClient(backend)

    const error: unknown = await loginRequest('operator', 'wrong').catch(
      (failure: unknown) => failure,
    )

    expect(error).toBeInstanceOf(ApiProblemError)
    expect(error).toMatchObject({ status: 401, code: 'platform.invalid-credentials' })
  })
})
