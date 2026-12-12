import type { App } from 'vue'

import { createLogger, serializeError } from '@/shared/logging'

const logger = createLogger('app.error-handler')

/** Vue 渲染错误与未处理的 Promise 拒绝进入唯一日志入口；应用卸载时摘除窗口监听。 */
export function installGlobalErrorHandling(app: App): void {
  app.config.errorHandler = (error, _instance, info) => {
    logger.error('app.error.unhandled', { error: serializeError(error), info })
  }

  const onUnhandledRejection = (event: PromiseRejectionEvent): void => {
    logger.error('app.error.unhandled-rejection', { error: serializeError(event.reason) })
  }

  window.addEventListener('unhandledrejection', onUnhandledRejection)
  app.onUnmount(() => window.removeEventListener('unhandledrejection', onUnhandledRejection))
}
