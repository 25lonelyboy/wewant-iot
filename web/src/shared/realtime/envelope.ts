/**
 * 实时消息统一信封（ADR-0015）。本期只冻结字段形状；
 * 连接、重连、订阅与补发逻辑由后续切片落地。
 */
export type RealtimeDirection = 'server-to-client' | 'client-to-server'

export interface RealtimeEnvelope<TPayload = unknown> {
  version: number
  direction: RealtimeDirection
  type: string
  commandId?: string
  eventId?: string
  sequence: number
  /** UTC 瞬时时刻，毫秒精度、以 Z 结尾（ADR-0019）。 */
  timestamp: string
  tenantId: string
  factoryId: string
  payload: TPayload
}
