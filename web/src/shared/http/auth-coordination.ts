/** 跨标签刷新串行化抽象；缺省直接执行任务。 */
export type RefreshSerializer = <T>(task: () => Promise<T>) => Promise<T>

export interface LogoutBroadcast {
  broadcast(): void
  subscribe(handler: () => void): () => void
  close(): void
}

const REFRESH_LOCK_NAME = 'wewant-iot.auth.refresh'
const LOGOUT_CHANNEL_NAME = 'wewant-iot.auth.logout'
const LOGOUT_MESSAGE = 'logout'

/** 以 Web Locks 串行跨标签刷新；环境不支持时直接执行。 */
export function createRefreshSerializer(): RefreshSerializer {
  return async (task) => {
    const locks = typeof navigator === 'undefined' ? undefined : navigator.locks
    if (!locks) return task()
    return locks.request(REFRESH_LOCK_NAME, () => task())
  }
}

/** 以 BroadcastChannel 广播跨标签登出；环境不支持时静默降级。 */
export function createLogoutBroadcast(): LogoutBroadcast {
  const channel = openChannel()
  return {
    broadcast() {
      try {
        channel?.postMessage({ type: LOGOUT_MESSAGE })
      } catch {
        // 跨标签通知是尽力而为，不影响当前标签的登出清理。
      }
    },
    subscribe(handler) {
      if (!channel) return () => undefined
      const listener = (event: MessageEvent): void => {
        if (isLogoutMessage(event.data)) handler()
      }
      channel.addEventListener('message', listener)
      return () => channel.removeEventListener('message', listener)
    },
    close() {
      try {
        channel?.close()
      } catch {
        // 关闭失败不阻塞应用卸载。
      }
    },
  }
}

function openChannel(): BroadcastChannel | undefined {
  if (typeof window === 'undefined' || typeof window.BroadcastChannel !== 'function') {
    return undefined
  }
  try {
    return new window.BroadcastChannel(LOGOUT_CHANNEL_NAME)
  } catch {
    return undefined
  }
}

function isLogoutMessage(data: unknown): boolean {
  return (
    typeof data === 'object' &&
    data !== null &&
    (data as { type?: unknown }).type === LOGOUT_MESSAGE
  )
}
