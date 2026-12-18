# 前端 Agent 规约

本文件规定 Web 代码放在哪里、依赖方向、数据获取、实时与横切契约；结构选型见 [ADR-0022](../adr/0022-frontend-structure-and-contracts.md)，领域术语以 [GLOSSARY.md](../../GLOSSARY.md) 为准。

## 目录与组件组织

工作区成员与锁文件规则见 [toolchain.md](toolchain.md#依赖与锁文件)。

| 层 | 目录 | 放什么 |
|----|------|--------|
| 装配层 | `src/app` | 入口、路由组装、布局、插件注册、全局错误处理；跨功能编排 |
| 功能层 | `src/features/<能力>` | 页面、组件、API、状态与同目录测试 |
| 共享层 | `src/shared` | 横切契约（`http`、`time`、`config`、`realtime`、`logging`）与共享组件（`ui`、`domain`） |

- 依赖方向：装配层 → 功能层 → 共享层；功能之间零引用；共享层不引用功能层与装配层。
- 功能目录按业务能力命名，kebab-case，不复刻后端模块名；不预建空目录。
- 组件用 `<script setup lang="ts">`，组件名与文件名用 PascalCase 且至少两个词；页面以 `View` 结尾，装配层页面放 `src/app/pages/`，功能页面放功能目录根部；布局以 `Layout` 结尾。
- Element Plus 在装配层全量注册，中文语言包同处注册；图表、i18n 与设计令牌后置，界面文案直接写在模板，不建 i18n 层。

### 新组件放哪

1. 会取数、读 store、带业务动作，或目前只有一个功能使用：放该功能的 `components/`；页面私有件与视图同目录。
2. 不取数、不读 store、不含领域词，且至少两个功能要用：放 `src/shared/ui/`。
3. 不取数、只依赖共享层、含领域词，且至少两个功能要用：放 `src/shared/domain/`。
4. 负责路由、布局、插件或跨功能编排：放 `src/app/`。

默认留在功能内，拿不准时先留在功能内；`shared/ui` 与 `shared/domain` 在首次出现合格组件时创建。

### 共享组件晋级

- 通用组件准入：至少两个功能使用、不发起请求、不读状态、不含领域词。
- 领域展示件准入：至少两个功能使用、只依赖共享层、不取数。
- 上移走独立 PR，PR 说明两个消费者；上移是评审点，不在功能开发 PR 里顺手做。
- 第二个使用者出现前不复制到共享层；跨功能直接导入另一个功能的组件由边界规则拦截。

## 状态与数据获取

- 客户端态（筛选、布局偏好等）用 Pinia，放在使用它的功能；服务端态（缓存、轮询、加载与错误态）用 TanStack Query。Query 客户端在装配层注册，默认值集中在 `src/app/query-client.ts`。
- 当前态与历史查询分开：当前态用于看板与操作，按查询缓存加实时事件更新；历史查询必须带明确时间区间，不并入当前态缓存，实时事件也不替代历史查询。
- 请求只经 `src/shared/http` 共享装配模块；它用 `@wewant/api-client` 的生成客户端并注入环境源站与 trace 头。功能层只从装配模块导入客户端、错误类型与契约类型，不直接导入 `@wewant/api-client`。成功体直出资源本身，文本响应原样返回；失败映射为 `ApiProblemError`（HTTP 状态、稳定 `code`、`traceId`）、`NetworkError`、`TimeoutError` 或 `UnexpectedResponseError`。页面按 `code` 分支，不解析人类可读消息。
- 后端 API 路径（以 `/api` 或 `/health` 开头的完整路径）只写在功能自己的 API 层（当前为 `src/features/<能力>/api.ts`）；组件与其他层不得出现这类字面量，也不得直接 `fetch`。平台 `fetch` 只由装配模块转交给共享客户端，其他位置不得引用。源站配置 `VITE_API_BASE_URL` 只承载源站或部署前缀，不含 `/api/v1`；调用方传完整路径，业务接口的版本段由路径本身给出；源站为空时装配模块以当前源为 baseUrl，请求目标不变。开发态 `/api` 与 `/health` 的代理目标由 `WEB_DEV_API_PROXY_TARGET` 指定。
- 请求可传 `AbortSignal` 与超时；调用方主动取消原样抛出，超时映射为 `TimeoutError`，两者与网络失败、后端问题响应相互区分。默认超时、取消传递与错误分类只在共享客户端包内实现，Web 不再承载传输逻辑。
- traceparent 注入点与日志共用 `src/shared/logging/trace-context` 的上下文；装配模块把 `getTraceHeaders` 注入客户端，适配层（将来接 OTEL）同时维护上下文与头注入函数，调用点不感知头格式。骨架期注入点为空。
- 时间显示必须用 `src/shared/time` 的 `formatInstant`，工厂时区用 `asFactoryTimeZone` 校验后传入；时间工具之外禁止 `toLocale` 系列方法。工厂时区的运行时来源（后端配置端点）尚未落地，见 issue #55。

## 实时事件接入

- `src/shared/realtime/envelope.ts` 只定义 `RealtimeEnvelope` 与方向类型：版本、方向、类型、命令标识、事件标识、序号、时间戳、租户与工厂、载荷。功能不得自定义该形状；字段名遵循 ADR-0019 的 camelCase JSON 约定，序列化与序号语义在实时通道落地时对齐（issue #57）。
- 本期不建连接、不做重连、订阅与补发；实时通道落地时按 ADR-0015 由共享层统一出口，并与本信封对齐（issue #57）。弱网、代理或后台场景的轮询/推送降级随通道一并落地。
- **实时事件**是平台经 WebSocket 等通道推送的异步状态、**报警**、指标或命令状态（见术语表），不等于历史数据查询；页面仍以查询结果为基线，断线恢复后按快照或序号补发对齐（ADR-0015）。

## 契约与类型

- 请求/响应与错误类型来自 `packages/api-client` 由 `backend/openapi/v1.json` 生成的契约，不手写第二套 DTO；`ProblemDetails` 中 `code` 与 `traceId` 是稳定依赖，业务分支只依赖这两项。稳定错误码的中文文案集中在 `src/shared/http/problem-copy.ts` 的 `problemCopy(code)`，新增错误码与后端规约错误码表同步登记，页面与功能层不散落映射。
- 时刻用 UTC、毫秒精度、`Z` 结尾的 ISO 8601 字符串；显示经共享时间工具按工厂时区格式化。标识与时间口径见 ADR-0020。
- Web 与 UniApp 不共享 UI 组件，共享的是契约类型与生成客户端（ADR-0015、ADR-0024）；两端各自装配 `@wewant/api-client`，不复制传输与错误模型。
- 后端契约变更时，在同一个 PR 内更新功能 API 层、类型与回归用例；跨功能复用类型时上移到共享层，不在功能之间互相导入。

## 认证与会话

- 认证功能放 `src/features/auth`：认证 API 调用、Pinia 状态与登录、改密页面；access 令牌只存内存，不写入 `localStorage`、`sessionStorage`、URL 或日志。
- `src/shared/http` 注册一次鉴权中间件并经 `configureAuthSession` 绑定当前应用：令牌读取、刷新与登出回调由应用注入，刷新串行与登出广播由 `auth-coordination` 的 Web Locks 或 BroadcastChannel 承担。
- 会话恢复、路由守卫、强制改密重定向、401 刷新失败后的清理与登出清理集中在 `src/app/auth-session.ts`；`/login` 是独立于应用壳的唯一公开页，`/change-password` 要求已认证（含强制改密态），其余页面默认要求认证。
- 账号菜单提供修改登录密码与退出登录入口；错误码中文文案集中在 `src/shared/http/problem-copy.ts`，429 带 `Retry-After` 时展示等待秒数。
- 交互与令牌承载决定见 [ADR-0025](../adr/0025-authentication-and-sessions.md)。

## 日志与全局错误处理

- 唯一日志入口是 `src/shared/logging` 的 `createLogger(scope)`；事件名形如 `<area>.<action>.<result>`，属性结构化；存在 trace 上下文时自动附带 `traceId`。
- 开发态写控制台、生产态 no-op；接入 OTEL 时用 `setLogSink` 替换 sink，调用点不改。
- 脱敏只在 sink 层做：凭据、请求/响应头与请求/响应体键被丢弃，请求与响应体永不进日志；调用点不自行拼接"已脱敏"对象。
- `console` 全应用禁用，唯一豁免是 `src/shared/logging/sink.ts`。
- Vue 全局错误、未处理 Promise 拒绝与路由失败统一进入 logger；路由失败同时落到错误页。错误对象先 `serializeError` 再入属性，堆栈只用于诊断。

## 测试与红绿门槛

- 在最高可用接缝上测：路由级集成用真实路由与布局挂载应用，只桩全局 `fetch`，覆盖系统状态页成功与 ProblemDetails 失败；传输与错误映射由 `packages/api-client` 单测覆盖，Web 装配测试覆盖源站与 trace 注入；纯函数单测覆盖时间格式化与日志脱敏。
- 模块测试与被测代码同目录 `__tests__`；路由级集成测试在 `src/app/__tests__`。
- 必须有回归用例的行为：首页空态、404、路由错误页、系统状态页的成功/契约失败/非契约失败、未认证跳登录与回跳、会话恢复、401 单飞刷新与失败清理、强制改密拦截与回跳、账号菜单与登出清理、错误码与限流文案、令牌不落浏览器存储、装配的源站与 trace 注入、时间格式化、日志脱敏与 sink 行为。
- 静态约束用故意违规证明能变红（组件直连 `fetch`、功能层直接导入 `@wewant/api-client`、跨功能导入、`console`、无时区时间格式化），撤销后全绿；证明过程写进 PR，不作为提交的测试用例。
- 质量门 `pnpm check:web` 与 CI 作业名「前端门」的定义见 [toolchain.md](toolchain.md#钩子与-ci)；本文件只规定门槛内容。
- 浏览器端到端测试尚未引入，基础设施与纳入范围见 issue #124。

## 关联决定

- [ADR-0022：前端工程结构与横切契约](../adr/0022-frontend-structure-and-contracts.md)
- [ADR-0011：技术栈](../adr/0011-tech-stack.md)
- [ADR-0019：客户端 HTTP 契约与错误形状](../adr/0019-http-contract-and-error-shape.md)
- [ADR-0015：前端与实时通道](../adr/0015-frontend-and-realtime.md)
- [ADR-0007：时间与班次](../adr/0007-time-and-shift.md)
- [ADR-0020：标识与时间](../adr/0020-identity-and-time.md)
- [ADR-0024：契约生成与共享客户端归属](../adr/0024-contract-generation-and-client-ownership.md)
- [ADR-0025：认证与会话](../adr/0025-authentication-and-sessions.md)
