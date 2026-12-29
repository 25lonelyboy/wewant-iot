import { defineStore } from 'pinia'
import { computed, ref } from 'vue'

import { createSessionCoordinator } from '@/shared/http'
import { createLogger, serializeError } from '@/shared/logging'

import { changePasswordRequest, loginRequest, logoutRequest, refreshSessionRequest } from './api'
import type { CurrentAccount, SessionGrant } from './api'

const logger = createLogger('auth.session')

export const useAuthStore = defineStore('auth', () => {
  const accessToken = ref<string | null>(null)
  const account = ref<CurrentAccount | null>(null)
  const passwordChangeRequired = computed(() => account.value?.passwordChangeRequired === true)

  const coordinator = createSessionCoordinator<SessionGrant>()
  const unsubscribeGrant = coordinator.subscribeGrant((grant) => {
    adoptGrant(grant)
  })

  let restoreAttempted = false
  let inflightRefresh: Promise<boolean> | null = null
  let sessionEpoch = 0
  let grantVersion = 0

  function applyGrant(grant: SessionGrant): void {
    accessToken.value = grant.accessToken
    account.value = grant.account
  }

  function adoptGrant(grant: SessionGrant): void {
    grantVersion += 1
    sessionEpoch += 1
    inflightRefresh = null
    applyGrant(grant)
    restoreAttempted = true
  }

  function clearSession(): void {
    accessToken.value = null
    account.value = null
  }

  function renewSession(): Promise<boolean> {
    if (!inflightRefresh) {
      const epoch = sessionEpoch
      const version = grantVersion
      const attempt = (async (): Promise<boolean> => {
        try {
          const restored = await coordinator.ensureGrant(
            () => accessToken.value !== null && account.value !== null && grantVersion !== version,
            () => refreshSessionRequest(),
            (grant) => adoptGrant(grant),
          )
          if (!restored) {
            if (epoch === sessionEpoch) clearSession()
            return false
          }
          return accessToken.value !== null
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
    adoptGrant(grant)
    coordinator.publishGrant(grant)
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

  async function changePassword(
    currentPassword: string,
    newPassword: string,
  ): Promise<SessionGrant> {
    const grant = await changePasswordRequest(currentPassword, newPassword)
    adoptGrant(grant)
    coordinator.publishGrant(grant)
    return grant
  }

  function dispose(): void {
    unsubscribeGrant()
    coordinator.close()
  }

  return {
    accessToken,
    account,
    passwordChangeRequired,
    clearSession,
    renewSession,
    ensureSession,
    login,
    logout,
    changePassword,
    dispose,
  }
})
