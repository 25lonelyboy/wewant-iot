import createClient from 'openapi-fetch'
import type { MaybeOptionalInit, Middleware } from 'openapi-fetch'
import type {
  HttpMethod,
  MediaType,
  PathsWithMethod,
  Readable,
  RequiredKeysOf,
  SuccessResponse,
} from 'openapi-typescript-helpers'

import { ApiProblemError, NetworkError, TimeoutError, UnexpectedResponseError } from './errors'
import type { ProblemDetails } from './errors'
import type { paths } from './schema'

const DEFAULT_TIMEOUT_MS = 10_000

/** 与 openapi-fetch 的中间件同形；鉴权由 createAuthMiddleware 提供，离线队列与幂等只占槽位，不实现。 */
export type ApiMiddleware = Middleware

/** 每次请求前取一次，包不感知头的具体格式；调用方已显式设置的同名头优先。 */
export type ApiHeaderProvider = () => HeadersInit | undefined | Promise<HeadersInit | undefined>

export interface ApiClientOptions {
  baseUrl?: string
  fetch?: (input: Request) => Promise<Response>
  getHeaders?: ApiHeaderProvider
  /** 默认 10 秒；调用方可在单次请求上用 timeoutMs 覆盖。 */
  timeoutMs?: number
}

type PublicInit<Init> = Init extends undefined
  ? undefined
  : Omit<Init, 'parseAs' | 'fetch' | 'middleware'> & { timeoutMs?: number }

type InitParam<Init> = RequiredKeysOf<Init> extends never
  ? [(Init & { [key: string]: unknown })?]
  : [Init & { [key: string]: unknown }]

type OperationData<Op> = Op extends { responses: infer Responses }
  ? Responses extends Record<string | number, unknown>
    ? Readable<SuccessResponse<Responses, MediaType>>
    : never
  : never

type ApiMethod<M extends HttpMethod> = <
  P extends PathsWithMethod<paths, M>,
  Init extends MaybeOptionalInit<paths[P], M>,
>(
  path: P,
  ...init: InitParam<PublicInit<Init>>
) => Promise<OperationData<paths[P][M]>>

type ApiRequestMethod = <
  M extends HttpMethod,
  P extends PathsWithMethod<paths, M>,
  Init extends MaybeOptionalInit<paths[P], M>,
>(
  method: M,
  path: P,
  ...init: InitParam<PublicInit<Init>>
) => Promise<OperationData<paths[P][M]>>

/**
 * 抛错语义的调用门面：成功直出资源本身，文本响应原样返回，失败抛四类错误之一。
 * 中间件按注册顺序执行 onRequest：内置头注入最先，调用方中间件随后；鉴权中间件由
 * createAuthMiddleware 创建并经 use 注册在头注入之后，其 401 重试直接重发原请求，
 * 不再次经过中间件链。成功体由门面按 content-type 解析。
 */
export interface ApiClient {
  request: ApiRequestMethod
  GET: ApiMethod<'get'>
  PUT: ApiMethod<'put'>
  POST: ApiMethod<'post'>
  DELETE: ApiMethod<'delete'>
  OPTIONS: ApiMethod<'options'>
  HEAD: ApiMethod<'head'>
  PATCH: ApiMethod<'patch'>
  TRACE: ApiMethod<'trace'>
  /** 注册中间件；鉴权中间件与后续离线队列、幂等按调用顺序排在头注入之后。 */
  use: (...middleware: ApiMiddleware[]) => void
}

type RawResult = { data?: unknown; error?: unknown; response: Response }

/** 默认 10 秒超时；调用方取消原样抛出，超时、网络失败与后端问题响应互相区分。 */
export function createApiClient(options: ApiClientOptions = {}): ApiClient {
  const { baseUrl, fetch, getHeaders, timeoutMs = DEFAULT_TIMEOUT_MS } = options
  const raw = createClient<paths>({
    ...(baseUrl ? { baseUrl } : {}),
    ...(fetch ? { fetch } : {}),
  })
  raw.use(createHeaderMiddleware(getHeaders))

  const call = (method: HttpMethod, path: string, init?: Record<string, unknown>): Promise<unknown> => {
    const { timeoutMs: callTimeoutMs, signal, ...requestInit } = init ?? {}
    return execute(
      (composedSignal) =>
        raw.request(method as never, path as never, {
          ...requestInit,
          // 成功体交给门面解析，畸形 JSON 才能归类为契约失败而不是网络失败。
          parseAs: 'text',
          signal: composedSignal,
        } as never),
      {
        signal: signal as AbortSignal | undefined,
        timeoutMs: (callTimeoutMs as number | undefined) ?? timeoutMs,
      },
    )
  }

  const client = {
    request: (method: HttpMethod, path: string, init?: Record<string, unknown>) =>
      call(method, path, init),
    GET: (path: string, init?: Record<string, unknown>) => call('get', path, init),
    PUT: (path: string, init?: Record<string, unknown>) => call('put', path, init),
    POST: (path: string, init?: Record<string, unknown>) => call('post', path, init),
    DELETE: (path: string, init?: Record<string, unknown>) => call('delete', path, init),
    OPTIONS: (path: string, init?: Record<string, unknown>) => call('options', path, init),
    HEAD: (path: string, init?: Record<string, unknown>) => call('head', path, init),
    PATCH: (path: string, init?: Record<string, unknown>) => call('patch', path, init),
    TRACE: (path: string, init?: Record<string, unknown>) => call('trace', path, init),
    use: (...middleware: ApiMiddleware[]): void => {
      raw.use(...middleware)
    },
  }

  return client as unknown as ApiClient
}

async function execute<T>(
  invoke: (signal: AbortSignal) => Promise<RawResult>,
  options: { signal?: AbortSignal; timeoutMs: number },
): Promise<T> {
  const { signal, timeoutMs } = options
  if (signal?.aborted) throw abortReason(signal)

  const controller = new AbortController()
  let timedOut = false
  const forwardAbort = (): void => controller.abort(signal?.reason)
  signal?.addEventListener('abort', forwardAbort, { once: true })
  const timer = setTimeout(() => {
    timedOut = true
    controller.abort()
  }, timeoutMs)

  try {
    const { data, error, response } = await invoke(controller.signal)
    assertActive(signal, timedOut)
    if (!response.ok) {
      const problem = readProblem(response, error)
      throw problem
        ? new ApiProblemError(
            response.status,
            problem,
            parseRetryAfterSeconds(response.headers.get('retry-after')),
          )
        : new UnexpectedResponseError(response.status)
    }
    return parseSuccessBody(response, data) as T
  } catch (thrown) {
    if (isKnownApiError(thrown)) throw thrown
    assertActive(signal, timedOut)
    throw new NetworkError(thrown)
  } finally {
    clearTimeout(timer)
    signal?.removeEventListener('abort', forwardAbort)
  }
}

function assertActive(signal: AbortSignal | undefined, timedOut: boolean): void {
  if (signal?.aborted) throw abortReason(signal)
  if (timedOut) throw new TimeoutError()
}

function isKnownApiError(value: unknown): boolean {
  return (
    value instanceof ApiProblemError ||
    value instanceof NetworkError ||
    value instanceof TimeoutError ||
    value instanceof UnexpectedResponseError
  )
}

function abortReason(signal: AbortSignal): unknown {
  return (signal.reason as unknown) ?? new DOMException('This operation was aborted', 'AbortError')
}

function parseSuccessBody(response: Response, body: unknown): unknown {
  if (body === undefined || body === '') return undefined
  if (typeof body !== 'string') return body

  const contentType = response.headers.get('content-type') ?? ''
  if (!contentType.includes('json')) return body
  try {
    return JSON.parse(body) as unknown
  } catch {
    throw new UnexpectedResponseError(response.status)
  }
}

function readProblem(response: Response, error: unknown): ProblemDetails | null {
  const contentType = response.headers.get('content-type') ?? ''
  if (!contentType.includes('json') || !isRecord(error)) return null
  if (typeof error.code !== 'string' || typeof error.traceId !== 'string') return null
  return error as unknown as ProblemDetails
}

function parseRetryAfterSeconds(value: string | null): number | undefined {
  if (value === null) return undefined
  const trimmed = value.trim()
  if (!/^\d+$/.test(trimmed)) return undefined
  const seconds = Number(trimmed)
  return Number.isSafeInteger(seconds) ? seconds : undefined
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null
}

function createHeaderMiddleware(getHeaders: ApiHeaderProvider | undefined): Middleware {
  return {
    async onRequest({ request }) {
      if (!getHeaders) return
      const extra = await getHeaders()
      if (!extra) return

      const headers = new Headers(request.headers)
      let changed = false
      new Headers(extra).forEach((value, name) => {
        if (headers.has(name)) return
        headers.set(name, value)
        changed = true
      })
      return changed ? new Request(request, { headers }) : undefined
    },
  }
}
