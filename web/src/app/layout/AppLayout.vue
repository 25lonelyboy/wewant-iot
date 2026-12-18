<script setup lang="ts">
import { computed, ref } from 'vue'
import { RouterLink } from 'vue-router'

import { useAuthStore } from '@/features/auth/auth-store'

import { logoutActiveSession } from '../auth-session'

const auth = useAuthStore()
const displayName = computed(() => auth.account?.displayName ?? auth.account?.username ?? '')
const loggingOut = ref(false)

async function handleLogout(): Promise<void> {
  if (loggingOut.value) return
  loggingOut.value = true
  try {
    await logoutActiveSession()
  } finally {
    loggingOut.value = false
  }
}
</script>

<template>
  <el-container class="app-shell">
    <el-header class="app-header">
      <RouterLink class="app-brand" to="/">wewant-iot</RouterLink>
      <nav class="app-nav" aria-label="主导航">
        <RouterLink to="/">首页</RouterLink>
      </nav>
      <span class="app-account" data-testid="account-display-name">{{ displayName }}</span>
      <el-button
        size="small"
        data-testid="logout-button"
        :loading="loggingOut"
        :disabled="loggingOut"
        @click="handleLogout"
      >
        退出登录
      </el-button>
    </el-header>
    <el-main>
      <slot />
    </el-main>
  </el-container>
</template>

<style scoped>
.app-shell {
  min-height: 100vh;
}

.app-header {
  display: flex;
  align-items: center;
  gap: 24px;
  border-bottom: 1px solid var(--el-border-color);
}

.app-brand {
  color: var(--el-text-color-primary);
  font-size: 18px;
  font-weight: 600;
  text-decoration: none;
}

.app-nav a {
  color: var(--el-text-color-regular);
  text-decoration: none;
}

.app-nav a.router-link-active {
  color: var(--el-color-primary);
}

.app-account {
  margin-left: auto;
}
</style>
