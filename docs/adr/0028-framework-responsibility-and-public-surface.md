---
status: accepted
date: 2026-12-20
---

# 公共技术层职责与公开面：认证管道归平台治理、Problem 契约同源、公开类型账本与目录按关注点拆分

## 与既有 ADR 的关系

本 ADR 替代 [ADR-0021](0021-backend-structure-and-assembly.md) 中公共技术层职责与安全基线归属的受影响条款：

- 公共技术层职责清单中的「错误映射」由 Problem 契约同源取代：错误到 Problem 响应的映射、wire 形状与 OpenAPI 失败响应不再是公共技术层里一份面向模块的映射器，而是 `Http` 内一个内部深 module 从闭合声明表派生的运行时与文档同源契约（见[Problem 契约同源](#problem-契约同源)）。
- 公共技术层职责清单中的「安全基线」按归属拆分：认证方案、Bearer handler、claims 与主体声明、令牌校验、强制改密授权要求与放行元数据、默认与回退授权策略与 401/403 Problem 响应归平台治理模块（见[公共技术层与平台治理的职责边界](#公共技术层与平台治理的职责边界)）；公共技术层只保留通用 HTTP 契约、认证与授权中间件接线、通用 `bearerAuth` 方案描述，以及跨域来源白名单与请求体上限等通用安全基线。
- 公共技术层准入中只约束共享适配器上移的部分，由本 ADR 的[公开类型账本](#公开类型账本)与[目录与命名空间](#目录与命名空间)规则补充：实现类型默认 internal，公开类型必须列入显式账本，目录与命名空间单向依赖且逐级一致。

ADR-0021 的以下内容保持有效：公共技术层允许依赖 ASP.NET Core 抽象，放模块契约 `IModule`、客户端通用 HTTP 契约与站点身份 `Platform`；显式模块装配（`IModule`、`ModuleCatalog` 固定顺序、`ValidateOnBuild` 与 `ValidateScopes`、不做反射扫描与运行时插件加载）；共享适配器只在第二个消费者出现时上移、每次上移在 PR 说明两个消费者；内核与公共技术层不叫 Common 或 Shared；统一构建属性；「不做什么」中不把实体、仓储、DbContext、日志、HTTP 或业务规则放进内核。其余工程结构条款已由 [ADR-0026](0026-backend-module-and-use-case-slices.md) 替代，内核准入已由 [ADR-0027](0027-kernel-admission-criteria.md) 替代。ADR-0021 原文不改。

本 ADR 同时取代 [ADR-0025](0025-authentication-and-sessions.md)「认证管道接缝」中把认证方案名、Bearer 处理器、令牌校验契约与 401/403 Problem 响应放在公共技术层的归属条款：这些内容迁入 PlatformGovernance，Framework 只保留通用 `bearerAuth` 方案与认证授权中间件接线。ADR-0025 的认证归平台治理模块方向、令牌与 Cookie 方案、认证端点、错误语义与单向门判断保持不变，ADR-0025 原文不改。其他既有 ADR 原文不改；[ADR-0019](0019-http-contract-and-error-shape.md) 的错误形状与状态映射、[ADR-0024](0024-contract-generation-and-client-ownership.md) 的契约文档与生成物归属保持有效。

## 公共技术层与平台治理的职责边界

- **公共技术层 `WeWant.Iot.Framework` 拥有**：通用 HTTP 契约（JSON wire 约定、请求日志作用域与请求上下文、Problem 契约、跨域来源白名单与请求体上限等通用安全基线、OpenAPI 通用约定与通用 `bearerAuth` 安全方案描述）；站点身份 `Platform`、模块契约 `IModule` 与平台标识；组合入口 `AddPlatformHttp`/`UsePlatformHttp`，只装配不含业务逻辑，生产宿主与测试宿主共用同一条管道。
- **认证与授权中间件接线**：Framework 只保留 `AddAuthentication`/`AddAuthorization` 基础接线与 `UseAuthentication`/`UseAuthorization` 中间件调用；不注册业务认证方案、业务授权要求或业务错误码；不注册任何业务模块时仍可组合。
- **PlatformGovernance 拥有并随其组合入口注册**：认证方案名、Bearer handler、claims 与主体声明、令牌校验契约与实现（测试替身缝留在模块内部）、强制改密授权要求与放行元数据、默认与回退授权策略、401/403 Problem 响应；写拒绝响应复用 Problem 契约的 `Error → IResult` 出口。
- **授权要求自带 `Error`**：授权拒绝时 forbid 出口写出该 `Error`；强制改密要求携带 `platform.password-change-required`，未携带时回退到授权拒绝兜底平台码。后续权限与数据范围授权要求留在 PlatformGovernance，靠自带 `Error` 接入，不修改 Framework。
- **通用安全方案**：OpenAPI 的 `bearerAuth` 描述为通用访问令牌，不写死 ES256 等令牌算法细节；令牌算法、密钥与签发属于 PlatformGovernance。
- **测试面与归属一致**：共享 HTTP 契约测试宿主只覆盖框架通用 HTTP 契约与匿名端点，不伪造令牌认证器；生产认证管道、401/403、强制改密与放行元数据由平台治理模块测试与宿主测试覆盖。

## Problem 契约同源

- **内部深 module**：Problem 契约落在 `Http` 的 `Problems` 子目录与子命名空间（`WeWant.Iot.Framework.Http.Problems`），由一张闭合声明表作为唯一事实源；每行声明 HTTP 状态码、稳定 `code`、`title`、OpenAPI 描述与是否带字段级 `errors`。
- **运行时派生**：`ErrorType` 到行的映射、协议级失败到行的映射、ProblemDetails 的 wire 形状（`code`、`traceId`、`errors` 成员与必需项）以及统一写出口都由声明表派生；框架自产失败与模块端点失败走同一写出口。
- **框架自产失败统一形状**：未匹配路由与路由约束不匹配（404）、方法不允许（405）、媒体类型不支持（415）在认证之前写成带 `code` 与 `traceId` 的 Problem；请求体绑定或反序列化失败在所有环境都映射为 400 且不落入 500；请求体过大映射为 413。匿名请求的方法不允许与媒体类型不支持不再被默认认证折成 401。
- **模块可见出口**：模块只经返回 `IResult` 的出口返回失败：保留既有 `ToResponse`/`ToCreatedResponse`，新增把 `Error` 转成 `IResult` 的出口；`ProblemDetails` 对象与 `ErrorMapper` 不再对模块可见，`ErrorMapper` 转 internal，模块不保留自建的 Problem 助手；需要响应头的端点先设置响应头再返回结果。
- **OpenAPI 同源派生**：ProblemDetails schema、失败响应组件与逐操作失败响应描述从同一张声明表派生，OpenAPI 转换器只做 ASP.NET 适配、读取声明表，不手写副本。逐操作失败响应按操作结构派生：500 与 405 挂在所有操作，401/403 只挂在非匿名操作，413/415 只挂在带请求体的操作；端点特有的业务失败状态（400 校验、404、409、429、503 等）在端点映射处以 `.ProducesProblem(status)` 声明；状态不在声明表时文档生成失败。
- **平台错误码**：既有 `platform.unauthenticated`、`platform.validation-failed`、`platform.password-change-required`、`platform.unexpected` 语义与状态不变，`platform.unauthenticated` 收成平台单一定义、平台治理模块引用同一常量。新增三个平台稳定码：`platform.malformed-request`（请求体无法解析的 400，不带 `errors`，与带字段级 `errors` 的 `platform.validation-failed` 分开）、`platform.forbidden`（授权拒绝兜底 403，与 `platform.password-change-required` 分开）、`platform.request-rejected`（路由级失败共用，由 HTTP 状态区分 404/405/413/415）；协议码不按 HTTP 状态逐行扩表。三个新码登记进后端错误码注册表，与引入它们的实现同 PR；本 ADR 不预占注册表行。
- **零回归边界**：既有走错误映射路径的失败响应字段与标题保持不变；错误响应不含堆栈、内部异常消息或敏感字段；需要 `Retry-After` 或 `no-store` 的响应继续带对应头。前端文案映射只为有界面分支价值的错误码保留，协议级共用码走通用兜底。

## 公开类型账本

- Framework 维护一份显式公开类型账本：程序集公开面只能是账本内类型的集合，新增 public 类型必须在同一 PR 修改账本，由架构测试强制。
- Framework 实现类型默认 internal；受 DI、序列化或 ASP.NET 扩展点约束必须 public 的类型显式列入账本，公开面只收窄不夹带。
- 账本是评审可见的「上移」清单：新跨模块类型进入 Framework 公开面必须同时出现在账本 diff 中。模块主程序集「唯一 public 类型为 `IModule` 实现，按需 `Contracts`」的规则不变。

## 目录与命名空间

- `Http` 按关注点拆成内部 module 子目录与子命名空间：`Problems`（Problem 契约、声明表与统一失败写出）、`Json`（JSON wire 约定与转换器）、`OpenApi`（OpenAPI 文档约定、安全方案与转换器）、`RequestContext`（请求日志作用域、追踪与请求上下文）、`Security`（跨域来源白名单、请求体上限等通用安全基线）；命名空间为 `WeWant.Iot.Framework.Http.<关注点>`，新跨模块 HTTP 约定落到对应关注点目录，不在 `Http` 根继续平铺文件。
- `PlatformHttpExtensions`（含 `UsePlatformHttp` 入口）留在 `Http` 根作唯一组合 seam，只装配不含业务逻辑；不把 Framework 拆成多个项目。
- Framework 源码目录与声明命名空间逐级一致，与模块规则同形；Framework 内目录与子命名空间依赖单向、不出现跨目录循环，`Http` 只单向依赖 `Platform`。既有程序集引用规则保持：Framework 不引用业务模块与宿主，模块引用 Framework。

## 不做什么

- 不把认证方案、Bearer handler、claims 与主体声明、令牌校验、强制改密授权要求与放行元数据、默认与回退授权策略、401/403 Problem 响应留在或重新放进公共技术层。
- 不在公共技术层注册业务授权要求、权限策略或业务错误码，不让 `bearerAuth` 描述绑定具体令牌算法。
- 不向模块暴露 `ProblemDetails` 对象或 `ErrorMapper`，不保留模块自建的 Problem 助手与绕过统一写出口的路径。
- 不手写第二份 ProblemDetails schema、失败响应组件或逐状态失败描述清单，不为协议级失败按 HTTP 状态逐行扩错误码表。
- 不把 Problem 契约迁回内核或改变内核 `Error`/`ErrorType` 形状。
- 不把 Framework 拆成多个项目；不恢复反射扫描或运行时插件加载；不让 `Http` 根继续堆积关注点文件，不新增跨目录双向依赖。
- 不改成功响应形状、JSON wire 约定、校验失败 `errors` 形状与路由语义（本 ADR 列明的失败形状、错误码与 OpenAPI 失败响应变化除外）。

## 被否方案

- **认证管道留在公共技术层、只在配置上交给平台治理**：认证方案名、声明名、Bearer handler、强制改密规则、默认与回退策略与 401/403 响应继续成为公共技术层里的账号业务规则；每次权限或数据范围变化都要改 Framework，所有权与账号、会话、改密的 owner module 不一致。
- **Problem 运行时与 OpenAPI 各维护一份**：手写 ProblemDetails schema 与失败状态清单无法约束运行时；框架自产的路由失败、绑定失败与超限请求会绕过映射返回空 body 或不一致状态，文档却继续承诺 problem+json，同一平台码还可能在框架与模块各有一份定义。同源派生让改一个成员或状态只改一处。
- **把 Problem 契约放回内核或新建项目**：内核必须零框架依赖，ProblemDetails 的 wire 形状与 ASP.NET 结果耦合不应拖进内核；新建项目只增加构建与依赖成本，不带来边界收益。
- **Framework 类型默认 public、靠评审自律收窄**：模块开始写端点后，任何便利类型默认 public 并立刻被模块绑定，公开面只增不减且评审看不见；账本加架构测试让上移可见可审。
- **模块端点直接构造 `ProblemDetails` 或保留 `ErrorMapper` 公开**：模块耦合到 ASP.NET 错误形状，绕开统一写出口与声明表，框架自产失败与端点失败无法保证同一形状。
- **OpenAPI 失败响应继续全操作统一声明或全由端点手写**：统一声明会声称登录这类匿名接口返回 403；全手写则重复声明每个操作共有的 500/405/401/403/413/415 并持续漂移。结构派生加端点 `.ProducesProblem(status)` 只把端点特有的业务失败留给端点。
- **`Http` 继续平铺或按每类拆新项目**：平铺让每新增一个跨模块约定只能往同一目录加文件，定位靠猜；拆项目超出收益。

## 已知代价与单向门

- **已知代价**：`platform.request-rejected` 共用后，只看 `code` 不看 `status` 的消费者无法区分路由 404/405/413/415；OpenAPI 逐操作失败依赖端点在映射处声明 `.ProducesProblem(status)`，新端点需要记得声明，未命中声明表会使文档生成失败；认证管道契约测试离开共享测试宿主，生产认证行为靠平台治理模块测试与宿主测试覆盖；受 DI 或 ASP.NET 扩展点约束的 Framework 类型仍需 public 并占账本名额；端点适配 `Error → IResult` 出口后，需要响应头的端点要先设置头。
- **单向门（改变需新增 ADR 替代）**：公共技术层与 PlatformGovernance 的职责边界（认证方案、Bearer handler、claims 与主体声明、令牌校验、强制改密授权要求与放行元数据、默认与回退授权策略、401/403 Problem 响应归平台治理；Framework 只留通用 HTTP 契约、认证授权中间件接线与通用 `bearerAuth` 方案）；Problem 契约同源、闭合声明表派生运行时与 OpenAPI、模块只经 `IResult` 出口；既有平台错误码语义、新增三个平台稳定码与框架自产失败的对外 Problem 形状；Framework 公开类型账本与 `Http` 目录/命名空间规则。

## 影响

公共技术层可以脱离任何业务模块组合，认证与授权规则回到账号、会话、改密与数据范围的 owner module。Problem 契约一处声明，运行时与 OpenAPI 的 schema、组件、逐操作失败响应同源；框架自产失败在所有环境返回同一带 `code` 与 `traceId` 的 Problem 形状；模块端点只返回 `IResult`，不接触 ASP.NET 错误对象；OpenAPI 失败响应按操作结构声明，不再声称匿名接口返回 403。Framework 公开面与目录结构由账本和架构测试守住，模块与公共技术层规则同形。契约测试与宿主测试覆盖新的失败形状与文档对码；架构测试扩展到 Framework 公开面、目录依赖方向与目录/命名空间一致性。公共技术层职责、认证与授权归属、公开面账本、目录约定与失败响应声明规则见 [backend.md](../agents/backend.md)。
