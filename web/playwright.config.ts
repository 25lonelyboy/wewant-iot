import path from 'node:path'

import { defineConfig, devices } from '@playwright/test'

function requiredEnv(name: string): string {
  const value = process.env[name]
  if (!value) {
    throw new Error(`${name} 未设置：请经 pnpm check:e2e 运行端到端测试。`)
  }
  return value
}

const artifactsDir = process.env.WEWANT_E2E_ARTIFACTS_DIR

export default defineConfig({
  testDir: './e2e',
  outputDir: artifactsDir ? path.join(artifactsDir, 'playwright') : 'node_modules/.tmp/e2e-artifacts',
  globalSetup: './e2e/global-setup.ts',
  retries: 0,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  reporter: [['list']],
  use: {
    baseURL: requiredEnv('WEWANT_E2E_BASE_URL'),
    // 只放宽本次临时自签证书的校验，协议与 Secure Cookie 语义保持真实。
    ignoreHTTPSErrors: true,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    video: 'off',
  },
  projects: [
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'] },
    },
  ],
})
