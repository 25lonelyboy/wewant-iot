/** 跨标签登出广播抽象；环境不支持时静默降级。 */
export interface LogoutBroadcast {
  broadcast(): void
  subscribe(handler: () => void): () => void
  close(): void
}

/**
 * 跨标签会话协调：以 Web Locks 选主串行刷新、以 BroadcastChannel 同步会话授予与刷新失败，
 * 确保并发刷新只产生一次远端请求且各标签都拿到同一授予；环境不支持时退回本标签直接刷新。
 */
export interface SessionCoordinator<Grant> {
  ensureGrant(
    hasGrant: () => boolean,
    refresh: () => Promise<Grant>,
    applyGrant: (grant: Grant) => void,
  ): Promise<boolean>
  publishGrant(grant: Grant): void
  subscribeGrant(handler: (grant: Grant) => void): () => void
  close(): void
}

const REFRESH_LOCK_NAME = 'wewant-iot.auth.refresh'
const LOGOUT_CHANNEL_NAME = 'wewant-iot.auth.logout'
const SESSION_CHANNEL_NAME = 'wewant-iot.auth.session'
const LOGOUT_MESSAGE = 'logout'
const SESSION_GRANT_MESSAGE = 'session-grant'
const REFRESH_FAILED_MESSAGE = 'refresh-failed'
const REFRESH_WAIT_TIMEOUT_MS = 15_000

type RefreshOutcome = 'grant' | 'failed' | 'timeout'

interface OutcomeWaiter {
  finish(outcome: RefreshOutcome): void
}

/** 以 BroadcastChannel 广播跨标签登出；环境不支持时静默降级。 */
export function createLogoutBroadcast(): LogoutBroadcast {
  const channel = openChannel(LOGOUT_CHANNEL_NAME)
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

export function createSessionCoordinator<Grant>(): SessionCoordinator<Grant> {
  const channel = openChannel(SESSION_CHANNEL_NAME)
  const grantHandlers = new Set<(grant: Grant) => void>()
  const waiters = new Set<OutcomeWaiter>()

  const finishWaiters = (outcome: RefreshOutcome): void => {
    const pending = [...waiters]
    waiters.clear()
    for (const waiter of pending) waiter.finish(outcome)
  }

  channel?.addEventListener('message', (event: MessageEvent) => {
    const message = event.data as { type?: unknown; grant?: unknown }
    if (message?.type === SESSION_GRANT_MESSAGE) {
      const grant = message.grant as Grant
      for (const handler of grantHandlers) {
        try {
          handler(grant)
        } catch {
          // 单个订阅者失败不阻塞其他标签的授予接收。
        }
      }
      finishWaiters('grant')
    } else if (message?.type === REFRESH_FAILED_MESSAGE) {
      finishWaiters('failed')
    }
  })

  const publishGrant = (grant: Grant): void => {
    try {
      channel?.postMessage({ type: SESSION_GRANT_MESSAGE, grant })
    } catch {
      // 跨标签同步是尽力而为，不阻塞本标签会话恢复。
    }
  }

  const publishFailure = (): void => {
    try {
      channel?.postMessage({ type: REFRESH_FAILED_MESSAGE })
    } catch {
      // 跨标签通知是尽力而为。
    }
  }

  const createWaiter = (): { promise: Promise<RefreshOutcome>; cancel: () => void } => {
    let finish: (outcome: RefreshOutcome) => void = () => undefined
    const promise = new Promise<RefreshOutcome>((resolve) => {
      let finished = false
      const timer = setTimeout(() => finish('timeout'), REFRESH_WAIT_TIMEOUT_MS)
      const waiter: OutcomeWaiter = {
        finish: (outcome) => finish(outcome),
      }
      finish = (outcome) => {
        if (finished) return
        finished = true
        clearTimeout(timer)
        waiters.delete(waiter)
        resolve(outcome)
      }
      waiters.add(waiter)
    })
    return { promise, cancel: () => finish('timeout') }
  }

  const ensureGrant: SessionCoordinator<Grant>['ensureGrant'] = async (
    hasGrant,
    refresh,
    applyGrant,
  ) => {
    const waiter = createWaiter()
    try {
      if (hasGrant()) return true
      const locks = typeof navigator === 'undefined' ? undefined : navigator.locks
      if (!locks) {
        waiter.cancel()
        const grant = await refresh()
        applyGrant(grant)
        publishGrant(grant)
        return true
      }

      let acquired = false
      await locks.request(REFRESH_LOCK_NAME, { ifAvailable: true }, async (lock) => {
        if (!lock) return
        acquired = true
        waiter.cancel()
        if (hasGrant()) return
        try {
          const grant = await refresh()
          applyGrant(grant)
          publishGrant(grant)
        } catch (error) {
          publishFailure()
          throw error
        }
        // 广播先于释放锁发出，让其他标签在本标签释放前后都能收到授予。
        await new Promise<void>((resolve) => {
          setTimeout(resolve, 0)
        })
      })
      if (acquired) return true
      if (hasGrant()) return true
      const outcome = await waiter.promise
      return outcome === 'grant' && hasGrant()
    } finally {
      waiter.cancel()
    }
  }

  return {
    ensureGrant,
    publishGrant,
    subscribeGrant(handler) {
      grantHandlers.add(handler)
      return () => grantHandlers.delete(handler)
    },
    close() {
      grantHandlers.clear()
      finishWaiters('failed')
      try {
        channel?.close()
      } catch {
        // 关闭失败不阻塞应用卸载。
      }
    },
  }
}

function openChannel(name: string): BroadcastChannel | undefined {
  if (typeof window === 'undefined' || typeof window.BroadcastChannel !== 'function') {
    return undefined
  }
  try {
    return new window.BroadcastChannel(name)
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
