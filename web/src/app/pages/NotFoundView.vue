<script setup lang="ts">
import { useRouter } from 'vue-router'

const router = useRouter()

function goHome(): void {
  void router.push({ name: 'home' })
}
</script>

<template>
  <el-result icon="warning" title="页面不存在" sub-title="请检查地址，或返回首页继续。">
    <template #extra>
      <el-button type="primary" @click="goHome">返回首页</el-button>
    </template>
  </el-result>
</template>
