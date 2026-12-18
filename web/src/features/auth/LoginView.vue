<script setup lang="ts">
import { ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'

import { ApiProblemError } from '@/shared/http'
import { createLogger } from '@/shared/logging'

import { useAuthStore } from './auth-store'
import { loginErrorMessage } from './login-error'
import { safeRedirect } from './redirect'

const logger = createLogger('auth.login')

const route = useRoute()
const router = useRouter()
const auth = useAuthStore()

const username = ref('')
const password = ref('')
const showPassword = ref(false)
const submitting = ref(false)
const errorMessage = ref('')

async function handleSubmit(): Promise<void> {
  if (submitting.value) return
  submitting.value = true
  errorMessage.value = ''
  try {
    const grant = await auth.login(username.value, password.value)
    logger.info('auth.login.succeeded', { accountId: grant.account.id })
    const target = safeRedirect(route.query.redirect)
    await router.replace(target ?? { name: 'home' })
  } catch (error) {
    logger.warn('auth.login.failed', {
      code: error instanceof ApiProblemError ? error.code : error instanceof Error ? error.name : 'unknown',
    })
    errorMessage.value = loginErrorMessage(error)
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <main class="login-page" data-testid="login-page">
    <el-card class="login-card">
      <template #header>登录</template>
      <form class="login-form" novalidate @submit.prevent="handleSubmit">
        <div class="login-field">
          <label for="login-username">登录名</label>
          <el-input
            id="login-username"
            v-model="username"
            name="username"
            autocomplete="username"
            placeholder="登录名"
          />
        </div>
        <div class="login-field">
          <label for="login-password">口令</label>
          <el-input
            id="login-password"
            v-model="password"
            name="password"
            :type="showPassword ? 'text' : 'password'"
            autocomplete="current-password"
            placeholder="口令"
          />
        </div>
        <label class="login-show-password">
          <input v-model="showPassword" type="checkbox" />
          显示口令
        </label>
        <div v-if="errorMessage" class="login-error" data-testid="login-error" role="alert">
          {{ errorMessage }}
        </div>
        <el-button
          class="login-submit"
          type="primary"
          native-type="submit"
          :loading="submitting"
          :disabled="submitting"
        >
          登录
        </el-button>
      </form>
    </el-card>
  </main>
</template>

<style scoped>
.login-page {
  display: flex;
  align-items: center;
  justify-content: center;
  min-height: 100vh;
}

.login-card {
  width: 380px;
}

.login-form {
  display: flex;
  flex-direction: column;
  gap: 16px;
}

.login-field {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.login-show-password {
  display: flex;
  align-items: center;
  gap: 6px;
}

.login-error {
  color: var(--el-color-danger);
}

.login-submit {
  align-self: flex-start;
}
</style>
