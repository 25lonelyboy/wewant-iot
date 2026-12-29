import crypto from 'node:crypto'
import fs from 'node:fs'

import { request } from '@playwright/test'

import type { AdminBaseline } from './fixtures/baseline'
import { requiredEnv } from './fixtures/env'

interface SessionGrant {
  accessToken: string
  account: {
    id: string
    username: string
    passwordChangeRequired: boolean
  }
}

function generatePassword(username: string): string {
  for (;;) {
    const password = `E2e-${crypto.randomBytes(18).toString('base64url')}9a`
    const lowered = password.toLowerCase()
    if (!lowered.includes(username.toLowerCase()) && !lowered.includes('wewant')) {
      return password
    }
  }
}

/** 对引导管理员完成一次强制改密，把改密后的凭据写成只读基线交给所有用例。 */
export default async function globalSetup(): Promise<void> {
  const baseURL = requiredEnv('WEWANT_E2E_BASE_URL')
  const username = requiredEnv('WEWANT_E2E_BOOTSTRAP_USERNAME')
  const initialPassword = requiredEnv('WEWANT_E2E_BOOTSTRAP_PASSWORD')
  const baselineFile = requiredEnv('WEWANT_E2E_BASELINE_FILE')
  const origin = new URL(baseURL).origin
  const context = await request.newContext({ baseURL, ignoreHTTPSErrors: true })

  try {
    const loginResponse = await context.post('/api/v1/auth/login', {
      headers: { Origin: origin },
      data: { username, password: initialPassword },
    })
    if (!loginResponse.ok()) {
      throw new Error(
        `引导管理员登录失败（HTTP ${loginResponse.status()}）：${await loginResponse.text()}`,
      )
    }
    const login = (await loginResponse.json()) as SessionGrant
    if (!login.account.passwordChangeRequired) {
      throw new Error('引导管理员未处于强制改密状态：空库首次启动应要求修改初始密码。')
    }

    const newPassword = generatePassword(username)
    const changeResponse = await context.post('/api/v1/auth/password-changes', {
      headers: { Origin: origin, Authorization: `Bearer ${login.accessToken}` },
      data: { currentPassword: initialPassword, newPassword },
    })
    if (!changeResponse.ok()) {
      throw new Error(
        `引导管理员强制改密失败（HTTP ${changeResponse.status()}）：${await changeResponse.text()}`,
      )
    }
    const grant = (await changeResponse.json()) as SessionGrant
    if (grant.account.passwordChangeRequired) {
      throw new Error('引导管理员改密后仍要求修改密码。')
    }

    const baseline: AdminBaseline = {
      username,
      password: newPassword,
      accountId: grant.account.id,
    }
    fs.writeFileSync(baselineFile, `${JSON.stringify(baseline, null, 2)}\n`, { mode: 0o600 })
    fs.chmodSync(baselineFile, 0o600)
  } finally {
    await context.dispose()
  }
}
