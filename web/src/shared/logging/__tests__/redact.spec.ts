import { describe, expect, it } from 'vitest'

import { redactAttributes } from '../redact'

describe('log redaction', () => {
  it('drops sensitive keys and keeps ordinary attributes', () => {
    const attributes = redactAttributes({
      userId: 'user-1',
      password: 'p@ssw0rd',
      Authorization: 'Bearer secret',
      api_key: 'key-1',
      nested: { accessToken: 'token-1', attempts: 2 },
    })

    expect(attributes).toEqual({
      userId: 'user-1',
      nested: { attempts: 2 },
    })
  })

  it('drops request and response bodies', () => {
    const attributes = redactAttributes({
      body: { orderId: 'o-1' },
      requestBody: '{"password":"x"}',
      responseBody: '{"token":"y"}',
      status: 503,
    })

    expect(attributes).toEqual({ status: 503 })
  })

  it('drops header maps and prefixed credential keys', () => {
    const attributes = redactAttributes({
      headers: { authorization: 'Bearer secret' },
      requestHeaders: { 'x-api-key': 'key-1' },
      responseHeaders: { 'set-cookie': 'session-1' },
      'X-Api-Key': 'key-1',
      'x-auth-token': 'token-1',
      status: 503,
    })

    expect(attributes).toEqual({ status: 503 })
  })

  it('redacts objects inside arrays', () => {
    const attributes = redactAttributes({
      attempts: [{ token: 't-1', status: 401 }, { cookie: 'c-1', status: 503 }],
    })

    expect(attributes).toEqual({ attempts: [{ status: 401 }, { status: 503 }] })
  })

  it('terminates circular references', () => {
    const shared: Record<string, unknown> = { secret: 's-1' }
    shared.self = shared

    expect(redactAttributes({ shared })).toEqual({ shared: { self: '[Circular]' } })
  })

  it('keeps shared references that are not circular', () => {
    const shared = { id: 'shared-1' }

    expect(redactAttributes({ first: shared, second: shared })).toEqual({
      first: { id: 'shared-1' },
      second: { id: 'shared-1' },
    })
  })
})
