/** 部署源站或部署前缀；不含 API 版本段，版本由调用方传入的完整路径决定。按调用读取，环境替换后无需重置模块。 */
export function getApiBaseUrl(): string {
  return (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '')
}
