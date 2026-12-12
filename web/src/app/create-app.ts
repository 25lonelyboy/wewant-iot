import { VueQueryPlugin } from '@tanstack/vue-query'
import ElementPlus from 'element-plus'
import zhCn from 'element-plus/es/locale/lang/zh-cn'
import { createPinia } from 'pinia'
import { createApp } from 'vue'
import type { Router } from 'vue-router'

import App from './App.vue'
import { installGlobalErrorHandling } from './error-handling'
import { createAppQueryClient } from './query-client'
import { createAppRouter } from './router'

export function createAppShell(router: Router = createAppRouter()) {
  const app = createApp(App)

  installGlobalErrorHandling(app)

  app.use(createPinia())
  app.use(VueQueryPlugin, { queryClient: createAppQueryClient() })
  app.use(ElementPlus, { locale: zhCn })
  app.use(router)

  return { app, router }
}
