import { getWebApiClient } from '@/shared/http'

const readinessPath = '/health/ready'

/** 后端真实就绪端点；返回纯文本状态（Healthy / Unhealthy）。 */
export function fetchReadiness(signal?: AbortSignal): Promise<string> {
  return getWebApiClient().GET(readinessPath, { signal })
}
