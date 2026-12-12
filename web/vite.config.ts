import { fileURLToPath, URL } from 'node:url'

import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

const devApiProxyTarget = process.env.WEB_DEV_API_PROXY_TARGET ?? 'http://localhost:5000'

// https://vite.dev/config/
export default defineConfig({
  plugins: [vue()],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    proxy: {
      '/api': devApiProxyTarget,
      '/health': devApiProxyTarget,
    },
  },
  build: {
    // 骨架期全量引入 Element Plus，包体预算后置；仅在超出该基线时报警。
    chunkSizeWarningLimit: 1200,
  },
})
