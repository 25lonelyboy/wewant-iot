import { defineStore } from 'pinia'
import { computed, ref } from 'vue'

import { createLogger, serializeError } from '@/shared/logging'

import { loginRequest, logoutRequest, refreshSessionRequest } from './api'
import type { CurrentAccount, SessionGrant } from './api'

const logger = createLogger('auth.session')

export const useAuthStore = defineStore('auth', () => {
  const accessToken = ref<string | null>(null)
  const account = ref<CurrentAccount | null>(null)
  const authenticated = computed(() => accessToken.value !== null && account.value !== null)

  let restoreAttempted = false
  let inflightRefresh: Promise<boolean> | null = null

  function applyGrant(grant: SessionGrant): void {
    accessToken.value = grant.accessToken
    account.value = grant.account
  }

  function clearSession(): void {
    accessToken.value = null
    account.value = null
  }

  function renewSession(): Promise<boolean> {
    if (!inflightRefresh) {
      inflightRefresh = (async () => {
        try {
          applyGrant(await refreshSessionRequest())
          return true
        } catch {
          clearSession()
          return false
        } finally {
          inflightRefresh = null
        }
      })()
    }
    return inflightRefresh
  }

  function ensureSession(): Promise<boolean> {
    if (accessToken.value) return Promise.resolve(true)
    if (inflightRefresh) return inflightRefresh
    if (restoreAttempted) return Promise.resolve(false)
    restoreAttempted = true
    return renewSession()
  }

  async function login(username: string, password: string): Promise<SessionGrant> {
    const grant = await loginRequest(username, password)
    applyGrant(grant)
    restoreAttempted = true
    return grant
  }

  async function logout(): Promise<void> {
    try {
      await logoutRequest()
    } catch (error) {
      logger.warn('auth.logout.failed', { error: serializeError(error) })
    } finally {
      clearSession()
    }
  }

  return {
    accessToken,
    account,
    authenticated,
    applyGrant,
    clearSession,
    renewSession,
    ensureSession,
    login,
    logout,
  }
})
