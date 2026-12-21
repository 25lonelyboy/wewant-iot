import type { components } from '@/shared/http'
import { getWebApiClient } from '@/shared/http'

export type CurrentAccount = components['schemas']['CurrentAccount']
export type SessionGrant = components['schemas']['SessionGrant']

export const authApiPaths = {
  login: '/api/v1/auth/login',
  refresh: '/api/v1/auth/refresh',
  logout: '/api/v1/auth/logout',
  passwordChanges: '/api/v1/auth/password-changes',
} as const

export function loginRequest(username: string, password: string): Promise<SessionGrant> {
  return getWebApiClient().POST(authApiPaths.login, { body: { username, password } })
}

export function refreshSessionRequest(): Promise<SessionGrant> {
  return getWebApiClient().POST(authApiPaths.refresh)
}

export async function logoutRequest(): Promise<void> {
  await getWebApiClient().POST(authApiPaths.logout)
}

export function changePasswordRequest(
  currentPassword: string,
  newPassword: string,
): Promise<SessionGrant> {
  return getWebApiClient().POST(authApiPaths.passwordChanges, {
    body: { currentPassword, newPassword },
  })
}
