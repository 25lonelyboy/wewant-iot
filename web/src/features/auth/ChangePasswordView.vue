<script setup lang="ts">
import { ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'

import { describeFailure, presentFailure } from '@/shared/failure'
import { createLogger } from '@/shared/logging'

import { useAuthStore } from './auth-store'
import authFailureMessages from './failure-message'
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
const fieldErrors = ref<Record<string, string>>({})

function validateForm(): { message: string; field: string } | null {
  if (!currentPassword.value) return { message: '请输入当前密码', field: 'currentPassword' }
  if (!newPassword.value) return { message: '请输入新密码', field: 'newPassword' }
  if (!confirmPassword.value) return { message: '请再次输入新密码', field: 'confirmPassword' }
  if (newPassword.value !== confirmPassword.value) {
    return { message: '两次输入的新密码不一致', field: 'confirmPassword' }
  }
  const length = [...newPassword.value].length
  if (length < minPasswordLength) {
    return {
      message: authFailureMessages['platform.password-too-short'].message,
      field: 'newPassword',
    }
  }
  if (length > maxPasswordLength) {
    return {
      message: authFailureMessages['platform.password-too-long'].message,
      field: 'newPassword',
    }
  }
  if (newPassword.value === currentPassword.value) {
    return {
      message: authFailureMessages['platform.password-unchanged'].message,
      field: 'newPassword',
    }
  }
  return null
}

async function handleSubmit(): Promise<void> {
  if (submitting.value) return
  const validationError = validateForm()
  if (validationError) {
    errorMessage.value = validationError.message
    fieldErrors.value = { [validationError.field]: validationError.message }
    return
  }
  submitting.value = true
  errorMessage.value = ''
  fieldErrors.value = {}
  try {
    const grant = await auth.changePassword(currentPassword.value, newPassword.value)
    logger.info('auth.password-change.succeeded', { accountId: grant.account.id })
    await router.replace(resolveChangePasswordTarget(route.query.redirect))
  } catch (error) {
    logger.warn('auth.password-change.failed', { failure: describeFailure(error) })
    const failure = presentFailure(error)
    errorMessage.value = failure.message
    fieldErrors.value = failure.fieldMessages
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <section class="change-password" data-testid="change-password-page">
    <el-card class="change-password-card">
      <template #header>修改密码</template>
      <form class="change-password-form" novalidate @submit.prevent="handleSubmit">
        <div class="change-password-field">
          <label for="change-current-password">当前密码</label>
          <el-input
            id="change-current-password"
            v-model="currentPassword"
            name="currentPassword"
            :type="showPassword ? 'text' : 'password'"
            autocomplete="current-password"
            placeholder="当前密码"
          />
          <p
            v-if="fieldErrors.currentPassword"
            class="change-password-field-error"
            data-testid="change-password-field-error-currentPassword"
          >
            {{ fieldErrors.currentPassword }}
          </p>
        </div>
        <div class="change-password-field">
          <label for="change-new-password">新密码</label>
          <el-input
            id="change-new-password"
            v-model="newPassword"
            name="newPassword"
            :type="showPassword ? 'text' : 'password'"
            autocomplete="new-password"
            placeholder="新密码"
          />
          <p
            v-if="fieldErrors.newPassword"
            class="change-password-field-error"
            data-testid="change-password-field-error-newPassword"
          >
            {{ fieldErrors.newPassword }}
          </p>
        </div>
        <div class="change-password-field">
          <label for="change-confirm-password">确认新密码</label>
          <el-input
            id="change-confirm-password"
            v-model="confirmPassword"
            name="confirmPassword"
            :type="showPassword ? 'text' : 'password'"
            autocomplete="new-password"
            placeholder="再次输入新密码"
          />
          <p
            v-if="fieldErrors.confirmPassword"
            class="change-password-field-error"
            data-testid="change-password-field-error-confirmPassword"
          >
            {{ fieldErrors.confirmPassword }}
          </p>
        </div>
        <label class="change-password-show">
          <input v-model="showPassword" type="checkbox" />
          显示密码
        </label>
        <p class="change-password-policy" data-testid="change-password-policy">
          密码长度 {{ minPasswordLength }}–{{ maxPasswordLength }} 个字符；新密码不能与当前密码相同；不得使用常见弱密码，也不能包含登录名或产品名称。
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
          修改密码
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

.change-password-field-error {
  margin: 0;
  color: var(--el-color-danger);
  font-size: 13px;
}

.change-password-submit {
  align-self: flex-start;
}
</style>
