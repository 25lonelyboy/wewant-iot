export interface TraceContext {
  readonly traceId: string
}

/** 出站请求头注入点；由 trace 适配层（如 OTEL propagator）提供，客户端不感知头格式。 */
export type TraceHeaderInjector = () => Record<string, string> | undefined

let current: TraceContext | undefined
let headerInjector: TraceHeaderInjector | undefined

/** 由 trace 适配层（如 OTEL propagator）在请求边界写入；未接入时为空。 */
export function setTraceContext(context: TraceContext | undefined): void {
  current = context
}

export function getTraceId(): string | undefined {
  return current?.traceId
}

/** 与 setTraceContext 由同一 trace 适配层维护；传空移除注入点。 */
export function setTraceHeaderInjector(injector: TraceHeaderInjector | undefined): void {
  headerInjector = injector
}

/** 仅存在 trace 上下文时询问注入点；无上下文、无注入点或无输出时返回 undefined。 */
export function getTraceHeaders(): Record<string, string> | undefined {
  if (!current || !headerInjector) return undefined
  return headerInjector()
}
