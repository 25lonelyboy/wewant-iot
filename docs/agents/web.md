# 前端 Agent 规约

本文件规定 Web 代码放在哪里、依赖方向、数据获取、实时与横切契约；结构选型见 [ADR-0022](../adr/0022-frontend-structure-and-contracts.md)，领域术语以 [GLOSSARY.md](../../GLOSSARY.md) 为准。

## 目录与组件组织

工作区成员与锁文件规则见 [toolchain.md](toolchain.md#依赖与锁文件)。

| 层 | 目录 | 放什么 |
|----|------|--------|
| 装配层 | `src/app` | 入口、路由组装、布局、插件注册、全局错误处理、测试挂载入口（`testing`）；跨功能编排 |
| 功能层 | `src/features/<能力>` | 页面、组件、API、状态与同目录测试 |
| 共享层 | `src/shared` | 横切契约（`http`、`failure`、`time`、`config`、`realtime`、`logging`、`navigation`）、测试支持（`testing`）与共享组件（`ui`、`domain`） |

- 依赖方向：装配层 → 功能层 → 共享层；功能之间零引用；共享层不引用功能层与装配层。
- 功能目录按业务能力命名，kebab-case，不复刻后端模块名；不预建空目录。
- 组件用 `<script setup lang="ts">`，组件名与文件名用 PascalCase 且至少两个词；页面以 `View` 结尾，装配层页面放 `src/app/pages/`，功能页面放功能目录根部；布局以 `Layout` 结尾。
- Element Plus 在装配层全量注册，中文语言包同处注册；图表、i18n 与设计令牌后置，界面文案直接写在模板，不建 i18n 层。
- 界面文案面向最终用户，用直白、可操作的日常中文：用户提示文案不出现码点、尝试次数、错误码或协议术语等内部机制表述；诊断区可显示错误码、HTTP 状态与 `traceId` 等诊断标识；精确原因留在错误码与文档，领域词以 `GLOSSARY.md` 为准。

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

## 路由与导航

- 每个功能在目录根部以 `routes.ts` 默认导出经 `defineFeatureRoutes([...])` 约束的路由清单；路由记录是路由、导航与访问要求的唯一事实源。`RouteMeta` 定义 `public`、`standalone` 与 `nav: { label, order }`：默认需要登录，`public: true` 允许未登录访问，`standalone: true` 使用脱离布局的独立视图；不预留权限码或数据范围字段。
- 装配层 `src/app/router` 以 `import.meta.glob('../../features/*/routes.ts', { eager: true, import: 'default' })` 自动发现并聚合功能清单，聚合路由位于通配 404 之前；开发与测试期经 `src/shared/navigation` 的 `validateRouteManifests` 校验清单形状（数组、路径以 `/` 开头、非空 `name`、组件为 `() => import(...)` 懒加载函数、`meta` 字段类型）以及聚合范围内 `name` 与 `path` 不重复（装配层自有路由作为保留项一并参与），失败信息包含来源与冲突值。`createAppRouter` 的 `featureManifests` 选项只供测试注入覆盖自动发现，默认使用编译期 glob 结果。
- 页面一律按路由懒加载：功能页面与装配层页面都动态导入，路由清单不接受静态组件对象。应用自有路由留在装配层：首页 `/`（`meta.nav` 标签「首页」、`order: 0`）、`/route-error` 与最后的通配 404；`/login` 公开独立布局且不进导航，`/change-password` 需登录且使用布局、不进导航，`/system-status` 需登录且不进导航。
- 主导航由 `collectNavigation(router.getRoutes())` 从同一份路由记录派生：只取带 `meta.nav` 的路由，按 `order` 升序稳定排序输出 `{ label, order, path }`；`AppLayout` 据结果渲染 `RouterLink`，不手写导航表；`App.vue` 按 `route.meta.standalone` 选择独立视图或布局。
- 登录、会话恢复、未认证跳登录与回跳、强制改密拦截与登出清理的守卫集中在 `src/app/auth-session.ts`，只读同一份类型化 `meta`；`router.onError` 记录结构化日志并落到 `/route-error`。

## 状态与数据获取

- 客户端态（筛选、布局偏好等）用 Pinia，放在使用它的功能；服务端态（缓存、轮询、加载与错误态）用 TanStack Query。Query 客户端在装配层注册，默认值集中在 `src/app/query-client.ts`。
- 当前态与历史查询分开：当前态用于看板与操作，按查询缓存加实时事件更新；历史查询必须带明确时间区间，不并入当前态缓存，实时事件也不替代历史查询。
- 请求只经 `src/shared/http` 共享装配模块；它提供客户端工厂（可注入源站、请求适配器与头注入器）并维护当前应用实例，功能层在请求时经 `getWebApiClient()` 取当前实例，只从共享模块导入错误类型与契约类型，不直接导入 `@wewant/api-client`。客户端由应用壳创建并持有，入口只创建默认实例，壳卸载时清理当前实例；共享模块无导入期单例。成功体直出资源本身，文本响应原样返回；失败映射为 `ApiProblemError`（HTTP 状态、稳定 `code`、`traceId`）、`NetworkError`、`TimeoutError` 或 `UnexpectedResponseError`。页面经 `src/shared/failure` 呈现失败，不解析人类可读消息。
- 后端 API 路径（以 `/api` 或 `/health` 开头的完整路径）只写在功能自己的数据访问 module（`src/features/<能力>/api/`，入口 `api/index.ts`，可按资源拆多个文件）；组件、状态层与其他层不得出现这类字面量，也不得直接 `fetch`。ESLint 的生产代码路径字面量豁免只覆盖 `src/features/*/api/**/*.ts`，功能其他位置继续被拦；测试文件 `src/**/__tests__/**/*.ts` 按既有静态约束豁免关闭 `no-restricted-syntax`，因此测试可出现路径字面量。平台 `fetch` 只由装配模块转交给共享客户端，其他位置不得引用。源站配置 `VITE_API_BASE_URL` 只承载源站或部署前缀，不含 `/api/v1`；调用方传完整路径，业务接口的版本段由路径本身给出；源站配置按调用读取，源站为空时客户端工厂以当前源为 baseUrl，请求目标不变。开发态 `/api` 与 `/health` 的代理目标由 `WEB_DEV_API_PROXY_TARGET` 指定。
- 数据访问 module 的衔接规则：queryKey 工厂按 `['<feature>', '<resource>', ...params]` 分层并导出，由查询 options 与失效、刷新复用；查询 options 工厂用 `@tanstack/vue-query` 的 `queryOptions` 构造为纯函数，不读 store、路由或全局状态，构造时不发请求；命令函数返回 Promise，只抛共享客户端的四类类型化错误，不产文案、不弹提示，展示与后续副作用留给调用方；mutation 的失效规则写在 module 内，导出失效规则、失效函数或供复用的 key 工厂，提示与展示仍归调用方。
- 视图与状态层不写 API 路径字面量与 queryKey 数组，只经功能数据访问 module 或 store 取数。系统状态功能导出 `readinessQueryKey()`（`['system-status', 'readiness']`）与 `readinessQueryOptions()`，视图以 `useQuery(readinessQueryOptions())` 消费；认证功能的 `api/` 导出 `CurrentAccount`、`SessionGrant` 契约类型别名与 `loginRequest`、`refreshSessionRequest`、`logoutRequest`、`changePasswordRequest` 命令，`auth-store` 经 `./api` 调用，视图不经手路径。
- 系统状态页（`/system-status`）定位为受登录保护的运维诊断页：失败时用户提示经 `src/shared/failure` 的 `presentFailure` 呈现，协议术语不出现在提示文案；HTTP 状态、错误码与 `traceId` 在独立「诊断信息」区展示并说明用于报障，不复用为提示文案；成功态保留语义化提示与就绪响应诊断信息。
- 请求可传 `AbortSignal` 与超时；调用方主动取消原样抛出，超时映射为 `TimeoutError`，两者与网络失败、后端问题响应相互区分。默认超时、取消传递与错误分类只在共享客户端包内实现，Web 不再承载传输逻辑。
- traceparent 注入点与日志共用 `src/shared/logging/trace-context` 的上下文；客户端工厂默认把 `getTraceHeaders` 注入客户端，适配层（将来接 OTEL）同时维护上下文与头注入函数，调用点不感知头格式。骨架期注入点为空。
- 时间显示必须用 `src/shared/time` 的 `formatInstant`，工厂时区用 `asFactoryTimeZone` 校验后传入；时间工具之外禁止 `toLocale` 系列方法。工厂时区的运行时来源（后端配置端点）尚未落地，见 issue #55。

## 实时事件接入

- `src/shared/realtime/envelope.ts` 只定义 `RealtimeEnvelope` 与方向类型：版本、方向、类型、命令标识、事件标识、序号、时间戳、租户与工厂、载荷。功能不得自定义该形状；字段名遵循 ADR-0019 的 camelCase JSON 约定，序列化与序号语义在实时通道落地时对齐（issue #57）。
- 本期不建连接、不做重连、订阅与补发；实时通道落地时按 ADR-0015 由共享层统一出口，并与本信封对齐（issue #57）。弱网、代理或后台场景的轮询/推送降级随通道一并落地。
- **实时事件**是平台经 WebSocket 等通道推送的异步状态、**报警**、指标或命令状态（见术语表），不等于历史数据查询；页面仍以查询结果为基线，断线恢复后按快照或序号补发对齐（ADR-0015）。

## 契约与类型

- 请求/响应与错误类型来自 `packages/api-client` 由 `backend/openapi/v1.json` 生成的契约，不手写第二套 DTO；`ProblemDetails` 中 `code` 与 `traceId` 是稳定依赖，业务分支只依赖这两项。
- 共享层 `src/shared/failure` 是纯数据失败呈现 module：不依赖 Vue、Element Plus、功能层与装配层，不承载弹窗、toast、tooltip 等 UI 控件，展示渠道归页面或共享 UI，非错误类提示不属该 module。公开面为 `FailureMessage`（`message` 与可选的 `{seconds}` 等待时间模板 `retryAfterMessage`）、`presentFailure(error)` 返回只含用户文案与字段错误（不含错误码、HTTP 状态与 `traceId`）的结果、`describeFailure(error)` 返回诊断描述（类别、状态、错误码、`traceId`，只进日志与诊断区，不进 i18n）；文案表类型 `FailureMessages` 为 `Record<ErrorCode, FailureMessage>`，`ErrorCode` 取自生成契约联合类型。
- 失败呈现覆盖已知码 Problem、未知码 Problem（运行时兜底）、网络不可达、请求超时、响应不符合契约与其他未知错误；字段错误由 `ProblemDetails.errors` 的字段键生成，文案取该码的用户文案，`platform.validation-failed` 只落通用文案与字段标记、不展示后端英文消息；限流码有 `Retry-After` 秒数时按时间模板生成文案，缺秒数回落静态文案，文案不出现尝试次数或协议头名。
- 文案表按归属拆分：共享层持有平台通用码文案（与框架平台码声明对应），功能层各自以 `failure-message.ts` 默认导出本域码文案（`satisfies Partial<Record<ErrorCode, FailureMessage>>`，多余或未知键编译失败）；装配层 `src/app/failure-messages.ts` 以 `import.meta.glob` 自动发现并合并为全量 `Record<ErrorCode, FailureMessage>`，编译期双向对账缺失或多出码，测试断言表间键不重复。文案表沿用当前应用实例模式安装、按实例身份清理、未安装取用抛错；应用壳安装聚合表并卸载清理，最小壳挂载可注入文案表，缺省安装共享平台表。
- i18n 接缝：失败呈现只解析文案、不持有语言，不建 i18n 层与占位字段；未来接入 i18n 时以每语种穷尽文案表与参数化模板替换文案来源层，诊断描述不进 i18n。
- 时刻用 UTC、毫秒精度、`Z` 结尾的 ISO 8601 字符串；显示经共享时间工具按工厂时区格式化。标识与时间口径见 ADR-0020。
- Web 与 UniApp 不共享 UI 组件，共享的是契约类型与生成客户端（ADR-0015、ADR-0024）；两端各自装配 `@wewant/api-client`，不复制传输与错误模型。
- 后端契约变更时，在同一个 PR 内更新功能数据访问 module、类型与回归用例；跨功能复用类型时上移到共享层，不在功能之间互相导入。

## 认证与会话

- 认证功能放 `src/features/auth`：认证 API 调用、Pinia 状态与登录、改密页面。
- 应用壳为本壳客户端注册鉴权中间件并绑定本壳的认证 store：令牌读取、刷新与登出回调由壳注入，刷新串行、跨标签会话授予同步与登出广播由 `auth-coordination` 的 Web Locks 与 BroadcastChannel 承担；共享模块不持有会话绑定。
- 会话恢复、路由守卫、强制改密重定向、401 刷新失败后的清理与登出清理集中在 `src/app/auth-session.ts`；会话对象经 `authSessionKey` 提供给布局，布局经 `inject` 调用退出登录；账号菜单提供修改密码与退出登录入口；登录与改密页面经 `src/shared/failure` 呈现失败与输出日志诊断描述，认证场景码文案在 `src/features/auth/failure-message.ts`。
- 路由、令牌承载与交互决定见 [ADR-0025](../adr/0025-authentication-and-sessions.md)。

## 日志与全局错误处理

- 唯一日志入口是 `src/shared/logging` 的 `createLogger(scope)`；事件名形如 `<area>.<action>.<result>`，属性结构化；存在 trace 上下文时自动附带 `traceId`。
- 开发态写控制台、生产态 no-op；接入 OTEL 时用 `setLogSink` 替换 sink，调用点不改。
- 脱敏只在 sink 层做：凭据、请求/响应头与请求/响应体键被丢弃，请求与响应体永不进日志；调用点不自行拼接"已脱敏"对象。
- `console` 全应用禁用，唯一豁免是 `src/shared/logging/sink.ts`。
- Vue 全局错误、未处理 Promise 拒绝与路由失败统一进入 logger；路由失败同时落到错误页。错误对象先 `serializeError` 再入属性，堆栈只用于诊断。

## 测试与红绿门槛

- 在最高可用接缝上测：路由级集成经 `mountApp` 挂载真实路由与布局，网络经应用壳的请求适配器注入假后端；功能级渲染经 `mountFeature` 只挂传入的功能路由。覆盖系统状态页成功、契约失败与非契约失败（用户提示与独立诊断区分离）、路由错误页仅显示通用用户文案、登录与回跳、会话恢复、401 单飞刷新与失败清理、强制改密拦截与回跳、账号菜单与登出清理、失败呈现五类输入与字段级错误、429 等待时间模板与缺秒数回落、诊断描述形状、文案表安装清理语义、聚合键不重复；传输与错误映射由 `packages/api-client` 单测覆盖，Web 装配测试经客户端工厂覆盖源站与 trace 注入。
- 测试支持模块按层归属并遵守依赖方向：共享层 `src/shared/testing` 提供 `createFakeBackend()`、契约 fixture 构造器（`problemResponse`、`sessionGrant`、`jsonResponse`、`textResponse`）与 `mountFeature(routes, options)`；装配层 `src/app/testing` 提供 `mountApp(options)` 并转出共享层入口。
- 假后端按大写方法与精确 pathname 注册响应，同键后注册覆盖先前；按顺序记录收到的全部 `Request`，`requestsTo(pathname)` 按路径筛选；未注册路径返回契约内 `ProblemDetails` 404（`platform.request-rejected`、`status: 404`、`application/problem+json`）。fixture 构造器返回值受生成的契约类型约束（`SessionGrant`、`ProblemDetails`），不手写第二套形状。
- `mountApp` 接受 `path`、`session`（默认已登录并预注册刷新返回 `SessionGrant`；`false` 返回未认证 401）、`backend`、`handle(backend)`（在默认注册之后调用，可覆盖任意默认处理）与 `featureManifests`（测试注入覆盖自动发现，默认仍用 `import.meta.glob` 结果）；返回 `app`、`root`、`router`、`backend` 与 `dispose`，挂载后等待路由就绪与下一次渲染，卸载清理应用、当前共享客户端与 DOM 根节点。
- `mountFeature` 以最小壳（pinia、Vue Query、Element Plus 中文、经 `createWebApiClient` 与 `setWebApiClient` 注入假后端、安装失败文案表）只挂传入的功能路由，不加载其他功能清单、不安装认证守卫与布局；`failureMessages` 选项可注入文案表，缺省安装共享平台表；功能视图可直接渲染并访问当前共享客户端，卸载时清除当前客户端与文案表并移除根节点。
- 路由清单与导航：共享层单测覆盖清单形状、`name`/`path` 重复（含装配层保留路由）与 `collectNavigation` 排序过滤；装配层测试断言默认发现已包含各功能清单路由而无需在 `src/app` 手工导入，并以测试功能清单经 `featureManifests` 注入验证新增功能不改装配层即注册路由、进入布局导航并按 `order` 排序。测试功能清单 fixture 放在 `src/**/__tests__/**` 下，不匹配生产发现模式。
- 模块测试与被测代码同目录 `__tests__`；路由级集成测试在 `src/app/__tests__`，测试支持模块自身测试在 `src/shared/testing/__tests__`，根配置与跨模块约束回归测试在 `src/__tests__/`。
- 不依赖模块级运行时单例：测试不桩全局 `fetch`，不重置模块；新增一条路由级测试经 `mountApp` 与 `handle` 注册响应即可，不复制网络桩与挂载 helper，仅 DOM 交互 helper 留在测试文件内。
- 必须有回归用例的行为：首页空态、404、路由错误页（仅通用用户文案、无内部信息）、系统状态页的成功/契约失败/非契约失败（用户提示与独立诊断区分离）、未认证跳登录与回跳、会话恢复、401 单飞刷新与失败清理、强制改密拦截与回跳、账号菜单与登出清理、改密字段级错误与策略文案、错误码与限流文案、令牌不落浏览器存储、装配的源站与 trace 注入、时间格式化、日志脱敏与 sink 行为；测试支持模块自身覆盖未注册路径契约 404、请求记录按路径筛选与 `mountFeature` 不加载其他功能清单、失败文案表安装与清理。
- 静态约束（组件直连 `fetch`、功能层直接导入 `@wewant/api-client`、跨功能导入、失败呈现 module 依赖 Vue/Element Plus/功能层/装配层、`console`、无时区时间格式化、API 路径字面量出现在功能 `api/` 目录之外）由提交的回归测试覆盖：共享约束定义在 `web/eslint.static-constraints.ts`，违规夹具在 `web/fixtures/static-constraints/`（镜像 `src/` 目录结构与豁免路径），断言在 `web/src/__tests__/static-constraints.test.ts`，经 ESLint 校验违规与正向夹具、`oxlint` 校验裸 `console`，并对主配置接线断言规则为 error 且例外关闭。新增或修改静态约束必须同步更新违规夹具与断言。生产代码 API 路径字面量豁免只覆盖功能 `api/` 目录（`src/features/*/api/**/*.ts`）：它是生产代码唯一持有完整路径的位置；测试文件 `src/**/__tests__/**/*.ts` 按既有静态约束豁免关闭 `no-restricted-syntax`，因此测试可出现路径字面量。
- 质量门 `pnpm check:web` 与 CI 作业名「前端门」的定义见 [toolchain.md](toolchain.md#钩子与-ci)；本文件只规定门槛内容。

## 浏览器端到端测试

- 分层判据：jsdom 路由级集成（`mountApp`、`mountFeature` 与假后端）覆盖业务分支与错误态；后端 Host 与契约测试覆盖 Cookie 属性、轮换/重放、Origin 校验与 CORS；`pnpm check:deploy` 覆盖部署形态的无浏览器黑盒冒烟；浏览器端到端只覆盖必须真实浏览器加真实产品栈才能证伪的行为，见 [ADR-0031](../adr/0031-browser-end-to-end-testing.md)。
- 浏览器端到端范围：浏览器执行 `__Secure-`、`HttpOnly`、`SameSite`、`Path` Cookie 与轮换/清理；同源 HTTPS 入口与反向代理转发头；真实路由跳转、页面刷新后的会话恢复与登录后回跳；跨标签 Web Locks 刷新串行与 BroadcastChannel 登出同步；真实浏览器存储边界与用户交互。
- 补测判据：涉及上述浏览器独有机制的新增或修改须补或更新 `web/e2e/` 用例；修复此类缺陷先加红灯用例；能在 jsdom、后端 Host 或契约层证伪的行为留在下层，e2e 不复制 jsdom 用例与文案穷举。
- 目录与归属：`web/e2e/` 集中放置按能力分子目录（如 `web/e2e/auth/`）的黑盒用例与夹具工厂层；Playwright 配置在 `web/playwright.config.ts`，独立 tsconfig `web/tsconfig.e2e.json` 只由 `pnpm check:e2e` 做类型检查；e2e 不进入应用 `src/`、不参与 Vitest 与边界规则；`@playwright/test` 与 `eslint-plugin-playwright` 在 Web 工作区清单登记并由锁文件钉住。e2e 的 ESLint 规则块以 `web/tsconfig.e2e.json` 作为 TypeScript project（不启用 `projectService`）；Playwright 夹具首参必须是对象解构模式，`web/.oxlintrc.json` 对 `e2e/fixtures/**/*.ts` 关闭 `no-empty-pattern`，夹具签名不得改成普通参数。
- 夹具工厂与数据：`web/e2e/fixtures/` 是后续功能造数的唯一常规入口，按能力提供 builder，支持默认值与字段覆盖、只搭断言需要的最小依赖链；用例显式声明并覆盖能击穿被测行为的数据形态，不内联裸造数逻辑。全局 setup 只对引导管理员完成一次强制改密，把改密后的凭据写入只读基线文件；用例不得修改共享基线，需要改密、多账号或多角色时使用自己创建的账号与独立会话。每次运行从空库（临时卷、启动自动迁移与临时配置的引导管理员）开始；用例数据经公开 API 构造、命名唯一、互不依赖顺序且可单独重跑；特殊状态优先经产品合法机制到达（网关模拟器上报、时钟控制、配置包等），无法经公开 API 到达的状态下沉后端层用任意状态夹具覆盖；常规造数只经公开 API 与部署契约入口，绕过者须单独决策。
- 选择器契约：优先用户可见语义（角色、标签、可访问名称），`data-testid` 用于无语义结构或需要消歧的元素；路由 `name` 与关键交互/断言节点的 `data-testid` 是测试契约，改名或改行为须同一 PR 更新对应 e2e；CSS class、DOM 层级与 XPath 不作为选择器契约来源。
- 运行与产物：统一入口为 `pnpm check:e2e`（命令与隔离形态见 [toolchain.md](toolchain.md) 与 [deployment.md](deployment.md)）；用例不导入 `src/` 内部模块、不桩网络层、不直接写数据库；CI 重试固定为 0，用例不写固定等待、强制操作或靠重试消绿，稳定性规则由 `eslint-plugin-playwright` 在 e2e 类型检查与 lint 中拦截；失败时保留 Playwright trace、失败截图与 api/web/postgres 容器日志到系统临时目录并打印路径，成功运行不留产物。

## 关联决定

- [ADR-0022：前端工程结构与横切契约](../adr/0022-frontend-structure-and-contracts.md)
- [ADR-0029：前端功能骨架](../adr/0029-web-feature-skeleton.md)
- [ADR-0032：错误码契约与统一失败呈现](../adr/0032-error-code-contract-and-failure-presentation.md)
- [ADR-0011：技术栈](../adr/0011-tech-stack.md)
- [ADR-0019：客户端 HTTP 契约与错误形状](../adr/0019-http-contract-and-error-shape.md)
- [ADR-0015：前端与实时通道](../adr/0015-frontend-and-realtime.md)
- [ADR-0007：时间与班次](../adr/0007-time-and-shift.md)
- [ADR-0020：标识与时间](../adr/0020-identity-and-time.md)
- [ADR-0024：契约生成与共享客户端归属](../adr/0024-contract-generation-and-client-ownership.md)
- [ADR-0025：认证与会话](../adr/0025-authentication-and-sessions.md)
- [ADR-0031：浏览器端到端测试](../adr/0031-browser-end-to-end-testing.md)
