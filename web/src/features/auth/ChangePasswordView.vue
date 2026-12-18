<script setup lang="ts">
import { ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'

import { problemCopy } from '@/shared/http'
import { createLogger } from '@/shared/logging'

import { authErrorCode, authErrorMessage } from './auth-error'
import { useAuthStore } from './auth-store'
import { resolveChangePasswordTarget } from './redirect'

const logger = createLogger('auth.password-change')
const minPasswordLength = 15
const maxPasswordLength = 128

const route = useRoute()
const router = useRouter()
const auth = useAuthStore()

const currentPassword = ref('')
const newPassword = ref('')
const confirmPassword = ref('')
const showPassword = ref(false)
const submitting = ref(false)
const errorMessage = ref('')

function validateForm(): string {
  if (!currentPassword.value) return '请输入当前登录密码'
  if (!newPassword.value) return '请输入新登录密码'
  if (!confirmPassword.value) return '请再次输入新登录密码'
  if (newPassword.value !== confirmPassword.value) return '两次输入的新登录密码不一致'
  const length = [...newPassword.value].length
  if (length < minPasswordLength) return problemCopy('platform.password-too-short')
  if (length > maxPasswordLength) return problemCopy('platform.password-too-long')
  if (newPassword.value === currentPassword.value) {
    return problemCopy('platform.password-unchanged')
  }
  return ''
}

async function handleSubmit(): Promise<void> {
  if (submitting.value) return
  const validationError = validateForm()
  if (validationError) {
    errorMessage.value = validationError
    return
  }
  submitting.value = true
  errorMessage.value = ''
  try {
    const grant = await auth.changePassword(currentPassword.value, newPassword.value)
    logger.info('auth.password-change.succeeded', { accountId: grant.account.id })
    await router.replace(resolveChangePasswordTarget(route.query.redirect))
  } catch (error) {
    logger.warn('auth.password-change.failed', { code: authErrorCode(error) })
    errorMessage.value = authErrorMessage(error)
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <section class="change-password" data-testid="change-password-page">
    <el-card class="change-password-card">
      <template #header>修改登录密码</template>
      <form class="change-password-form" novalidate @submit.prevent="handleSubmit">
        <div class="change-password-field">
          <label for="change-current-password">当前登录密码</label>
          <el-input
            id="change-current-password"
            v-model="currentPassword"
            name="currentPassword"
            :type="showPassword ? 'text' : 'password'"
            autocomplete="current-password"
            placeholder="当前登录密码"
          />
        </div>
        <div class="change-password-field">
          <label for="change-new-password">新登录密码</label>
          <el-input
            id="change-new-password"
            v-model="newPassword"
            name="newPassword"
            :type="showPassword ? 'text' : 'password'"
            autocomplete="new-password"
            placeholder="新登录密码"
          />
        </div>
        <div class="change-password-field">
          <label for="change-confirm-password">确认新登录密码</label>
          <el-input
            id="change-confirm-password"
            v-model="confirmPassword"
            name="confirmPassword"
            :type="showPassword ? 'text' : 'password'"
            autocomplete="new-password"
            placeholder="再次输入新登录密码"
          />
        </div>
        <label class="change-password-show">
          <input v-model="showPassword" type="checkbox" />
          显示登录密码
        </label>
        <p class="change-password-policy" data-testid="change-password-policy">
          登录密码长度 {{ minPasswordLength }}–{{ maxPasswordLength }} 个 Unicode 码点；新登录密码不能与当前登录密码相同；不得是常见弱登录密码或包含登录名、产品名。
        </p>
        <div
          v-if="errorMessage"
          class="change-password-error"
          data-testid="change-password-error"
          role="alert"
        >
          {{ errorMessage }}
        </div>
        <el-button
          class="change-password-submit"
          type="primary"
          native-type="submit"
          :loading="submitting"
          :disabled="submitting"
        >
          修改登录密码
        </el-button>
      </form>
    </el-card>
  </section>
</template>

<style scoped>
.change-password {
  display: flex;
  justify-content: center;
}

.change-password-card {
  width: 420px;
}

.change-password-form {
  display: flex;
  flex-direction: column;
  gap: 16px;
}

.change-password-field {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.change-password-show {
  display: flex;
  align-items: center;
  gap: 6px;
}

.change-password-policy {
  margin: 0;
  color: var(--el-text-color-secondary);
  font-size: 13px;
}

.change-password-error {
  color: var(--el-color-danger);
}

.change-password-submit {
  align-self: flex-start;
}
</style>
