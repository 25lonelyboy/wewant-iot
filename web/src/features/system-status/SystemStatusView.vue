<script setup lang="ts">
import { useQuery } from '@tanstack/vue-query'
import { computed } from 'vue'

import { describeFailure, presentFailure } from '@/shared/failure'

import { readinessQueryOptions } from './api'

const { data, error, isPending, isError, isFetching, refetch } = useQuery(readinessQueryOptions())

const failure = computed(() => presentFailure(error.value))
const diagnostics = computed(() => describeFailure(error.value))
const hasDiagnostics = computed(
  () =>
    diagnostics.value.status !== undefined ||
    diagnostics.value.code !== undefined ||
    diagnostics.value.traceId !== undefined,
)
</script>

<template>
  <el-card class="system-status" data-testid="system-status">
    <template #header>系统状态</template>

    <el-skeleton v-if="isPending" :rows="2" animated data-testid="system-status-pending" />

    <el-result
      v-else-if="isError"
      icon="error"
      title="就绪检查未通过"
      data-testid="system-status-error"
    >
      <template #sub-title>
        <span data-testid="system-status-error-message">{{ failure.message }}</span>
      </template>
      <template #extra>
        <section
          v-if="hasDiagnostics"
          class="system-status-diagnostics"
          data-testid="system-status-diagnostics"
        >
          <el-descriptions title="诊断信息" :column="1" border>
            <el-descriptions-item v-if="diagnostics.status !== undefined" label="HTTP 状态">
              <code data-testid="system-status-error-status">{{ diagnostics.status }}</code>
            </el-descriptions-item>
            <el-descriptions-item v-if="diagnostics.code !== undefined" label="错误码">
              <code data-testid="system-status-error-code">{{ diagnostics.code }}</code>
            </el-descriptions-item>
            <el-descriptions-item v-if="diagnostics.traceId !== undefined" label="traceId">
              <code data-testid="system-status-error-trace-id">{{ diagnostics.traceId }}</code>
            </el-descriptions-item>
          </el-descriptions>
          <p class="system-status-diagnostics-hint">报障时请提供以上诊断信息。</p>
        </section>
        <el-button type="primary" :loading="isFetching" @click="refetch()">重新检查</el-button>
      </template>
    </el-result>

    <el-result v-else icon="success" title="后端已就绪" data-testid="system-status-ok">
      <template #extra>
        <el-descriptions :column="1" border>
          <el-descriptions-item label="就绪响应">
            <code>{{ data }}</code>
          </el-descriptions-item>
        </el-descriptions>
        <el-button :loading="isFetching" @click="refetch()">重新检查</el-button>
      </template>
    </el-result>
  </el-card>
</template>

<style scoped>
.system-status-diagnostics {
  display: flex;
  flex-direction: column;
  gap: 8px;
  margin-bottom: 12px;
}

.system-status-diagnostics-hint {
  margin: 0;
  color: var(--el-text-color-secondary);
  font-size: 13px;
}
</style>
