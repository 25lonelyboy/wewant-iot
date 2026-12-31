import { describe, expect, it } from 'vitest'

import { problemCopy, problemCopyWithRetryAfter } from '../problem-copy'

describe('problemCopy', () => {
  it.each([
    ['platform.unexpected', '系统出了点问题，请稍后再试'],
    ['platform.unauthenticated', '登录已失效，请重新登录'],
    ['platform.invalid-credentials', '登录名或密码不正确'],
    ['platform.too-many-attempts', '尝试太频繁，请稍后再试'],
    ['platform.validation-failed', '填写内容有误，请检查后重试'],
    ['platform.forbidden', '没有权限执行此操作'],
    ['platform.password-change-required', '请先修改密码后再继续'],
    ['platform.current-password-incorrect', '当前密码不正确'],
    ['platform.password-too-short', '新密码太短，请再长一些'],
    ['platform.password-too-long', '新密码太长，请缩短一些'],
    ['platform.password-too-weak', '新密码太常见或容易猜到，请换一个'],
    ['platform.password-unchanged', '新密码不能与当前密码相同'],
  ])('maps %s to its Chinese copy', (code, expected) => {
    expect(problemCopy(code)).toBe(expected)
  })

  it('falls back for unregistered or prototype-like codes', () => {
    expect(problemCopy('platform.unknown')).toBe('操作失败，请稍后重试')
    expect(problemCopy('toString')).toBe('操作失败，请稍后重试')
  })

  it('adds the Retry-After delay to throttling copy only when present', () => {
    expect(problemCopyWithRetryAfter('platform.too-many-attempts', 45)).toBe(
      '尝试太频繁，请在 45 秒后重试',
    )
    expect(problemCopyWithRetryAfter('platform.too-many-attempts')).toBe(
      '尝试太频繁，请稍后再试',
    )
    expect(problemCopyWithRetryAfter('platform.invalid-credentials', 45)).toBe(
      '登录名或密码不正确',
    )
  })
})
