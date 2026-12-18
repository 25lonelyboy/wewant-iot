import { defineStore } from 'pinia'
import { ref } from 'vue'

import { createLogger, serializeError } from '@/shared/logging'

import { loginRequest, logoutRequest, refreshSessionRequest } from './api'
import type { CurrentAccount, SessionGrant } from './api'

const logger = createLogger('auth.session')

export const useAuthStore = defineStore('auth', () => {
  const accessToken = ref<string | null>(null)
  const account = ref<CurrentAccount | null>(null)

  let restoreAttempted = false
  let inflightRefresh: Promise<boolean> | null = null
  let sessionEpoch = 0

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
      const epoch = sessionEpoch
      const attempt = (async (): Promise<boolean> => {
        try {
          const grant = await refreshSessionRequest()
          if (epoch !== sessionEpoch) return accessToken.value !== null
          applyGrant(grant)
          return true
        } catch {
          if (epoch === sessionEpoch) clearSession()
          return false
        }
      })()
      inflightRefresh = attempt
      void attempt.then(() => {
        if (inflightRefresh === attempt) inflightRefresh = null
      })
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
    sessionEpoch += 1
    inflightRefresh = null
    applyGrant(grant)
    restoreAttempted = true
    return grant
  }

  async function logout(): Promise<void> {
    sessionEpoch += 1
    inflightRefresh = null
    clearSession()
    try {
      await logoutRequest()
    } catch (error) {
      logger.warn('auth.logout.failed', { error: serializeError(error) })
    }
  }

  return {
    accessToken,
    account,
    clearSession,
    renewSession,
    ensureSession,
    login,
    logout,
  }
})
