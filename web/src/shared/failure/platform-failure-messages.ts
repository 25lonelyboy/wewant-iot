import type { PartialFailureMessages } from './types'

/**
 * 平台通用码文案：与框架问题契约的平台码（PlatformProblemCodes）归属对应；
 * 平台治理模块的认证场景码文案归认证功能的 `failure-message.ts`。
 */
export const platformFailureMessages = {
  'platform.validation-failed': { message: '填写内容有误，请检查后重试' },
  'platform.malformed-request': { message: '请求内容有误，请稍后重试' },
  'platform.request-rejected': { message: '请求无法处理，请稍后重试' },
  'platform.unauthenticated': { message: '登录已失效，请重新登录' },
  'platform.forbidden': { message: '没有权限执行此操作' },
  'platform.password-change-required': { message: '请先修改密码后再继续' },
  'platform.too-many-attempts': {
    message: '尝试太频繁，请稍后再试',
    retryAfterMessage: '尝试太频繁，请在 {seconds} 秒后重试',
  },
  'platform.unexpected': { message: '系统出了点问题，请稍后再试' },
} satisfies PartialFailureMessages
