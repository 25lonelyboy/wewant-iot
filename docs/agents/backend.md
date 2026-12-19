# 后端 Agent 规约

本文件规定后端代码放在哪里、依赖方向与横切契约；技术栈与模块拆分见 [ADR-0011](../adr/0011-tech-stack.md)、[ADR-0012](../adr/0012-module-boundaries-and-split.md)，其余难以回退的决定见[关联决定](#关联决定)，领域术语以 [GLOSSARY.md](../../GLOSSARY.md) 为准。

## 模块映射

七个业务模块各占 `backend/src/Modules/<模块>/` 下一个目录，目录内固定两个项目：

| 模块 | Core 项目 | Infrastructure 项目 |
|------|-----------|---------------------|
| PlatformGovernance | `WeWant.Iot.PlatformGovernance.Core` | `WeWant.Iot.PlatformGovernance.Infrastructure` |
| PlatformSupport | `WeWant.Iot.PlatformSupport.Core` | `WeWant.Iot.PlatformSupport.Infrastructure` |
| DeviceAssets | `WeWant.Iot.DeviceAssets.Core` | `WeWant.Iot.DeviceAssets.Infrastructure` |
| RealtimeMonitoring | `WeWant.Iot.RealtimeMonitoring.Core` | `WeWant.Iot.RealtimeMonitoring.Infrastructure` |
| ProductionCoordination | `WeWant.Iot.ProductionCoordination.Core` | `WeWant.Iot.ProductionCoordination.Infrastructure` |
| PerformanceAnalytics | `WeWant.Iot.PerformanceAnalytics.Core` | `WeWant.Iot.PerformanceAnalytics.Infrastructure` |
| IntegrationEdge | `WeWant.Iot.IntegrationEdge.Core` | `WeWant.Iot.IntegrationEdge.Infrastructure` |

内核 `WeWant.Iot.Kernel`、公共技术层 `WeWant.Iot.Framework` 与宿主 `WeWant.Iot.Host` 不是业务模块，不进入模块目录、不声明 `IModule`。

每个模块的持久化归属、schema、DbContext、迁移与跨模块数据边界见 [database.md](database.md)（模块边界见 [ADR-0012](../adr/0012-module-boundaries-and-split.md)）。

## 分层与依赖

- **Core**：Domain 与 Application，只引用内核；物理上看不到 ASP.NET Core、EF、Npgsql、Redis。
- **Infrastructure**：Api、持久化、外部适配器与模块组合；引用本模块 Core 与公共技术层。
- **Host**：只引用各模块 Infrastructure 与公共技术层，不直接使用模块 Domain/Application/Persistence 命名空间。
- 模块之间零引用，反向通知走领域事件（ADR-0012）。
- 内核准入：至少两个模块要用、不含业务规则、只依赖 BCL；只放 `Result`、`Error` 与 `ErrorType`。
- 公共技术层准入：跨模块的 HTTP/装配契约，或出现第二个消费者才上移的适配器；单一消费者留在模块内。内核与公共技术层不叫 Common/Shared。

模块内目录按 `Domain`、`Application`、`Api`、`Persistence`、`Adapters` 组织；应用接口放 Core/Application，是未来拆分缝，一期只有进程内实现。

## 装配

- `IModule` 在模块 Infrastructure 实现一次，`Name` 与目录、程序集一致。
- `ModuleCatalog` 手写固定顺序：PlatformGovernance、PlatformSupport、DeviceAssets、RealtimeMonitoring、ProductionCoordination、PerformanceAnalytics、IntegrationEdge；不做反射扫描或运行时插件加载。
- 宿主启用 `ValidateOnBuild` 与 `ValidateScopes`，装配错误在启动时暴露。
- 新增模块必须同时补 Core、Infrastructure、解决方案、`ModuleCatalog` 与冒烟测试；漏注册、重复声明与跨模块引用由架构测试拦截。
- 生产宿主只发布 `/health/live` 与 `/health/ready`，不发布业务端点。

## 持久化

持久化约定（数据库选型、schema 与迁移归属、命名、主键、租户与工厂列、类型、删除与并发、审计差异与真库测试）统一以 [database.md](database.md) 为准，不在本文件复述；认证账号、凭据、会话与令牌模型见 [ADR-0025](../adr/0025-authentication-and-sessions.md)。

## 对外契约

对外的 REST/JSON、`/api/v1`、成功与失败形状、状态映射、版本与分页规则以 [ADR-0019](../adr/0019-http-contract-and-error-shape.md) 为准；实现入口是 `WeWant.Iot.Framework.Http`，生产宿主与测试宿主共用同一条管道。新增端点必须复用该管道，不自定义 JSON 或错误形状，也不使用成功信封。

## 错误码

错误码格式 `<模块>.<场景>`：小写英文、永不复用、永不本地化；平台级通用错误使用保留前缀 `platform`。本表是唯一注册表，新增码在同一 PR 登记并同步前端文案映射。

| code | 语义 | HTTP |
|------|------|------|
| `platform.unexpected` | 未预期异常，响应不含内部细节 | 500 |
| `platform.unauthenticated` | 认证缺失、请求来源校验失败，或 access/refresh 令牌无效、过期、吊销、重放 | 401 |
| `platform.invalid-credentials` | 本地登录统一失败，不区分账号不存在、密码错误或账号停用 | 401 |
| `platform.too-many-attempts` | 登录尝试超过频率限制，带 `Retry-After` 指示等待时长 | 429 |
| `platform.validation-failed` | 请求字段校验失败，带字段级 `errors` | 400 |
| `platform.password-change-required` | 强制改密态访问受限端点 | 403 |
| `platform.current-password-incorrect` | 改密时当前密码不正确 | 400 |
| `platform.password-too-short` | 新密码短于 15 个 Unicode 码点 | 400 |
| `platform.password-too-long` | 新密码长于 128 个 Unicode 码点 | 400 |
| `platform.password-blocked` | 新密码命中弱密码清单或账号、产品上下文词 | 400 |
| `platform.password-unchanged` | 新密码与当前密码相同 | 400 |

## 标识

代理主键 UUIDv7 加不可变业务编码、租户与工厂必填、W3C traceId 与幂等键构成见 [ADR-0020](../adr/0020-identity-and-time.md)。UUIDv7 生成器由首个使用标识的业务模块提供；模块代码只经平台标识契约取 ID，不自行生成随机 GUID。

## 时间

时刻用 `DateTimeOffset`、UTC 存储与传输、入站必须带时区、`TimeOnly` 加 IANA 工厂时区表达重复口径、区间半开，完整规则见 [ADR-0020](../adr/0020-identity-and-time.md)。代码禁止直接读系统时钟，统一注入 `TimeProvider`；事件时刻、接收时刻与生产日以 [GLOSSARY.md](../../GLOSSARY.md) 为准。工厂时区即 [ADR-0007](../adr/0007-time-and-shift.md) 的"站点时区"，对外统一写"工厂时区"。

## 日志

- 请求日志作用域固定携带 `traceId`、`tenantId`、`factoryId`、`method`、`path`；请求体、响应体与请求头不进日志。
- 健康探针不进请求日志。控制台日志为 JSON、含作用域、时间戳用 UTC。
- 未预期异常只在边界处理器记录一次，对外只给 500、稳定 `code` 与 `traceId`，不含堆栈或内部异常消息。
- 密钥、密码、令牌与凭据字段永不进入日志与序列化输出。

## 配置

| 键 | 必填 | 说明 |
|----|------|------|
| `Platform:TenantId` | 是 | 租户 UUID，非空 |
| `Platform:FactoryId` | 是 | 工厂 UUID，非空 |
| `Platform:FactoryTimeZone` | 是 | IANA 工厂时区，必须可解析 |
| `Platform:Cors:AllowedOrigins` | 否 | 跨域来源白名单，空集合不放行任何来源 |
| `Platform:MaxRequestBodySizeBytes` | 否 | 请求体上限（字节） |
| `ConnectionStrings:Platform` | 是 | PostgreSQL 连接串，经环境变量或部署密钥注入 |
| `Platform:Persistence:ApplyMigrationsOnStartup` | 否 | 启动时在 advisory lock 下应用迁移，默认 `true`；关闭后由部署外部执行 |
| `Platform:Auth:AccessTokenLifetime` | 否 | access 令牌有效期，默认 `00:15:00`，必须为正且不超过 refresh 空闲有效期 |
| `Platform:Auth:RefreshTokenIdleLifetime` | 否 | refresh 空闲有效期，默认 `08:00:00`，必须为正且不超过绝对有效期 |
| `Platform:Auth:RefreshTokenAbsoluteLifetime` | 否 | 会话与 refresh 令牌链绝对有效期，默认 `7.00:00:00`，必须为正 |
| `Platform:Auth:RefreshReuseGrace` | 否 | refresh 轮换宽限期，默认 `00:00:30`，必须为正 |
| `Platform:Auth:SigningKeyId` | 是 | 当前 ES256 签名密钥标识 |
| `Platform:Auth:SigningKey` | 是 | 当前 ES256（P-256）私钥，PEM 或 Base64 PKCS#8，经环境变量或部署密钥注入 |
| `Platform:Auth:RetiredSigningKeys` | 否 | 已轮换旧密钥公钥映射，子键为密钥标识 |
| `Platform:Auth:BootstrapAdmin:Username` | 空库首次启动时是 | 引导管理员登录名 |
| `Platform:Auth:BootstrapAdmin:Password` | 空库首次启动时是 | 引导管理员初始密码，不进入日志 |
| `Platform:Auth:BootstrapAdmin:DisplayName` | 否 | 引导管理员显示名，缺省用登录名 |

站点身份默认值与校验以 `WeWant.Iot.Framework.Platform` 为准；持久化配置见 [database.md](database.md)，认证配置见 [ADR-0025](../adr/0025-authentication-and-sessions.md)。站点级真实值由部署配置或密钥管理承载，仓库内不留占位值、不提交密钥。

## 安全

- 业务端点默认要求认证、健康检查显式匿名是对外契约承诺；认证与鉴权由平台治理模块提供，管道不放占位策略。认证账号模型、本地登录、令牌与 Cookie、强制改密与认证管道契约见 [ADR-0025](../adr/0025-authentication-and-sessions.md)。
- 跨域只认配置白名单；HSTS 只在生产启用；请求体上限走 Kestrel 配置。
- 错误响应不含堆栈、内部异常消息或敏感字段；未预期异常统一映射为 500。
- 登录端点按（来源 IP，归一化登录名）每分钟 10 次与来源 IP 每分钟 30 次限速，超限返回 429 ProblemDetails（`platform.too-many-attempts`）并带 `Retry-After`；账号级连续失败退避与本地凭据停用按 [ADR-0025](../adr/0025-authentication-and-sessions.md) 持久化。

## 代码约定

- 注释克制：能从代码本身读出的信息不写注释，注释只承载意图、约束与非显然的因果。公开成员不强制 XML 注释：强制需要 `GenerateDocumentationFile` 与大量补注释，会把注释从信息变成噪声，因此不开启，CS1591 不纳入零警告策略。
- 注释写终态：不写「本切片」「本期」「后续切片」等进度语；注释描述长期成立的意图、约束与非显然因果，行为改动时同步更新。
- 文档摘要统一三行：`<summary>`、正文与 `</summary>` 各占一行，单行写法由后端门拦截。
- 扩展类命名：生产程序集中含扩展方法的静态类以 `Extensions` 结尾，文件名与类型名一致，由架构测试强制。
- 映射类不混扩展语法：扩展方法只用于把已有类型接入平台管道；纯映射与转换用静态方法。
- 注释描述真实因果：不复述签名，不写与实现不符的断言。站点身份与持久化静态配置在 DI 解析时失败；依赖运行时状态的引导管理员配置在启动任务中校验并让宿主启动失败。
- 测试失败信息与谓词一一对应：声称白名单就枚举白名单，谓词收紧或放宽时同步修改消息。

## 测试与强制约束

- 后端门是 `pnpm check:backend`：文档摘要格式检查、锁定模式还原、构建与测试整个解决方案；警告即错误。
- 架构测试（`backend/tests/WeWant.Iot.ArchitectureTests`）强制：内核只依赖 BCL；Framework 不引用业务模块与宿主；模块之间程序集与类型两级零引用；宿主不依赖模块 Domain/Application/Persistence 命名空间；物理模块目录、解决方案、构建输出、`IModule` 声明与 `ModuleCatalog` 一一对应。
- 禁用 API 由 `Microsoft.CodeAnalysis.BannedApiAnalyzers` 在构建期拦截，清单以 `backend/BannedSymbols.txt` 为准：本地/系统时间、`Task.Result`、`Task.Wait` 与 `Guid.NewGuid`。替代：时间注入 `TimeProvider`，异步用 `await`，标识由平台标识契约生成。测试同样受清单约束，固定输入用常量或可控时钟。
- 契约测试跑在只注册测试端点的测试宿主上，复用生产管道；模块行为测试放 `backend/tests/WeWant.Iot.<模块>.Tests`。
- 新增模块或依赖按 ticket 说明理由，依赖锁文件随同提交。

## 术语对齐

- 设备状态只用术语表的**五态**（运行、待机、故障、离线、未知）；**离线**是数据质量问题，不计入停机或性能损失。
- **停机区间**只由**状态事件**派生；**停机上报**补充原因，不改变区间起止。
- OEE 只用**时间稼动率**×**性能效率**×**质量合格率**；质量默认**首次通过（FPY）**，**最终良品率**不能替代质量因子。
- 时间口径用**事件时刻**、**接收时刻**、**生产日**、**班次净时长**等术语表词条，不另立说法。

## 关联决定

- [ADR-0019：客户端 HTTP 契约与错误形状](../adr/0019-http-contract-and-error-shape.md)
- [ADR-0020：标识与时间](../adr/0020-identity-and-time.md)
- [ADR-0021：后端工程结构与装配](../adr/0021-backend-structure-and-assembly.md)
- [ADR-0025：认证与会话](../adr/0025-authentication-and-sessions.md)
