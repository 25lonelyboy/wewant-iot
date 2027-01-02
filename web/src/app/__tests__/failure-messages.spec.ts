import { describe, expect, it } from 'vitest'

import authFailureMessages from '@/features/auth/failure-message'
import { platformFailureMessages } from '@/shared/failure'

import { failureMessageTables, failureMessages } from '../failure-messages'

describe('failure message aggregation', () => {
  it('merges every ownership table without duplicate keys', () => {
    const owners = new Map<string, number>()
    for (const table of failureMessageTables) {
      for (const code of Object.keys(table)) {
        owners.set(code, (owners.get(code) ?? 0) + 1)
      }
    }

    expect([...owners.entries()].filter(([, count]) => count > 1)).toEqual([])
    expect(Object.keys(failureMessages).sort()).toEqual([...owners.keys()].sort())
  })

  it('discovers feature failure message tables automatically', () => {
    expect(failureMessageTables).toContain(platformFailureMessages)
    expect(failureMessageTables).toContain(authFailureMessages)
  })

  it('keeps auth domain copy in the auth feature table', () => {
    expect(authFailureMessages).toEqual({
      'platform.invalid-credentials': { message: '登录名或密码不正确' },
      'platform.current-password-incorrect': { message: '当前密码不正确' },
      'platform.password-too-short': { message: '新密码太短，请再长一些' },
      'platform.password-too-long': { message: '新密码太长，请缩短一些' },
      'platform.password-too-weak': { message: '新密码太常见或容易猜到，请换一个' },
      'platform.password-unchanged': { message: '新密码不能与当前密码相同' },
    })
  })
})
