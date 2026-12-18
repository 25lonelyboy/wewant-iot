const INTERNAL_ORIGIN = 'http://wewant-iot.internal'

function normalizedPathname(raw: string): string {
  return new URL(raw, INTERNAL_ORIGIN).pathname.toLowerCase().replace(/\/+$/, '') || '/'
}

/** 只接受站内绝对路径作为登录后回跳目标；拒绝外链、协议相对地址与登录页自身。 */
export function safeRedirect(raw: unknown): string | null {
  if (typeof raw !== 'string' || raw.length === 0) return null
  if (!raw.startsWith('/') || raw.startsWith('//') || raw.includes('\\')) return null
  try {
    const parsed = new URL(raw, INTERNAL_ORIGIN)
    if (parsed.origin !== INTERNAL_ORIGIN) return null
    if (normalizedPathname(raw) === '/login') return null
    return raw
  } catch {
    return null
  }
}

export function resolveLoginTarget(raw: unknown): string | { name: 'home' } {
  return safeRedirect(raw) ?? { name: 'home' }
}

/** 改密成功后的回跳目标：沿用站内绝对路径规则，并拒绝回到改密页自身。 */
export function resolveChangePasswordTarget(raw: unknown): string | { name: 'home' } {
  const target = safeRedirect(raw)
  if (!target) return { name: 'home' }
  return normalizedPathname(target) === '/change-password' ? { name: 'home' } : target
}
