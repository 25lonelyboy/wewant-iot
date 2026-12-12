<script setup lang="ts">
import { useQuery } from '@tanstack/vue-query'
import { computed } from 'vue'

import { ApiProblemError, NetworkError, TimeoutError, UnexpectedResponseError } from '@/shared/http'

import { fetchReadiness } from './api'

const { data, error, isPending, isError, isFetching, refetch } = useQuery({
  queryKey: ['system-status', 'readiness'],
  queryFn: ({ signal }) => fetchReadiness(signal),
})

const problem = computed(() => (error.value instanceof ApiProblemError ? error.value : null))

const httpStatus = computed(() => {
  if (error.value instanceof ApiProblemError) return error.value.status
  if (error.value instanceof UnexpectedResponseError) return error.value.status
  return null
})

const failureKind = computed(() => {
  if (error.value instanceof TimeoutError) return '请求超时'
  if (error.value instanceof NetworkError) return '网络不可达'
  if (error.value instanceof ApiProblemError) return '后端返回问题响应'
  if (error.value instanceof UnexpectedResponseError) return '响应不符合契约'
  return '未知错误'
})
</script>

<template>
  <el-card class="system-status" data-testid="system-status">
    <template #header>系统状态</template>

    <el-skeleton v-if="isPending" :rows="2" animated data-testid="system-status-pending" />

    <el-result
      v-else-if="isError"
      icon="error"
      title="就绪检查未通过"
      :sub-title="failureKind"
      data-testid="system-status-error"
    >
      <template #extra>
        <el-descriptions v-if="httpStatus !== null" :column="1" border>
          <el-descriptions-item label="HTTP 状态">
            {{ httpStatus }}
          </el-descriptions-item>
          <el-descriptions-item v-if="problem" label="错误码">
            <code data-testid="system-status-error-code">{{ problem.code }}</code>
          </el-descriptions-item>
          <el-descriptions-item v-if="problem" label="traceId">
            <code data-testid="system-status-error-trace-id">{{ problem.traceId }}</code>
          </el-descriptions-item>
        </el-descriptions>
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
