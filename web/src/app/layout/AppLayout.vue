<script setup lang="ts">
import { RouterLink } from 'vue-router'
</script>

<template>
  <el-container class="app-shell">
    <el-header class="app-header">
      <RouterLink class="app-brand" to="/">wewant-iot</RouterLink>
      <nav class="app-nav" aria-label="主导航">
        <RouterLink to="/">首页</RouterLink>
      </nav>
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
</style>
