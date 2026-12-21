import { queryOptions } from '@tanstack/vue-query'

import { getWebApiClient } from '@/shared/http'

export function readinessQueryKey() {
  return ['system-status', 'readiness'] as const
}

/** 后端真实就绪端点；返回纯文本状态（Healthy / Unhealthy）。 */
export function fetchReadiness(signal?: AbortSignal): Promise<string> {
  return getWebApiClient().GET('/health/ready', { signal })
}

export function readinessQueryOptions() {
  return queryOptions({
    queryKey: readinessQueryKey(),
    queryFn: ({ signal }) => fetchReadiness(signal),
  })
}
