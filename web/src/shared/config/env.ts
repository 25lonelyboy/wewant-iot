const rawApiBaseUrl = import.meta.env.VITE_API_BASE_URL ?? ''

/** 部署源站或部署前缀；不含 API 版本段，版本由调用方传入的完整路径决定。 */
export const apiBaseUrl = rawApiBaseUrl.replace(/\/+$/, '')
