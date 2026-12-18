const INTERNAL_ORIGIN = 'http://wewant-iot.internal'

/** 只接受站内绝对路径作为登录后回跳目标；拒绝外链、协议相对地址与登录页自身。 */
export function safeRedirect(raw: unknown): string | null {
  if (typeof raw !== 'string' || raw.length === 0) return null
  if (!raw.startsWith('/') || raw.startsWith('//') || raw.includes('\\')) return null
  try {
    const parsed = new URL(raw, INTERNAL_ORIGIN)
    if (parsed.origin !== INTERNAL_ORIGIN) return null
    const normalizedPath = parsed.pathname.toLowerCase().replace(/\/+$/, '') || '/'
    if (normalizedPath === '/login') return null
    return raw
  } catch {
    return null
  }
}

export function resolveLoginTarget(raw: unknown): string | { name: 'home' } {
  return safeRedirect(raw) ?? { name: 'home' }
}
