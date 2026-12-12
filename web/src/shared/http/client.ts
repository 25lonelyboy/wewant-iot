import { apiBaseUrl } from '@/shared/config/env'
import { getTraceHeaders } from '@/shared/logging/trace-context'

import { ApiProblemError, NetworkError, TimeoutError, UnexpectedResponseError } from './errors'
import type { ProblemDetails } from './errors'

const DEFAULT_TIMEOUT_MS = 10_000

export interface RequestOptions {
  signal?: AbortSignal
  timeoutMs?: number
}

async function get<T>(path: string, options: RequestOptions = {}): Promise<T> {
  return request<T>(path, options)
}

async function request<T>(path: string, options: RequestOptions): Promise<T> {
  const { signal, timeoutMs = DEFAULT_TIMEOUT_MS } = options
  const traceHeaders = getTraceHeaders()
  const controller = new AbortController()
  let timedOut = false

  const abortFromCaller = (): void => controller.abort()
  signal?.addEventListener('abort', abortFromCaller, { once: true })
  if (signal?.aborted) controller.abort()
  const timer = setTimeout(() => {
    timedOut = true
    controller.abort()
  }, timeoutMs)

  let response: Response
  try {
    response = await fetch(buildUrl(path), {
      method: 'GET',
      signal: controller.signal,
      ...(traceHeaders ? { headers: traceHeaders } : {}),
    })
  } catch (error) {
    if (timedOut) throw new TimeoutError()
    if (signal?.aborted) throw error
    throw new NetworkError(error)
  } finally {
    clearTimeout(timer)
    signal?.removeEventListener('abort', abortFromCaller)
  }

  if (!response.ok) {
    const problem = await readProblem(response)
    if (problem) throw new ApiProblemError(response.status, problem)
    throw new UnexpectedResponseError(response.status)
  }

  return (await readBody(response)) as T
}

function buildUrl(path: string): string {
  if (!apiBaseUrl) return path
  return `${apiBaseUrl}${path.startsWith('/') ? path : `/${path}`}`
}

async function readProblem(response: Response): Promise<ProblemDetails | null> {
  const contentType = response.headers.get('content-type') ?? ''
  if (!contentType.includes('json')) return null

  let body: unknown
  try {
    body = await response.json()
  } catch {
    return null
  }

  if (!isRecord(body) || typeof body.code !== 'string' || typeof body.traceId !== 'string') {
    return null
  }

  return body as unknown as ProblemDetails
}

async function readBody(response: Response): Promise<unknown> {
  const contentType = response.headers.get('content-type') ?? ''
  if (contentType.includes('json')) return response.json()

  const text = await response.text()
  return text === '' ? undefined : text
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null
}

export const http = { get }
