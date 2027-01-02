/**
 * 平台稳定错误码到中文文案的映射（ADR-0019）：页面按 code 取文案，不解析后端 detail。
 * 新增错误码时与后端错误码声明表及契约枚举在同一 PR 登记。
 */
const problemCopyByCode = new Map<string, string>([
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
])

const fallbackProblemCopy = '操作失败，请稍后重试'

export function problemCopy(code: string): string {
  return problemCopyByCode.get(code) ?? fallbackProblemCopy
}

/** 429 限流文案：存在 Retry-After 秒数时展示等待时间，其余错误码回落到稳定文案。 */
export function problemCopyWithRetryAfter(code: string, retryAfterSeconds?: number): string {
  if (code === 'platform.too-many-attempts' && retryAfterSeconds !== undefined) {
    return `尝试太频繁，请在 ${retryAfterSeconds} 秒后重试`
  }
  return problemCopy(code)
}
