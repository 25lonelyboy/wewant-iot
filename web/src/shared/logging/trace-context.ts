export interface TraceContext {
  readonly traceId: string
}

let current: TraceContext | undefined

/** 由 trace 适配层（如 OTEL propagator）在请求边界写入；未接入时为空。 */
export function setTraceContext(context: TraceContext | undefined): void {
  current = context
}

export function getTraceId(): string | undefined {
  return current?.traceId
}
