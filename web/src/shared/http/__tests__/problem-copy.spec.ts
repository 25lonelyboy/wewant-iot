import { describe, expect, it } from 'vitest'

import { problemCopy } from '../problem-copy'

describe('problemCopy', () => {
  it.each([
    ['platform.unexpected', '服务出现异常，请稍后重试'],
    ['platform.unauthenticated', '登录状态已失效，请重新登录'],
    ['platform.invalid-credentials', '用户名或密码错误，或账号不可用'],
    ['platform.too-many-attempts', '尝试次数过多，请稍后再试'],
    ['platform.validation-failed', '提交的内容不符合要求，请检查后重试'],
    ['platform.password-change-required', '请先修改口令后再继续'],
    ['platform.current-password-incorrect', '当前口令不正确'],
    ['platform.password-too-short', '新口令至少需要 15 个 Unicode 码点'],
    ['platform.password-too-long', '新口令不能超过 128 个 Unicode 码点'],
    ['platform.password-blocked', '新口令过于常见或包含账号、产品名称等易猜内容'],
    ['platform.password-unchanged', '新口令不能与当前口令相同'],
  ])('maps %s to its Chinese copy', (code, expected) => {
    expect(problemCopy(code)).toBe(expected)
  })

  it('falls back for unregistered or prototype-like codes', () => {
    expect(problemCopy('platform.unknown')).toBe('操作失败，请稍后重试')
    expect(problemCopy('toString')).toBe('操作失败，请稍后重试')
  })
})
