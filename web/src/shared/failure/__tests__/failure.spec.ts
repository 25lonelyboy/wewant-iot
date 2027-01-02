import { afterEach, describe, expect, it } from 'vitest'

import {
  ApiProblemError,
  NetworkError,
  TimeoutError,
  UnexpectedResponseError,
} from '@/shared/http'
import type { ErrorCode, ProblemDetails } from '@/shared/http'

import {
  clearFailureMessages,
  describeFailure,
  getFailureMessages,
  presentFailure,
  setFailureMessages,
} from '../index'
import { platformFailureMessages } from '../platform-failure-messages'
import type { PartialFailureMessages } from '../index'

const testMessages = {
  'platform.unexpected': { message: '测试通用失败' },
  'platform.validation-failed': { message: '填写内容有误，请检查后重试' },
  'platform.invalid-credentials': { message: '登录名或密码不正确' },
  'platform.too-many-attempts': {
    message: '尝试太频繁，请稍后再试',
    retryAfterMessage: '尝试太频繁，请在 {seconds} 秒后重试',
  },
} satisfies PartialFailureMessages

const traceId = '4bf92f3577b34da6a3ce929d0e0e4736'

function problemError(
  status: number,
  code: string,
  options: {
    errors?: Record<string, string[]>
    retryAfterSeconds?: number
    traceId?: string
  } = {},
): ApiProblemError {
  const body: ProblemDetails = {
    type: 'about:blank',
    title: 'Error',
    status,
    code: code as ErrorCode,
    traceId: options.traceId ?? traceId,
  }
  if (options.errors) body.errors = options.errors
  return new ApiProblemError(status, body, options.retryAfterSeconds)
}

describe('failure presentation', () => {
  const installed: PartialFailureMessages[] = []

  function install(messages: PartialFailureMessages = testMessages): PartialFailureMessages {
    setFailureMessages(messages)
    installed.push(messages)
    return messages
  }

  afterEach(() => {
    for (const messages of installed.splice(0)) clearFailureMessages(messages)
  })

  it('maps known problem codes to user copy and field messages without diagnostic fields', () => {
    install()

    const result = presentFailure(
      problemError(400, 'platform.validation-failed', {
        errors: {
          currentPassword: ['Current password is required.'],
          newPassword: ['New password is required.'],
        },
      }),
    )

    expect(result).toEqual({
      message: '填写内容有误，请检查后重试',
      fieldMessages: {
        currentPassword: '填写内容有误，请检查后重试',
        newPassword: '填写内容有误，请检查后重试',
      },
    })
    expect(Object.keys(result).sort()).toEqual(['fieldMessages', 'message'])
    const serialized = JSON.stringify(result)
    expect(serialized).not.toContain('platform.validation-failed')
    expect(serialized).not.toContain(traceId)
    expect(serialized).not.toContain('Current password is required.')
  })

  it('returns no field messages when the problem has no errors', () => {
    install()

    expect(presentFailure(problemError(500, 'platform.unexpected'))).toEqual({
      message: '测试通用失败',
      fieldMessages: {},
    })
  })

  it('falls back for unknown and prototype-like problem codes including their field messages', () => {
    install()

    expect(presentFailure(problemError(500, 'platform.future-code'))).toEqual({
      message: '操作失败，请稍后重试',
      fieldMessages: {},
    })
    expect(presentFailure(problemError(400, 'toString'))).toEqual({
      message: '操作失败，请稍后重试',
      fieldMessages: {},
    })
    expect(
      presentFailure(
        problemError(400, 'platform.future-code', {
          errors: { username: ['Required.'] },
        }),
      ),
    ).toEqual({
      message: '操作失败，请稍后重试',
      fieldMessages: { username: '操作失败，请稍后重试' },
    })
  })

  it('falls back for codes missing from a partial installed table', () => {
    install({ 'platform.unexpected': { message: '测试通用失败' } })

    expect(presentFailure(problemError(401, 'platform.invalid-credentials'))).toEqual({
      message: '操作失败，请稍后重试',
      fieldMessages: {},
    })
  })

  it('covers network, timeout, unexpected response and unknown errors', () => {
    install()

    expect(presentFailure(new NetworkError())).toEqual({
      message: '网络不可达，请稍后重试',
      fieldMessages: {},
    })
    expect(presentFailure(new TimeoutError())).toEqual({
      message: '请求超时，请稍后重试',
      fieldMessages: {},
    })
    expect(presentFailure(new UnexpectedResponseError(503))).toEqual({
      message: '服务返回异常，请稍后重试',
      fieldMessages: {},
    })
    expect(presentFailure(new Error('boom'))).toEqual({
      message: '操作失败，请稍后重试',
      fieldMessages: {},
    })
    expect(presentFailure('not an error')).toEqual({
      message: '操作失败，请稍后重试',
      fieldMessages: {},
    })
  })

  it('formats retry-after copy from the time template and falls back to static copy when missing', () => {
    install()

    expect(
      presentFailure(problemError(429, 'platform.too-many-attempts', { retryAfterSeconds: 45 }))
        .message,
    ).toBe('尝试太频繁，请在 45 秒后重试')
    expect(presentFailure(problemError(429, 'platform.too-many-attempts')).message).toBe(
      '尝试太频繁，请稍后再试',
    )
    expect(
      presentFailure(problemError(401, 'platform.invalid-credentials', { retryAfterSeconds: 45 }))
        .message,
    ).toBe('登录名或密码不正确')
  })

  it('describes diagnostics separately from user copy', () => {
    expect(describeFailure(problemError(429, 'platform.too-many-attempts'))).toEqual({
      kind: 'problem',
      status: 429,
      code: 'platform.too-many-attempts',
      traceId,
    })
    expect(describeFailure(new UnexpectedResponseError(503))).toEqual({
      kind: 'unexpected-response',
      status: 503,
    })
    expect(describeFailure(new TimeoutError())).toEqual({ kind: 'timeout' })
    expect(describeFailure(new NetworkError())).toEqual({ kind: 'network' })
    expect(describeFailure(new Error('boom'))).toEqual({ kind: 'unknown' })
    expect(describeFailure(null)).toEqual({ kind: 'unknown' })
  })

  it('requires an installed table and clears only the matching instance', () => {
    expect(() => getFailureMessages()).toThrow('共享失败文案表尚未安装')
    expect(() => presentFailure(problemError(500, 'platform.unexpected'))).toThrow(
      '共享失败文案表尚未安装',
    )

    const custom = { 'platform.unexpected': { message: '自定义失败' } } satisfies PartialFailureMessages
    setFailureMessages(custom)
    expect(getFailureMessages()).toBe(custom)
    expect(presentFailure(problemError(500, 'platform.unexpected')).message).toBe('自定义失败')

    clearFailureMessages(testMessages)
    expect(getFailureMessages()).toBe(custom)

    clearFailureMessages(custom)
    expect(() => getFailureMessages()).toThrow('共享失败文案表尚未安装')
    expect(() => presentFailure(new NetworkError())).toThrow('共享失败文案表尚未安装')
  })
})

describe('platform failure messages', () => {
  it('owns copy for every framework platform code', () => {
    expect(Object.keys(platformFailureMessages).sort()).toEqual([
      'platform.forbidden',
      'platform.malformed-request',
      'platform.password-change-required',
      'platform.request-rejected',
      'platform.too-many-attempts',
      'platform.unauthenticated',
      'platform.unexpected',
      'platform.validation-failed',
    ])
    expect(platformFailureMessages['platform.too-many-attempts']).toEqual({
      message: '尝试太频繁，请稍后再试',
      retryAfterMessage: '尝试太频繁，请在 {seconds} 秒后重试',
    })
    for (const copy of Object.values(platformFailureMessages)) {
      expect(copy.message.length).toBeGreaterThan(0)
    }
  })
})
