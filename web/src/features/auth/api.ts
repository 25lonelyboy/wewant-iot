import type { components } from '@/shared/http'
import { getWebApiClient } from '@/shared/http'

export type CurrentAccount = components['schemas']['CurrentAccount']
export type SessionGrant = components['schemas']['SessionGrant']

const loginPath = '/api/v1/auth/login'
const refreshPath = '/api/v1/auth/refresh'
const logoutPath = '/api/v1/auth/logout'
const passwordChangesPath = '/api/v1/auth/password-changes'

export function loginRequest(username: string, password: string): Promise<SessionGrant> {
  return getWebApiClient().POST(loginPath, { body: { username, password } })
}

export function refreshSessionRequest(): Promise<SessionGrant> {
  return getWebApiClient().POST(refreshPath)
}

export async function logoutRequest(): Promise<void> {
  await getWebApiClient().POST(logoutPath)
}

export function changePasswordRequest(
  currentPassword: string,
  newPassword: string,
): Promise<SessionGrant> {
  return getWebApiClient().POST(passwordChangesPath, {
    body: { currentPassword, newPassword },
  })
}
