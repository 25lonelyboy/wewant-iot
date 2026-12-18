---
status: accepted
date: 2026-12-17
---

# 认证与会话：本地登录为平台内置登录方式，短期 access JWT 加轮换 refresh、关系库为会话事实源

认证归平台治理模块，不新开认证模块。**本地登录**是平台内置的登录方式，以**登录名**与**登录密码**校验**本地凭据**，不是外部身份源适配器；本地形态必须完整可用，不依赖外部统一身份源，账号、登录与后续授权在无外部身份源时全部成立。外部统一身份源将来提供另一种登录方式，与本地登录共用“认证成功→解析或绑定平台账号→检查账号状态→签发令牌”的后半段（[ADR-0008](0008-identity-and-scope.md)、[ADR-0012](0012-module-boundaries-and-split.md)）。**账号**是授权唯一主体，本地账号与外部账号使用同一权限与**数据范围**模型；本地账号不默认管理员，**引导管理员**只是第一个账号加管理员角色。账号与**人员**分离，本地账号可绑定人员但绑定可选；人员与外部身份映射留到统一身份源切片，本期不建占位表与占位列。数据范围绑定**生产组织**（租户、**工厂**、**车间**、产线），**行政组织**（来自统一身份源的部门等）只用于展示与归因，不参与鉴权。

账号不物理删除，退出用**账号停用**并保留历史归因。账号表以 UUIDv7 为主键，含 `tenant_id`、租户内唯一且不可变的 `username`（规范化小写，ASCII 字母数字与 `._-@`，长度 3–64）、可改的 `display_name`、仅 `active`/`disabled` 的 `status` 与 `disabled_at`、创建与更新时刻及行版本；不设来源列（登录方式挂在账号上，一个账号可同时拥有本地凭据与将来的外部映射），不存 `last_login_at`（从**安全事件**读取）。**本地凭据**与账号一对一，以 `account_id` 为主键兼模块内外键并 `RESTRICT`，保存 Argon2id 自描述哈希（含算法与参数标识）、`password_changed_at`、`must_change_password`、连续失败计数、退避截止与**本地凭据停用**标记；外部批量开通的账号可以没有本地凭据，需要本地兜底时补设。

登录密码哈希选 Argon2id，默认参数取 OWASP 下限 m=19 MiB、t=2、p=1，封装在凭据适配器内；参数升级后在下次成功登录时重新哈希；不启用 pepper（留作后续可选项）。登录密码策略固定为单因子基线：最短 15、最长 128 个 Unicode 码点，哈希前做 NFC 规范化；允许全部可打印 ASCII、空格与 Unicode、粘贴与密码管理器，界面提供显示登录密码；不强制组合规则与周期改密；完整登录密码比对仓库内置离线常见弱登录密码表并拦截登录名、产品名及其简单变形；被拒按原因返回稳定错误码（太短、太长、被拦截、与当前相同）。改密校验当前登录密码、新旧不得相同，成功后吊销其他会话、清强制改密标记并轮换当前会话的 access 令牌与 refresh 令牌（旧 refresh 令牌不享受宽限）。登录防护分两层：HTTP 层按（来源 IP，归一化登录名）与来源 IP 限速，超限返回 429 与 `Retry-After`；账号层在本地凭据上持久化连续失败计数，成功登录清零，第 5 次失败起指数退避（30 秒起翻倍至上限 1 小时），连续 100 次失败停用该本地凭据（仅停用凭据，不影响将来外部登录方式）。登录失败统一返回 `platform.invalid-credentials`（未知账号、登录密码错误、账号已停用一致），未知账号仍执行一次假哈希削弱时序差异；失败原因只进**安全事件**。不设“本地登录全局开关”，是否具备本地凭据是账号属性。

**会话**与 refresh 令牌链落关系库：`auth_sessions` 表示**会话族**（账号、租户、创建时刻、最近刷新时刻、绝对过期时、吊销时刻与原因），`refresh_tokens` 保存每次轮换的令牌记录（会话引用、唯一 SHA-256 哈希、签发与过期时刻、已用时刻、后继指向、吊销时刻）。保留历史令牌行以在重放时映射回会话族并整族吊销；会话与过期令牌属技术数据，按固定保留窗口由后台清理任务硬删，不写审计。关系库是会话与 refresh 令牌链的事实源，不使用 Redis 承载安全事实；access 令牌验签无状态、不查库。将来若引入 Redis，只做可重建读缓存或限流、吊销名单加速，不改变事实源。access 令牌为 ES256 签名 JWT，默认有效期 15 分钟、校验容忍 30 秒时钟偏差，主体声明含账号 ID、租户 ID、会话 ID 与强制改密标记，签发者与受众为平台固定常量。refresh 令牌为不透明 256 位 CSPRNG 随机令牌，库中只存 SHA-256；空闲 8 小时加绝对 7 天，每次刷新轮换，旧令牌标已用并指向后继；轮换后 30 秒宽限内旧令牌再次出现且后继未被使用则幂等返回同一后继，宽限期内仅保留可重发所需的加密副本；超过宽限或后继已使用后再出现判为重放，吊销整条会话族并写安全事件；已吊销会话不受宽限保护。

配置键统一在 `Platform:Auth` 下：`AccessTokenLifetime`（默认 `00:15:00`）、`RefreshTokenIdleLifetime`（默认 `08:00:00`）、`RefreshTokenAbsoluteLifetime`（默认 `7.00:00:00`）、`RefreshReuseGrace`（默认 `00:00:30`），以及签名密钥组 `SigningKeyId`、`SigningKey`、可选 `RetiredSigningKeys` 与引导管理员组。启动校验要求时长为正、空闲不超过绝对、access 令牌有效期不超过空闲，缺失或非法即启动失败；时长变更只影响新签发令牌；签名密钥经环境变量或部署密钥注入，不在仓库或应用配置提交值，生产部署必须注入签名私钥与引导管理员登录密码。

浏览器存取：access 令牌只放内存，经 `Authorization: Bearer` 发送；refresh 令牌放 `__Secure-wewant_refresh` Cookie，`HttpOnly`、`Secure`、`SameSite=Lax`、不设 `Domain`、`Path=/api/v1/auth`，`Max-Age` 对应空闲期限并在轮换时重置；刷新与登出端点额外校验 `Origin`；业务端点只认 Bearer、不认 Cookie。移动端将来以加法方式在认证端点请求与响应中支持 `refreshToken` 字段并存入系统安全存储，Web 响应体不含 refresh 令牌。

强制改密：登录响应与 `/api/v1/auth/me` 返回 `passwordChangeRequired`，access 令牌带强制改密声明；服务端未清标记前只放行当前账号、改密与登出，其余返回 403 `platform.password-change-required`；端点内部元数据标记放行当前账号、改密与登出三端点；改密成功返回新的 `SessionGrant` 清标记。引导管理员由部署配置 `Platform:Auth:BootstrapAdmin:Username`、`Password` 与可选 `DisplayName` 驱动，仅当账号表为空时校验并创建账号与本地凭据，置 `must_change_password = true`，同一事务写来源 `bootstrap` 的安全事件与账号创建变更审计；空表时配置缺失或非法启动即失败，非空表忽略这组配置；事务与唯一约束保证多实例只创建一次，登录密码不进日志。引导完成后应从部署环境移除初始登录密码配置，修改它不会重置已存在账号。

认证管道接缝：公共技术层定义平台契约 `IAccessTokenAuthenticator`（输入 access 令牌字符串，输出账号 ID、租户 ID、会话 ID、强制改密标记或失败），不引用业务模块；共享 `AddPlatformHttp`/`UsePlatformHttp` 注册自定义 Bearer 认证处理器，默认授权策略为“要求已认证”，健康检查与登录、刷新、登出显式匿名，认证失败与授权失败由共享处理器输出 401/403 ProblemDetails（`platform.unauthenticated`、`platform.password-change-required`，`platform.forbidden` 留待权限切片）。PlatformGovernance 的 Infrastructure 提供 ES256 实现，Core 不依赖公共技术层与 ASP.NET Core，接口端点从当前主体取账号 ID 传给应用服务。`ErrorType` 增加 `TooManyRequests`，`ErrorMapper` 增加 429 与状态短语 `Too Many Requests` 映射（[ADR-0019](0019-http-contract-and-error-shape.md) 的状态映射在本 ADR 补充 429）。为后续权限切片保留：端点将来用授权策略或元数据声明所需权限，授权处理器按账号读取角色与权限，数据范围由应用查询过滤执行；令牌不承载权限快照。所有模块共享同一条认证管道，测试宿主与生产宿主一致；本期不注册权限元数据、不写占位授权 handler。

`/api/v1/auth` 为协议命名空间，是对 [ADR-0019](0019-http-contract-and-error-shape.md) 的范围补充，不改写 ADR-0019 原文：该命名空间内令牌交换响应采用 200 加 `SessionGrant`，改密返回重新签发的当前会话凭据；其他接口仍遵守 ADR-0019 的资源命名、201/204、JSON、ProblemDetails 与版本约定。将来会话列表与踢下线、账号管理、角色权限等是业务资源，不引用此例外；统一身份源或多因素认证的协议步骤可归入该命名空间。端点固定为：

| 端点 | 请求 | 响应与约束 |
|------|------|------------|
| `POST /api/v1/auth/login` | `{ username, password }` | 200 `SessionGrant` 并设置 refresh Cookie；400/401/429 |
| `POST /api/v1/auth/refresh` | Web 无请求体，凭 Cookie | 200 `SessionGrant` 并轮换 Cookie；401 |
| `POST /api/v1/auth/logout` | 幂等，无请求体，凭 Cookie | 204 并清 Cookie；会话缺失或无效也 204 |
| `GET /api/v1/auth/me` | Bearer 保护 | 200 `CurrentAccount` |
| `POST /api/v1/auth/password-changes` | Bearer 保护，`{ currentPassword, newPassword }` | 200 `SessionGrant`；400/401/403 |

DTO 为 `SessionGrant { accessToken, tokenType: "Bearer", accessTokenExpiresAt, account }` 与 `CurrentAccount { id, username, displayName, status, passwordChangeRequired }`；时间均为 UTC 毫秒 `Z` 字符串，入参忽略未知字段；所有认证响应带 `Cache-Control: no-store`，登出以同属性 `Max-Age=0` 清 Cookie。错误码集中登记到后端规约并同步前端文案：`platform.unauthenticated`（401，access 令牌无效、过期，或 refresh 令牌无效、过期、吊销、重放）、`platform.invalid-credentials`（401，登录统一失败）、`platform.password-change-required`（403）、`platform.too-many-attempts`（429，带 `Retry-After`）、`platform.validation-failed`（400，带 `errors`）、`platform.password-too-short`、`platform.password-too-long`、`platform.password-blocked`、`platform.password-unchanged`、`platform.current-password-incorrect`（均 400，改密当前登录密码错误不用 401，避免误触发刷新或登出）；`platform.forbidden` 留待权限切片注册。OpenAPI 声明 `bearerAuth` security scheme，`/auth/me` 与 `/auth/password-changes` 要求 Bearer，`/auth/login`、`/auth/refresh`、`/auth/logout` 与健康检查显式匿名，共享 transformer 统一描述 400/401/403/429 ProblemDetails，operationId 沿用方法加路由稳定生成；契约门重新生成文档与生成客户端类型，漂移即失败。

共享客户端侧由 `@wewant/api-client` 新增可复用鉴权中间件工厂：向请求注入 `Authorization: Bearer`（已有显式头不覆盖），收到 401 时单飞刷新并重试原请求一次，刷新失败通知应用层登出，刷新请求自身不进入 401 重试，认证端点的 Cookie 模式使用 `credentials: include`；令牌读写、刷新调用与登出回调由各端装配注入，Web 用 Web Locks 或 BroadcastChannel 串行跨标签刷新并同步登出；既有错误分类、超时、取消与 trace 注入行为不变。Web 新增 `features/auth` 功能（API 层、Pinia 状态与页面组件），access 令牌只存内存、不进 `localStorage` 与 `sessionStorage`；`/login` 为唯一公开页且独立于应用壳，`/change-password` 要求已认证（含强制改密态），其余页面默认要求认证。会话恢复、路由守卫、强制改密重定向与登出清理按上述客户端承载规则执行，客户端不手写认证 DTO，直接使用生成的契约类型。

## 演进接缝

- 外部统一身份源以独立登录方式加账号映射表接入，账号、授权与令牌模型不变；账号表不存外部标识主键。
- 权限切片按账号读取角色与数据范围，认证管道与令牌契约不变；端点以授权元数据声明所需权限，数据范围由查询过滤执行。
- 批量开通账号默认无本地凭据；确需本地登录时采用每账号随机初始登录密码加首次强制改密，不出现共享默认登录密码或可预测登录密码。
- 其余延后项见[不做什么](#不做什么)，均不建占位实现。

## 变更边界

单向门（改变需新增 ADR 替代，不能靠兼容迁移回退）：

| 决定 | 内容 |
|------|------|
| 数据库规范与首套 schema | PostgreSQL + EF Core/Npgsql，PlatformGovernance 独占 `platform_governance` schema，账号、本地凭据、会话、refresh 令牌链与只追加审计表形状，[database.md](../agents/database.md) 的默认约定 |
| 令牌与 Cookie 方案 | ES256 access 令牌 JWT、不透明轮换 refresh 令牌、关系库为会话事实源、access 令牌仅内存与 `__Secure-wewant_refresh` Cookie 属性 |
| 默认认证管道 | 业务端点默认要求认证、健康检查与认证入口显式匿名、公共技术层 `IAccessTokenAuthenticator` 契约与共享 401/403 处理 |
| `/api/v1/auth` 协议命名空间 | 令牌交换 200 加 `SessionGrant` 与改密 200 返回新会话凭据，对 ADR-0019 的范围补充 |
| 新增必需检查 | EF 模型约定测试、迁移无漂移检查、架构测试扩展与 Testcontainers 真库测试纳入后端门 |

半单向门（可在兼容前提下加法演进，破坏性改动需评审并说明迁移）：

| 决定 | 内容 |
|------|------|
| 共享客户端鉴权公开面与中间件顺序 | `@wewant/api-client` 鉴权中间件工厂、令牌存储注入、401 单飞刷新与重试一次、跨标签协调的中间件顺序 |
| 登录密码策略常量与 Argon2id 默认参数 | 策略常量与默认参数可按安全基线调整；参数升级通过下次成功登录重哈希，策略收紧影响存量账号 |
| 认证配置键名与默认值 | `Platform:Auth` 下的时长键、签名密钥组与引导管理员组；键名是部署契约，默认值可按安全基线演进，改动需评估部署兼容与已签发令牌 |
| 认证错误码登记 | 只增不复用；新增或改语义需同步后端注册表与前端文案映射 |
| `/api/v1/auth` 端点与 DTO 加法字段 | 入参忽略未知字段，新增字段与端点按加法演进；已有字段语义与令牌承载不放宽 |

## 不做什么

- 不做权限目录、角色矩阵、数据范围执行与 `platform.forbidden` 错误码注册。
- 不做账号管理界面与管理 API、找回登录密码、自助注册、多因素、Passkey、登录密码历史、pepper、并发会话上限、会话列表与踢下线、记住我。
- 不做统一身份源适配器、SSO、人员与组织同步、外部身份映射表，不建占位列或占位表。
- 不做移动端实现，不在 Web 响应体返回 refresh 令牌。
- 不用 Redis 承载会话或令牌安全事实，不把 access 令牌放入浏览器存储。
- 不在日志、审计差异、错误响应或序列化输出中出现登录密码、登录密码哈希与令牌。
- 不做业务端点 Cookie 认证；业务端点只认 Bearer。
- 不在本期上移通用存储抽象；不注册权限元数据或占位授权 handler。

## 被否方案

- **把本地账号当对外部身份源的应急残留、生产期以 SSO 为主**：本地账号会退化成二等形态，权限与账号管理被绑到外部身份源上线；本地登录是完整内置方式，外部身份源可选。
- **把外部身份源做成身份源适配器或替换账号模型**：登录方式与账号耦合，本地与外部无法并存；外部身份源应是独立登录方式加映射表。
- **access 令牌放浏览器持久存储或 refresh 令牌放可读存储与请求体**：XSS 可窃取长期凭据；access 令牌仅内存加 HttpOnly Cookie 将泄露窗口压到 access 令牌有效期。
- **refresh 令牌用无状态 JWT 或会话放 Redis**：无法可靠吊销与重放检测；安全事实必须落关系库，缓存只做加速。
- **用组合规则与周期改密提升登录密码强度**：产生可预测的弱化变形且促使弱登录密码；长度、弱登录密码拦截与 Argon2id 更有效。
- **批量开通使用共享默认登录密码**：无法追溯到人且长期有效；随机初始登录密码加首次强制改密。
- **在管道里预置权限策略或让令牌携带权限快照**：权限模型尚未定型，快照会让令牌僵化；权限由授权处理器按账号读取。
- **认证端点套用普通资源创建语义**：令牌交换不是资源创建，把例外限定在 `/api/v1/auth` 协议命名空间，避免业务资源效仿。

## 影响

所有业务端点默认要求认证，未显式匿名的端点不会裸奔；客户端必须实现 Bearer 注入与 refresh 续期。refresh Cookie 的 `Secure` 属性与 HSTS 以 HTTPS 为前提。部署必须注入 `ConnectionStrings:Platform`、`Platform:Auth` 签名密钥与空库首次启动的引导管理员配置，缺失或非法时启动即失败；生产签名密钥与引导管理员登录密码经环境变量或部署密钥注入，仓库不落值。关系库备份与副本需限制访问或加密。本 ADR 补充 [ADR-0019](0019-http-contract-and-error-shape.md) 的状态映射与协议命名空间范围，结束 [ADR-0024](0024-contract-generation-and-client-ownership.md) 中“认证实现前不声明 security scheme”的阶段，并替代 [ADR-0008](0008-identity-and-scope.md) 中“平台保留本地账号体系，用于开发测试、外协/实施人员与 SSO 故障应急；生产期以客户统一身份源做 SSO”的本地账号定位——本地登录是完整的平台内置登录方式，外部统一身份源是可选登录方式；ADR-0008 的账号与人员分离、数据范围模型与不把外部工号当主键，以及 ADR-0019、ADR-0024 原文均不改写。[database.md](../agents/database.md) 与后端、前端、工具链规约随实现同步到终态；单向门与半单向门清单供后续实施 PR 在 Merge Danger 中标注。权限与账号管理另开 spec，排在首个业务端点之前。
