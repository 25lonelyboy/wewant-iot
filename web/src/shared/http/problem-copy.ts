/**
 * 平台稳定错误码到中文文案的映射（ADR-0019）：页面按 code 取文案，不解析后端 detail。
 * 新增错误码时与后端规约错误码表在同一 PR 登记。
 */
const problemCopyByCode = new Map<string, string>([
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
])

const fallbackProblemCopy = '操作失败，请稍后重试'

export function problemCopy(code: string): string {
  return problemCopyByCode.get(code) ?? fallbackProblemCopy
}
