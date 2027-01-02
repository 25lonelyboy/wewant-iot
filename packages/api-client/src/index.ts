/** 包公开面：客户端工厂、鉴权中间件工厂、四类错误与生成的契约类型；鉴权公开面与中间件顺序见 ./auth.ts。 */
export { createAuthMiddleware } from './auth'
export type {
  AccessTokenProvider,
  AuthCoordination,
  AuthLogoutHandler,
  AuthMiddlewareOptions,
  AuthRefreshHandler,
  RefreshSerializer,
} from './auth'
export { createApiClient } from './client'
export type { ApiClient, ApiClientOptions, ApiHeaderProvider, ApiMiddleware } from './client'
export { ApiProblemError, NetworkError, TimeoutError, UnexpectedResponseError } from './errors'
export type { ErrorCode, ProblemDetails } from './errors'
export type { components, operations, paths } from './schema'
