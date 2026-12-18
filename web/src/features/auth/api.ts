import { apiClient } from '@/shared/http'
import type { components } from '@/shared/http'

export type CurrentAccount = components['schemas']['CurrentAccount']
export type SessionGrant = components['schemas']['SessionGrant']

const loginPath = '/api/v1/auth/login'
const refreshPath = '/api/v1/auth/refresh'
const logoutPath = '/api/v1/auth/logout'
const mePath = '/api/v1/auth/me'

export function loginRequest(username: string, password: string): Promise<SessionGrant> {
  return apiClient.POST(loginPath, { body: { username, password } })
}

export function refreshSessionRequest(): Promise<SessionGrant> {
  return apiClient.POST(refreshPath)
}

export async function logoutRequest(): Promise<void> {
  await apiClient.POST(logoutPath)
}

export function fetchCurrentAccount(signal?: AbortSignal): Promise<CurrentAccount> {
  return apiClient.GET(mePath, { signal })
}
