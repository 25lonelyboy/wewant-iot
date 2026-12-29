import fs from 'node:fs'

import { requiredEnv } from './env'

/** 全局 setup 完成引导管理员一次强制改密后的只读基线。 */
export interface AdminBaseline {
  username: string
  password: string
  accountId: string
}

export function readAdminBaseline(): AdminBaseline {
  const file = requiredEnv('WEWANT_E2E_BASELINE_FILE')
  return JSON.parse(fs.readFileSync(file, 'utf8')) as AdminBaseline
}
