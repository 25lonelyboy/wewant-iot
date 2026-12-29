import { request } from '@playwright/test'
import type { APIRequestContext, APIResponse } from '@playwright/test'

import { requiredEnv } from './env'

/** 夹具工厂经公开 HTTP API 造数的基座；用例不内联裸请求逻辑。 */
export interface PublicApiClient {
  postJson(path: string, data: unknown, options?: { accessToken?: string }): Promise<APIResponse>
  dispose(): Promise<void>
}

export async function createPublicApiClient(
  baseURL = requiredEnv('WEWANT_E2E_BASE_URL'),
): Promise<PublicApiClient> {
  const origin = new URL(baseURL).origin
  const context: APIRequestContext = await request.newContext({
    baseURL,
    ignoreHTTPSErrors: true,
  })

  return {
    postJson(path, data, options = {}) {
      return context.post(path, {
        headers: {
          Origin: origin,
          ...(options.accessToken ? { Authorization: `Bearer ${options.accessToken}` } : {}),
        },
        data,
      })
    },
    dispose() {
      return context.dispose()
    },
  }
}
