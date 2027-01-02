import type { PartialFailureMessages } from '@/shared/failure'

/** 认证场景码文案：与平台治理模块 `AuthenticationErrors` 声明归属对应。 */
const authFailureMessages = {
  'platform.invalid-credentials': { message: '登录名或密码不正确' },
  'platform.current-password-incorrect': { message: '当前密码不正确' },
  'platform.password-too-short': { message: '新密码太短，请再长一些' },
  'platform.password-too-long': { message: '新密码太长，请缩短一些' },
  'platform.password-too-weak': { message: '新密码太常见或容易猜到，请换一个' },
  'platform.password-unchanged': { message: '新密码不能与当前密码相同' },
} satisfies PartialFailureMessages

export default authFailureMessages

declare module '@/shared/failure' {
  interface FailureMessageTables {
    auth: typeof authFailureMessages
  }
}
