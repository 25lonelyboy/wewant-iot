import { VueQueryPlugin } from '@tanstack/vue-query'
import ElementPlus from 'element-plus'
import zhCn from 'element-plus/es/locale/lang/zh-cn'
import { createPinia } from 'pinia'
import { createApp } from 'vue'
import type { Router } from 'vue-router'

import { clearFailureMessages, setFailureMessages } from '@/shared/failure'
import {
  clearWebApiClient,
  createWebApiClient,
  setWebApiClient,
} from '@/shared/http'
import type { WebApiClientOptions } from '@/shared/http'

import App from './App.vue'
import { authSessionKey, installAuthSession } from './auth-session'
import { installGlobalErrorHandling } from './error-handling'
import { failureMessages } from './failure-messages'
import { createAppQueryClient } from './query-client'
import { createAppRouter } from './router'

export interface CreateAppShellOptions {
  router?: Router
  requestAdapter?: WebApiClientOptions
}

export function createAppShell(options: CreateAppShellOptions = {}) {
  const router = options.router ?? createAppRouter()
  const app = createApp(App)
  const pinia = createPinia()
  const queryClient = createAppQueryClient()
  const client = createWebApiClient(options.requestAdapter)

  setWebApiClient(client)
  setFailureMessages(failureMessages)
  installGlobalErrorHandling(app)

  app.use(pinia)
  app.use(VueQueryPlugin, { queryClient })
  app.use(ElementPlus, { locale: zhCn })

  const authSession = installAuthSession({ pinia, queryClient, router, client })
  app.provide(authSessionKey, authSession)
  app.onUnmount(() => {
    authSession.dispose()
    clearWebApiClient(client)
    clearFailureMessages(failureMessages)
  })
  app.use(router)

  return { app, router, client }
}
