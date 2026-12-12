/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** 部署源站或部署前缀，不含 API 版本段；同源部署留空。 */
  readonly VITE_API_BASE_URL?: string
}

interface ImportMeta {
  readonly env: ImportMetaEnv
}
