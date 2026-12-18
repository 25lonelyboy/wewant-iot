import { VueQueryPlugin } from '@tanstack/vue-query'
import ElementPlus from 'element-plus'
import zhCn from 'element-plus/es/locale/lang/zh-cn'
import { createPinia } from 'pinia'
import { createApp } from 'vue'
import type { Router } from 'vue-router'

import App from './App.vue'
import { installAuthSession } from './auth-session'
import { installGlobalErrorHandling } from './error-handling'
import { createAppQueryClient } from './query-client'
import { createAppRouter } from './router'

export function createAppShell(router: Router = createAppRouter()) {
  const app = createApp(App)
  const pinia = createPinia()
  const queryClient = createAppQueryClient()

  installGlobalErrorHandling(app)

  app.use(pinia)
  app.use(VueQueryPlugin, { queryClient })
  app.use(ElementPlus, { locale: zhCn })

  const authSession = installAuthSession({ pinia, queryClient, router })
  app.onUnmount(() => authSession.dispose())
  app.use(router)

  return { app, router }
}
