import { describe, expect, it } from 'vitest'

import { redactAttributes } from '../redact'

describe('日志脱敏', () => {
  it('丢弃敏感键并保留普通属性', () => {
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

  it('丢弃请求体与响应体', () => {
    const attributes = redactAttributes({
      body: { orderId: 'o-1' },
      requestBody: '{"password":"x"}',
      responseBody: '{"token":"y"}',
      status: 503,
    })

    expect(attributes).toEqual({ status: 503 })
  })

  it('数组内的对象同样脱敏', () => {
    const attributes = redactAttributes({
      attempts: [{ token: 't-1', status: 401 }, { cookie: 'c-1', status: 503 }],
    })

    expect(attributes).toEqual({ attempts: [{ status: 401 }, { status: 503 }] })
  })

  it('循环引用不抛错并以占位符终止', () => {
    const shared: Record<string, unknown> = { secret: 's-1' }
    shared.self = shared

    expect(redactAttributes({ shared })).toEqual({ shared: { self: '[Circular]' } })
  })
})
