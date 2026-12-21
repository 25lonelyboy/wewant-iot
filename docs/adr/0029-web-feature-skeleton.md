---
status: accepted
date: 2026-12-21
---

# 前端功能骨架：功能自有路由与导航清单、数据访问 module、应用壳实例归属与测试接缝

Web 管理端保持 [ADR-0022](0022-frontend-structure-and-contracts.md) 的三层目录、依赖方向、共享准入、唯一共享 HTTP 客户端、错误模型、日志与实时接缝。本 ADR 决定功能如何声明路由与导航、功能如何组织数据访问，以及共享客户端与认证会话实例归谁所有、测试从哪里接管网络：路由与导航由功能清单声明并由装配层自动发现聚合，数据访问收拢为功能内的 `api/` module，共享 HTTP 客户端与认证会话实例由应用壳创建并持有，测试经请求适配器与假后端在真实装配上验证。

## 功能自有路由与导航清单

- 每个功能以 `routes.ts` 默认导出 `defineFeatureRoutes([...])` 声明自己的路由清单，形状受 `FeatureRouteRecord` 约束；`RouteMeta` 增加 `public`、`standalone` 与 `nav: { label, order }`，默认需登录，不预留权限码或数据范围字段。
- 装配层 `src/app/router` 用 `import.meta.glob('../../features/*/routes.ts', { eager: true, import: 'default' })` 自动发现并聚合功能清单，聚合路由位于通配 404 之前；开发与测试期由共享校验纯函数 `validateRouteManifests` 检查清单形状、重名与重路径（装配层自有路由作为保留项一并参与），失败信息包含来源与冲突值。`createAppRouter` 的 `featureManifests` 选项只作测试注入覆盖自动发现，默认始终使用 glob 结果。
- 所有页面（含首页、登录页、改密页与系统状态页）动态导入，路由清单不允许静态组件对象。应用自有路由留在装配层：首页 `/`（`meta.nav` 为首页、`order: 0`）、`/route-error` 与最后的通配 404；`/login` 独立布局不进导航，`/change-password` 在壳内不进导航，`/system-status` 不进导航。
- 导航由共享纯函数 `collectNavigation(router.getRoutes())` 只取带 `meta.nav` 的路由，按 `order` 升序稳定排序输出 `{ label, order, path }` 派生；布局按结果渲染 `RouterLink`，不手写导航表。认证守卫仍归应用认证会话装配，读取同一份类型化 `meta`；`router.onError` 记录结构化日志并落到错误页。

## 功能数据访问 module

- 每个功能的数据访问收拢到 `api/` 目录（入口 `api/index.ts`，可按资源拆多个文件）；后端 API 完整路径只允许出现在该目录，生产代码路径字面量豁免只覆盖 `src/features/*/api/**/*.ts`（测试文件 `src/**/__tests__/**/*.ts` 按既有静态约束豁免关闭 `no-restricted-syntax`），功能其他位置继续被拦。
- 数据访问 module 遵守四条衔接规则：queryKey 工厂按 `['<feature>', '<resource>', ...params]` 分层并导出，由查询 options 与失效、刷新复用；查询 options 工厂用 `@tanstack/vue-query` 的 `queryOptions` 构造为纯函数，不读 store、路由或全局状态，构造时不发请求；命令函数返回 Promise，只抛共享客户端的 `ApiProblemError`、`NetworkError`、`TimeoutError` 与 `UnexpectedResponseError`，不产文案、不弹提示；mutation 的失效规则写在 module 内（导出失效规则、失效函数或供复用的 key 工厂），展示与提示留给调用方。
- 视图与状态层不写 API 路径字面量与 queryKey 数组，经数据访问 module 调用共享 HTTP 的当前应用实例。

## 应用壳实例归属与测试接缝

- 共享 HTTP 不持有导入期客户端单例与模块级会话绑定。`getApiBaseUrl()` 按调用读取源站配置；`createWebApiClient({ baseUrl?, fetch?, getHeaders? })` 创建客户端，默认源站取配置源站或当前源，默认 `fetch` 在请求时才调用平台 `fetch`，默认头注入器取 trace 上下文；`setWebApiClient`、`clearWebApiClient` 与 `getWebApiClient` 管理当前应用实例，清除按实例身份判断以免误清后安装的壳，未安装时取用明确抛错。共享模块重新导出 `createAuthMiddleware` 与鉴权参数类型，装配层不直接导入 `@wewant/api-client`。
- `createAppShell({ router?, requestAdapter? })` 创建并持有本壳的客户端、pinia、查询客户端与认证会话：设置当前实例，在本壳客户端上注册绑定本壳认证 store 的鉴权中间件，安装会话与路由守卫，经 `authSessionKey` 向布局提供退出登录与清理入口；卸载时移除守卫、订阅并广播通道，同时按身份清除当前客户端。默认实例只在入口 `main.ts` 创建；不保留模块级登出入口全局。
- 测试接缝在共享层提供假后端 adapter（按方法与精确路径注册响应、同键后注册覆盖、按顺序记录请求并按路径筛选、未注册路径返回契约 ProblemDetails、fixture 由生成契约类型约束）与 `mountFeature`（只挂传入功能路由的最小壳）；装配层提供 `mountApp`（真实路由与布局、默认已登录或未登录会话、可注入路径、会话与处理函数），经 `createAppShell` 注入请求适配器挂载应用。装配测试验证源站配置与 trace 注入走客户端工厂，不再重置模块加载；路由级集成经 `mountApp` 与假后端运行，不桩全局 `fetch`。

## 与 ADR-0022 的关系

本 ADR 部分替代 [ADR-0022](0022-frontend-structure-and-contracts.md) 的两类条款：一是路由组装，原由装配层集中注册所有页面路由，现由功能清单声明并自动发现聚合，装配层只做聚合、校验、守卫与注入；二是共享客户端与认证会话的单例注入，原为导入期唯一客户端加模块级会话绑定，现由应用壳创建并持有客户端实例、以当前应用实例绑定并在卸载时清理。ADR-0022 原文不改，其余三层结构与依赖方向、共享准入与晋级、成功体直出与四类错误、源站配置不含版本段、trace 注入缝、日志与实时等条款继续有效。

[ADR-0025](0025-authentication-and-sessions.md) 原文不改：认证端点、令牌承载、Cookie 属性、刷新与登出语义保持原样，仅客户端鉴权中间件与会话的装配从全局绑定改为应用壳实例绑定。

## 不做什么

- 不引入浏览器端到端测试、工厂工作区、失败呈现 module、列表与表单页面模式或静态约束 fixture 自动化。
- 不引入新运行时依赖，不改 `packages/api-client` 的公开面。
- 不改变登录、会话恢复、401 单飞刷新与失败清理、强制改密、登出清理、系统状态页与路由错误页的对外行为。
- 不把权限码与数据范围放入路由 meta，不预建占位字段。
- 不恢复导入期客户端单例或模块级会话绑定。

## 被否方案

- **装配层逐页改路由表并手写导航**：新增功能都要改装配层，功能边界失效；改为功能清单声明、自动发现与导航派生。
- **功能自建 HTTP 封装**：错误映射、trace 注入与超时行为分裂；改为共享客户端工厂与当前应用实例。
- **保留导入期客户端并在壳里替换绑定**：多壳与并发测试互相污染，卸载顺序难界定；改为壳持有实例并按身份清理。
- **测试重置模块或桩全局 `fetch` 绕过单例**：测试依赖加载顺序与全局污染，测不到真实装配；改为请求适配器注入、假后端与 `mountApp`/`mountFeature`。

## 影响

新增功能的路由与导航不再修改 `src/app`；共享 HTTP 由应用壳实例化，入口只创建默认实例；功能 API 请求时取当前应用实例并在未安装时明确失败；测试经请求适配器与假后端在真实装配上验证行为，不依赖模块重置或全局桩。ADR-0022 与 ADR-0025 原文保持有效，被替代条款以本 ADR 为准。
