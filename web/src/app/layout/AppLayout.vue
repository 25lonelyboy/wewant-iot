<script setup lang="ts">
import { computed, inject, ref } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'

import { useAuthStore } from '@/features/auth/auth-store'
import { collectNavigation } from '@/shared/navigation'

import { authSessionKey } from '../auth-session'

const auth = useAuthStore()
const authSession = inject(authSessionKey)
const route = useRoute()
const router = useRouter()
const navigation = computed(() => collectNavigation(router.getRoutes()))
const displayName = computed(() => auth.account?.displayName ?? auth.account?.username ?? '')
const loggingOut = ref(false)

async function handleLogout(): Promise<void> {
  if (!authSession || loggingOut.value) return
  loggingOut.value = true
  try {
    await authSession.logout()
  } finally {
    loggingOut.value = false
  }
}

function handleAccountCommand(command: string | number | object): void {
  if (command === 'change-password') {
    if (route.name === 'change-password') return
    void router.push({ name: 'change-password', query: { redirect: route.fullPath } })
    return
  }
  if (command === 'logout') void handleLogout()
}
</script>

<template>
  <el-container class="app-shell">
    <el-header class="app-header">
      <RouterLink class="app-brand" to="/">wewant-iot</RouterLink>
      <nav class="app-nav" aria-label="主导航">
        <RouterLink v-for="item in navigation" :key="item.path" :to="item.path">
          {{ item.label }}
        </RouterLink>
      </nav>
      <el-dropdown
        class="app-account-menu"
        trigger="click"
        :teleported="false"
        @command="handleAccountCommand"
      >
        <button class="app-account-trigger" type="button" data-testid="account-menu-trigger">
          <span data-testid="account-display-name">{{ displayName }}</span>
          <span aria-hidden="true">▾</span>
        </button>
        <template #dropdown>
          <el-dropdown-menu>
            <el-dropdown-item command="change-password" data-testid="change-password-menu-item">
              修改密码
            </el-dropdown-item>
            <el-dropdown-item command="logout" data-testid="logout-button" :disabled="loggingOut">
              退出登录
            </el-dropdown-item>
          </el-dropdown-menu>
        </template>
      </el-dropdown>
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

.app-account-menu {
  margin-left: auto;
}

.app-account-trigger {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 4px 8px;
  border: 1px solid var(--el-border-color);
  border-radius: 4px;
  background: transparent;
  color: inherit;
  cursor: pointer;
}
</style>
