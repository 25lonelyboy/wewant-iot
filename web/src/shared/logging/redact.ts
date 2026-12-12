import type { LogAttributes, LogRecord } from './record'

const SENSITIVE_KEYS = new Set([
  'authorization',
  'proxyauthorization',
  'cookie',
  'setcookie',
  'password',
  'passwd',
  'secret',
  'clientsecret',
  'token',
  'accesstoken',
  'refreshtoken',
  'idtoken',
  'apikey',
  'credential',
  'credentials',
  'privatekey',
  'session',
  'sessionid',
  'csrf',
  'csrftoken',
])

const BODY_KEYS = new Set(['body', 'requestbody', 'responsebody'])

const HEADER_KEYS = new Set(['headers', 'requestheaders', 'responseheaders'])

const SENSITIVE_SUFFIXES = [
  'apikey',
  'authorization',
  'cookie',
  'password',
  'passwd',
  'secret',
  'token',
  'credential',
  'credentials',
  'privatekey',
]

const MAX_DEPTH = 6

function normalizeKey(key: string): string {
  return key.replace(/[-_]/g, '').toLowerCase()
}

function isDroppedKey(key: string): boolean {
  const normalized = normalizeKey(key)
  if (SENSITIVE_KEYS.has(normalized) || BODY_KEYS.has(normalized) || HEADER_KEYS.has(normalized)) {
    return true
  }
  return SENSITIVE_SUFFIXES.some((suffix) => normalized.endsWith(suffix))
}

/** 递归丢弃凭据键、请求/响应头与请求/响应体键；返回新对象，不修改入参。 */
export function redactAttributes(attributes: LogAttributes): LogAttributes {
  return redactValue(attributes, 0, new WeakSet()) as LogAttributes
}

export function redactLogRecord(record: LogRecord): LogRecord {
  return { ...record, attributes: redactAttributes(record.attributes) }
}

function redactValue(value: unknown, depth: number, seen: WeakSet<object>): unknown {
  if (typeof value !== 'object' || value === null) return value
  if (depth >= MAX_DEPTH) return '[Truncated]'
  if (seen.has(value)) return '[Circular]'
  seen.add(value)

  const result = Array.isArray(value)
    ? value.map((item) => redactValue(item, depth + 1, seen))
    : redactObject(value, depth, seen)

  seen.delete(value)
  return result
}

function redactObject(value: object, depth: number, seen: WeakSet<object>): Record<string, unknown> {
  const output: Record<string, unknown> = {}
  for (const [key, child] of Object.entries(value)) {
    if (isDroppedKey(key)) continue
    output[key] = redactValue(child, depth + 1, seen)
  }
  return output
}
