# 后端 Agent 规约

本文件规定后端代码放在哪里、依赖方向、切片与跨模块规则、归属账本与横切契约；技术栈与模块拆分见 [ADR-0011](../adr/0011-tech-stack.md)、[ADR-0012](../adr/0012-module-boundaries-and-split.md)，工程结构见 [ADR-0026](../adr/0026-backend-module-and-use-case-slices.md)，其余难以回退的决定见[关联决定](#关联决定)，领域术语以 [GLOSSARY.md](../../GLOSSARY.md) 为准。

## 模块映射

七个业务模块各占 `backend/src/Modules/<模块>/` 下一个目录，目录内一个主项目；确实对外发布集成事件或只读查询契约时按需增加 `Contracts` 项目，不预建空项目。

| 模块 | 主项目 | Contracts 项目（按需） |
|------|--------|------------------------|
| PlatformGovernance | `WeWant.Iot.PlatformGovernance` | `WeWant.Iot.PlatformGovernance.Contracts` |
| PlatformSupport | `WeWant.Iot.PlatformSupport` | `WeWant.Iot.PlatformSupport.Contracts` |
| DeviceAssets | `WeWant.Iot.DeviceAssets` | `WeWant.Iot.DeviceAssets.Contracts` |
| RealtimeMonitoring | `WeWant.Iot.RealtimeMonitoring` | `WeWant.Iot.RealtimeMonitoring.Contracts` |
| ProductionCoordination | `WeWant.Iot.ProductionCoordination` | `WeWant.Iot.ProductionCoordination.Contracts` |
| PerformanceAnalytics | `WeWant.Iot.PerformanceAnalytics` | `WeWant.Iot.PerformanceAnalytics.Contracts` |
| IntegrationEdge | `WeWant.Iot.IntegrationEdge` | `WeWant.Iot.IntegrationEdge.Contracts` |

测试项目 `WeWant.Iot.<模块>.Tests` 位于 `backend/tests/`，名称与模块一致。内核 `WeWant.Iot.Kernel`、公共技术层 `WeWant.Iot.Framework` 与宿主 `WeWant.Iot.Host` 不是业务模块，不进入模块目录、不声明 `IModule`。

每个模块的持久化归属、schema、DbContext、迁移与跨模块数据边界见 [database.md](database.md)（模块边界见 [ADR-0012](../adr/0012-module-boundaries-and-split.md)）。

## 分层与依赖

- 模块根只有 `Domain/`（聚合与领域规则，模块级共享）、`Features/`（能力目录与用例）、`Persistence/`（DbContext、EF 配置、迁移与模块 schema）与组合入口，确有真实外部或算法适配器时增加 `Adapters/`；端点映射与请求/响应模型随用例放能力目录，不单设技术层目录。
- 命名空间分层与依赖方向：
  - `WeWant.Iot.<模块>.Domain`：只见 BCL 与内核，不依赖 EF Core、Npgsql 与 ASP.NET Core。
  - `Features.<能力>.<用例>`：可依赖 `Domain` 与模块内协作者；端点映射只依赖用例入口与 HTTP 契约 DTO，不直接使用 DbContext 与领域实体。
  - `Persistence` 与 `Adapters`：不依赖具体用例。
- 可见性：组合入口实现 `IModule`，是模块主程序集唯一 public 类型；其余类型默认 internal，模块测试项目经 `InternalsVisibleTo` 访问。`Contracts` 是模块对外的唯一契约面，只放版本化集成事件契约、只读查询接口与只读 DTO，不含业务逻辑、持久化或 ASP.NET Core 类型。
- 模块依赖：只允许按 [ADR-0012](../adr/0012-module-boundaries-and-split.md) 方向引用供方 `Contracts`——DeviceAssets → RealtimeMonitoring → ProductionCoordination → PerformanceAnalytics 的下游引用上游 `Contracts`；IntegrationEdge 可引用 DeviceAssets 与 ProductionCoordination 的 `Contracts`；PlatformGovernance 与 PlatformSupport 的 `Contracts` 可被所有业务模块引用且不反向依赖业务。其他模块主程序集一律不可引用。
- 宿主只引用各模块主程序集（组合入口）与公共技术层，不直接使用模块内部命名空间。
- 内核准入：按 [ADR-0027](../adr/0027-kernel-admission-criteria.md) 的五条判断标准逐条对照——消费者、依赖收益、内容性质、横切程度、表达手段；新增内核类型在 PR 写明每条对照结论。内核只依赖 BCL，不设固定类型清单。
- 公共技术层准入：跨模块的 HTTP/装配契约，或出现第二个消费者才上移的适配器；单一消费者留在模块内。内核与公共技术层不叫 Common/Shared。
- 不设单适配器仓储端口：用例直接经模块自己的 DbContext 与查询访问持久化；原始 SQL 只出现在 `Persistence` 或持久化适配器内且必须参数化。真正会替换的缝保留小接口：密码哈希、令牌签发与保护、令牌生成、时间、标识与外部系统适配器；`IUnitOfWork` 可保留为模块内部事务协作者，不作为对外端口。

## 公共技术层

职责边界与决定见 [ADR-0028](../adr/0028-framework-responsibility-and-public-surface.md)。

- `WeWant.Iot.Framework` 只拥有跨模块通用契约与装配：通用 HTTP 契约（JSON wire 约定、Problem 契约、请求日志作用域与请求上下文、跨域来源白名单与请求体上限等通用安全基线、OpenAPI 通用约定与通用 `bearerAuth` 安全方案描述）、站点身份 `Platform`、模块契约 `IModule`、平台标识与 `AddPlatformHttp`/`UsePlatformHttp` 组合入口；组合入口只装配不含业务逻辑，生产宿主与测试宿主共用同一条管道。
- 认证方案、Bearer handler、claims 与主体声明、令牌校验、强制改密授权要求与放行元数据、默认与回退授权策略、401/403 Problem 响应归 PlatformGovernance，由平台治理模块的组合入口注册；Framework 只保留 `AddAuthentication`/`AddAuthorization` 基础接线与 `UseAuthentication`/`UseAuthorization` 中间件调用，不注册业务认证方案、业务授权要求或业务错误码，不注册任何业务模块时仍可组合。
- 授权要求自带 `Error`，拒绝时写出该 `Error`；未携带 `Error` 时回退授权拒绝兜底平台码。权限与数据范围授权要求留在 PlatformGovernance，靠自带 `Error` 接入，不修改 Framework。
- 公开面账本：Framework 维护显式公开类型账本（`backend/tests/WeWant.Iot.ArchitectureTests/FrameworkPublicSurface.txt`，每行一个公开类型全名），程序集公开面只能是账本内类型；新增 public 类型必须在同一 PR 改账本；实现类型默认 internal，仅受 DI、序列化或 ASP.NET 扩展点约束必须 public 的类型显式列入账本。
- 目录与命名空间：`Http` 按关注点拆为 `Problems`（Problem 契约、声明表与统一失败写出）、`Json`（JSON wire 约定与转换器）、`OpenApi`（OpenAPI 约定、安全方案与转换器）、`RequestContext`（请求日志作用域、追踪与请求上下文）、`Security`（跨域来源白名单、请求体上限等通用安全基线）子目录与同名子命名空间（`WeWant.Iot.Framework.Http.<关注点>`），新跨模块 HTTP 约定落到对应关注点目录，不在 `Http` 根平铺文件；`PlatformHttpExtensions`（含 `UsePlatformHttp` 入口）留在 `Http` 根作唯一组合 seam；源码目录与声明命名空间逐级一致，目录与子命名空间单向依赖、无跨目录循环，`Http` 只单向依赖 `Platform`；不把 Framework 拆成多个项目。

## 切片与目录

- 切片分两级：能力目录是定位与所有权单元，用例是最小行为单元与删除单元。能力目录按 [GLOSSARY.md](../../GLOSSARY.md) 的业务对象族取英文词复数命名（如 `Devices`、`PointTemplates`、`ShiftTemplates`），随第一个用例出现时建立，不预建空目录。
- 用例名描述业务动作或业务视图，一个用例一个接口：写用例用动词短语（如 `RegisterDevice`、`ChangePassword`、`ReportDowntime`），一个写用例对应一个命令与一个端点；读用例用视图名或查询短语（如 `BrowseDevices`、`CurrentAccount`）；不使用 `Process`、`Manage`、`Handle` 这类无业务含义的动词。
- 用例单文件起步，命令、结果与处理入口同处；长出端点映射、持久化配置、协作者或独立测试时升为同名目录。读侧查询放所属能力目录，不设独立查询技术目录；投影处理、投影表配置与订阅登记放它服务的视图所在能力目录。
- 代码落位按顺序升格、不跳级：用例专属逻辑留在用例内；同一能力多个用例共享的编排放能力目录内 internal 协作者；第二个能力也用才上移到模块级 `Domain` 或模块内共享；第二个模块也要用才进 `Contracts` 或公共技术层。禁止为「以后可能复用」提前抽公共层。
- 不建多用例大服务；认证能力按登录、刷新、登出、改密、当前账号拆成独立用例，共享编排上升为能力内协作者。
- 测试目录镜像模块能力目录与用例，域测试放 `Domain` 对应目录。

## 装配

- `IModule` 在模块主项目实现一次，`Name` 与目录、程序集一致。
- `ModuleCatalog` 手写固定顺序：PlatformGovernance、PlatformSupport、DeviceAssets、RealtimeMonitoring、ProductionCoordination、PerformanceAnalytics、IntegrationEdge；不做反射扫描或运行时插件加载。
- 宿主启用 `ValidateOnBuild` 与 `ValidateScopes`，装配错误在启动时暴露。
- 新增模块必须同时补主项目、解决方案、`ModuleCatalog` 与冒烟测试；`Contracts` 按需创建。漏注册、重复声明、模块主程序集引用与未授权的 `Contracts` 边由架构测试拦截。
- 生产宿主只发布 `/health/live` 与 `/health/ready`，不发布业务端点。

## 持久化

持久化约定（数据库选型、schema 与迁移归属、命名、主键、租户与工厂列、类型、删除与并发、审计差异与真库测试）统一以 [database.md](database.md) 为准，不在本文件复述；认证账号、凭据、会话与令牌模型见 [ADR-0025](../adr/0025-authentication-and-sessions.md)。

## 跨模块交互

- 默认走事件：状态与事实的传播走事件发布与消费方投影，不走同步查询。集成事件契约归发布方，放发布方 `Contracts`，带版本（如 `DeviceStateChangedV1`）、事件标识、事件时刻、租户与工厂上下文等信封字段，载荷自足以支撑消费方重建投影；outbox/inbox 与分发实现沿用 [ADR-0012](../adr/0012-module-boundaries-and-split.md) 方向。
- 同步只读查询仅作例外，须通过三问：一是当时需要当场确认才能继续的校验或引用补全，不是状态与事实的传播；二是读规模和频率小而有界（单条或按少量 ID 批量、非无界分页与聚合、非采集热路径逐消息调用）；三是晚一点知道会做错决定，而不是展示稍旧无妨。采集热路径所需的点位与设备元数据用配置版本事件维护本模块缓存或投影，不用同步查询。
- 只读查询契约由供方拥有：接口、实现与 DTO 都在供方 `Contracts`；按 ID 集合批量解析，不逐行单条；返回只读 DTO，不返回域实体、不暴露 `IQueryable`、不提供延迟导航属性；叶子调用，只读供方自己的 schema 与领域，不再调第三个模块的契约；不参与调用方事务，只看到供方已提交状态；数据范围由供方统一施加，参数显式携带租户、工厂及必要的范围上下文；失败返回可判别结果，区分「无法确认」与「不存在」，调用方在用例里明写失败或继续，不做静默降级。接口天然具备进程内实现与测试替身两个适配器，模块拆分时增加远程适配器。

## 读模型与跨模块视图

- 归属跟对外端点走：谁对外提供视图，谁拥有读模型；按业务能力归属，不按数据分布就近挂。
- 只给真正跨模块（跨两个以上模块业务事实且需要关联分页、筛选、排序或聚合）的视图建读模型；单模块视图直接读本模块 schema 或领域。读模型只在归属模块端点内消费，不跨模块共享，不设独立的报表、查询或 BFF 兜底模块；别的模块需要同样数据时自己订阅重建。
- 读模型只抄视图展示、筛选、排序需要的标识与引用属性，不复制上游业务规则，不在投影上重算口径；是投影不是事实源，永不写回业务判定。重建路径事先写明，只使用供方发布的事件流或供方明示的重建契约，不回查上游表、不依赖上游内部结构。
- 投影只服务展示查询，不做拒绝性校验；写入前的拒绝性判断走只读查询契约或已有版本确认机制的配置投影。
- 订阅清单登记在消费模块，每条登记只含供方事件（含版本）、目标投影、服务视图三要素；新增订阅与投影同 PR 登记，删视图同删订阅；供方不维护消费名单。
- 架构测试守住三类孤儿：有订阅无投影、有投影无订阅、有投影无端点使用；在订阅与投影机制首次落地时建立。

## 模块归属账本

| 模块 | 应用架构归属 | 拥有 | 不拥有 |
|------|--------------|------|--------|
| DeviceAssets | A1 设备资产与接入（配置面） | 设备档案、生产组织（工厂—车间—产线—工位）与设备归属产线的关系（带有效期）；点位与状态映射；适配器与协议契约元数据；网关注册与配置版本、下发回滚、心跳补传运维台账；理论周期与理论节拍 | 报文与状态判定；配置版本统一机制 |
| RealtimeMonitoring | A2 实时监控与响应 | 五态、防抖、离线、状态事件与停机区间派生、报警、规则与虚拟标签；班次模板、日历模板、班次与停机原因码（共享参考） | 设备档案与点位映射；采集运行时；班次与原因码的业务消费 |
| ProductionCoordination | A3 生产协同 | 执行事件（标来源）、开工快照与最小执行上下文 | 工单、工艺路线、报工等生产主数据（以外部系统为权威，不复制）；指标口径；停机区间派生 |
| PerformanceAnalytics | A4 绩效分析 | 指标口径与 OEE 计算；重算编排与口径追溯 | 重算任务执行、数据质量、时序与事件存证；生产主数据（不复制） |
| PlatformGovernance | A5 平台治理 | 账号、认证鉴权与数据范围判定（只引用生产组织）；统一身份源来的行政组织与人员映射（不参与鉴权）；配置版本、发布回滚、留痕与站点配置包统一机制 | 生产组织本身；配置内容与校验 |
| IntegrationEdge | A6 接入与边缘 | 平台侧北向接入管道；外部系统集成适配（MES/ERP/质量/身份同步等，只翻译与重试降级，不承载业务规则） | 网关采集运行时（属于 `gateway/` 的 Go 组件，不在后端）；状态判定与业务台账 |
| PlatformSupport | A7 平台支撑 | 重算任务执行、数据质量、时序与事件存证；只提供技术性存储与执行 | 业务规则与指标口径 |

- 配置面、运行面、判定面三分：配置面归 DeviceAssets，运行面（平台侧北向接入与外部集成）归 IntegrationEdge，判定面（五态、防抖、离线、停机区间派生、报警、规则与虚拟标签）归 RealtimeMonitoring；设备资产模块不碰报文，边缘模块不判状态也不建业务台账，网关采集运行时不在后端。
- 班次模板、日历模板、班次与停机原因码归 RealtimeMonitoring 作为共享参考，ProductionCoordination 与 PerformanceAnalytics 只消费。
- 生产组织（工厂—车间—产线—工位）与设备归属产线的关系归 DeviceAssets；数据范围判定以及统一身份源来的行政组织与人员映射归 PlatformGovernance，只引用生产组织不拥有生产组织，行政组织不参与鉴权。
- 机制与内容分家：配置版本、发布回滚、留痕与站点配置包的统一机制归 PlatformGovernance，配置内容与校验留在各自拥有模块；重算编排与口径追溯归 PerformanceAnalytics，重算任务执行、数据质量、时序与事件存证归 PlatformSupport，支撑模块只提供技术性存储与执行，不持业务规则与指标口径；生产主数据（工单、工艺路线、报工）以外部系统为权威，ProductionCoordination 只存标来源的执行事件、快照与最小执行上下文，PerformanceAnalytics 不复制主数据。
- A8 控制与程序包一期不建模块，也不塞进现有模块，触发时以新模块落地。
- 新能力归属判定顺序：先查应用服务目录（按业务能力列出的服务与归属条目）有无对应服务行；没有则按五问裁定——配置事实归拥有者、运行时执行归执行者、判定归判定模块、指标口径归 PerformanceAnalytics、纯机制归治理或支撑；一个业务事实只允许一个 owner，跨面能力拆给不同模块；仍定不了的先补归属条目（拥有什么、不拥有什么）再写代码。
- 归属账本以产品中性形式写入仓库规约。

## 对外契约

对外的 REST/JSON、`/api/v1`、成功与失败形状、状态映射、版本与分页规则以 [ADR-0019](../adr/0019-http-contract-and-error-shape.md) 为准；实现入口是 `WeWant.Iot.Framework.Http`，生产宿主与测试宿主共用同一条管道。新增端点必须复用该管道，不自定义 JSON 或错误形状，也不使用成功信封。

- Problem 契约由 `Http` 的 `Problems` 内部 module 以一张闭合声明表同源派生运行时 ProblemDetails 形状与 OpenAPI schema、失败响应组件与描述；模块只经返回 `IResult` 的出口返回失败（`ToResponse`、`ToCreatedResponse` 与 `Error.ToProblemResult`），不构造 `ProblemDetails` 对象、不引用 `ErrorMapper`，需要响应头的端点先设置响应头再返回结果。
- 框架自产的路由级失败（未匹配路由或约束不匹配 404、方法不允许 405、媒体类型不支持 415）、请求体解析失败 400 与请求体过大 413 在认证之前或统一异常出口写成同一 Problem 形状，开发与生产环境一致；匿名请求的方法不允许与媒体类型不支持不被认证折成 401。错误响应字段、标题与需要 `Retry-After` 或 `no-store` 的端点行为保持既有约定。
- OpenAPI 失败响应逐操作按操作结构派生：500 与 405 挂在所有操作，401/403 只挂在非匿名操作，413/415 只挂在带请求体的操作；端点特有的业务失败状态（400 校验、404、409、429、503 等）在端点映射处用 `.ProducesProblem(status)` 声明，描述与组件取自闭合声明表；声明的状态不在声明表时文档生成失败。

## 错误码

错误码格式 `<小写模块>.<kebab 场景>`：小写英文、永不复用、永不本地化与不随意改语义；`platform` 是框架与平台治理共用的保留前缀，其余前缀由单个模块独占。错误码的唯一事实源是代码声明表：框架在 `PlatformProblemCodes` 保留平台码并在公共 HTTP 装配时把闭合声明表的平台码按 `platform` 前缀登记，各模块在所属功能的错误码声明文件（`*ProblemCodes.cs` 或 `*Errors.cs`）声明本模块场景码与登记元数据（码、前缀、英文说明、语义类别），由模块组合根 `RegisterServices` 经 `AddProblemCodes` 登记；`Error.Code` 为类型化 `ErrorCode`，模块写不出未声明的错误码。可机读清单是 `backend/openapi/v1.json` 中 `ProblemDetails.code` 的全量已注册码排序枚举，生成客户端据此得到联合类型；本规约不维护手写错误码表（[ADR-0032](../adr/0032-error-code-contract-and-failure-presentation.md)）。

- 注册表装配与校验：`ProblemCodeRegistry` 汇总框架平台码与各模块按前缀登记的声明，在全部模块装配完成后（`UsePlatformHttp` 阶段）构建校验；格式非法、全局重复码、前缀归属冲突（`platform` 外同一前缀只能有一次登记）、元数据缺失或同码语义类别冲突任一失败即宿主启动失败（含测试宿主）。运行时写出 Problem 前再校验码已注册且语义类别一致；架构与静态约束校验 `ErrorCode` 仅在声明文件定义、模块声明的码均由本模块组合根登记、前缀归属与 Framework 公开面账本。
- 准入规则：纯字段格式、必填与类型校验走 `platform.validation-failed` 加字段 `errors`，不按字段或规则造码；字段消息为英文、面向集成方，界面只按字段键定位、不展示后端英文消息。领域规则拒绝且界面需要不同文案或定位（如密码策略、当前密码错误）可建场景码，并在 400 响应补字段 `errors` 键（字段名为契约字段名）。协议级/框架级失败共用平台码；403/401/429 使用平台通用码；404/409 使用模块语义码（用户文案与资源相关）；503 在首个实现场景时由平台补 `platform.unavailable`，不预占未实现码。同一客户端处理语义的变体不造新码，细节写英文 `detail`。
- 平台级共用码边界：请求体解析失败 `platform.malformed-request` 与带字段级 `errors` 的 `platform.validation-failed` 分开；授权拒绝兜底 `platform.forbidden` 与 `platform.password-change-required` 分开；路由级失败共用 `platform.request-rejected`，由 HTTP 状态区分未匹配路由或约束不匹配 404、方法不允许 405、请求体过大 413、媒体类型不支持 415；`platform.unauthenticated` 只在 `PlatformProblemCodes` 定义，平台治理模块直接引用同一常量；`platform.too-many-attempts` 保持登录限流语义，非登录通用限流另立平台码。
- 稳定与变更：同一 `code` 语义不变、永不复用；改名或删除是显式破坏性契约变更，须有充分理由、评审记录与对外说明；未发布前可经评审清理，发布后按 [ADR-0019](../adr/0019-http-contract-and-error-shape.md) 的破坏性变更流程（升主版本或新 ADR）处理，并同步契约产物、前端文案与文档。
- 存量整理：`platform.password-blocked` 已改名 `platform.password-too-weak`（后端常量、契约枚举、前端文案、测试与文档同步）；五个密码策略类码（当前密码错误、过短、过长、过弱、与当前相同）保留为领域规则码并携带 `errors` 字段键。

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
| `Platform:Http:TrustedProxies` | 否 | 可信入口代理 IP 地址列表（如 `Platform:Http:TrustedProxies:0`）；只有这些来源的 `X-Forwarded-Proto` 与 `X-Forwarded-Host` 生效，空集合不启用转发头处理，非法地址启动失败 |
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

- 业务端点默认要求认证、健康检查与认证入口（登录、刷新、登出）显式匿名是对外契约承诺；认证方案、Bearer handler、claims 与主体声明、令牌校验、强制改密授权要求与放行元数据、默认与回退授权策略与 401/403 Problem 响应归 PlatformGovernance 并随其组合入口注册（[ADR-0028](../adr/0028-framework-responsibility-and-public-surface.md)）；Framework 只保留通用 HTTP 契约、认证授权中间件接线与通用 `bearerAuth` 方案，管道不放占位策略。认证账号模型、本地登录、令牌与 Cookie、强制改密与认证端点约定见 [ADR-0025](../adr/0025-authentication-and-sessions.md)。
- 授权拒绝写出授权要求自带的 `Error`；强制改密要求携带 `platform.password-change-required`，其余拒绝回退授权拒绝兜底平台码。
- 跨域只认配置白名单；HSTS 只在生产启用；请求体上限走 Kestrel 配置。
- 反向代理转发头只信任 `Platform:Http:TrustedProxies` 配置的入口代理地址，且只采信 `X-Forwarded-Proto` 与 `X-Forwarded-Host`；未配置可信代理时不启用转发头处理，非可信来源的伪造转发头不改变请求协议、主机或安全判定（[ADR-0030](../adr/0030-deployment-baseline.md)）。
- 错误响应不含堆栈、内部异常消息或敏感字段；未预期异常统一映射为 500。
- 登录端点按（来源 IP，归一化登录名）每分钟 10 次与来源 IP 每分钟 30 次限速，超限返回 429 ProblemDetails（`platform.too-many-attempts`）并带 `Retry-After`；账号级连续失败退避与本地凭据停用按 [ADR-0025](../adr/0025-authentication-and-sessions.md) 持久化。

## 代码约定

- 稳定代码：封闭代码集在领域枚举成员上一处声明，持久化检查约束取值与 HTTP wire 代码由同一解析派生，缺标注、重复代码或非法字符在解析时失败，不退化为成员名；Framework 的枚举 JSON 转换与 OpenAPI schema 读同一解析，不另设枚举 wire 名机制。开放词表字符串列的数据库约定见 [database.md](database.md#类型)。
- 注释克制：能从代码本身读出的信息不写注释，注释只承载意图、约束与非显然的因果。公开成员不强制 XML 注释：强制需要 `GenerateDocumentationFile` 与大量补注释，会把注释从信息变成噪声，因此不开启，CS1591 不纳入零警告策略。
- 注释写终态：不写「本切片」「本期」「后续切片」等进度语；注释描述长期成立的意图、约束与非显然因果，行为改动时同步更新。
- 结构迁移与端口取消同步改写旧术语：合并项目、调整目录或删除端口后，搜索旧项目后缀、旧目录名与旧端口/角色名，更新生产源码注释与规约，不留与终态不符的描述。
- 文档摘要统一三行：`<summary>`、正文与 `</summary>` 各占一行，单行写法由后端门拦截。
- 扩展类命名：生产程序集中含扩展方法的静态类以 `Extensions` 结尾，文件名与类型名一致，由架构测试强制。
- 映射类不混扩展语法：扩展方法只用于把已有类型接入平台管道；纯映射与转换用静态方法。
- 注释描述真实因果：不复述签名，不写与实现不符的断言。站点身份与模块静态配置在启动阶段校验失败；依赖运行时状态的引导管理员配置在启动任务中校验并让宿主启动失败。
- 测试失败信息与谓词一一对应：声称白名单就枚举白名单，谓词收紧或放宽时同步修改消息。

## 测试与强制约束

- 后端门是 `pnpm check:backend`：文档摘要格式检查、锁定模式还原、构建与测试整个解决方案；警告即错误。
- 架构测试（`backend/tests/WeWant.Iot.ArchitectureTests`）强制：内核只依赖 BCL；Framework 不引用业务模块与宿主，公开面属于显式公开类型账本，Framework 内目录与子命名空间依赖单向、无跨目录循环；模块之间不得引用主程序集，只按允许方向引用供方 `Contracts`；模块内 `Domain` 不依赖 EF Core、Npgsql 与 ASP.NET Core；命名空间分层方向与端点不直接依赖 DbContext、领域实体；模块公开面仅 `IModule` 实现与 `Contracts`，`Contracts` 不含业务逻辑、持久化与 ASP.NET Core 类型；迁移只存在于 `Persistence`；物理模块目录、解决方案、构建输出、`IModule` 声明与 `ModuleCatalog` 一一对应；模块与 Framework 生产源码目录与声明命名空间逐级一致；含密码、令牌、密钥、凭据等敏感字段的 record 不得依赖编译器生成的 `ToString`（须改为 class 或显式覆盖）；切片目录与命名规则；宿主不依赖模块内部命名空间；扩展类命名；跨模块订阅与投影的三类孤儿检查随机制落地建立。架构测试可按程序集名发现模块，仅用于覆盖校验，不参与宿主装配。
- 架构测试按已文档化的允许终态编写（按需 `Contracts`、空模块、单文件用例等），不只匹配当前目录快照；判定优先依据类型与依赖语义而非当前命名后缀；每条变异演练逐一核对失败信息来自目标断言，分层断言不得用测试类整体失败代替目标路径变红。
- 禁用 API 由 `Microsoft.CodeAnalysis.BannedApiAnalyzers` 在构建期拦截，清单以 `backend/BannedSymbols.txt` 为准：本地/系统时间、`Task.Result`、`Task.Wait` 与 `Guid.NewGuid`。替代：时间注入 `TimeProvider`，异步用 `await`，标识由平台标识契约生成。测试同样受清单约束，固定输入用常量或可控时钟。
- 契约测试跑在只注册测试端点的测试宿主上，复用生产管道，测试宿主只覆盖框架通用 HTTP 契约与匿名端点，不伪造令牌认证器；生产认证管道、401/403、强制改密与放行元数据由平台治理模块测试与宿主测试覆盖；模块行为测试放 `backend/tests/WeWant.Iot.<模块>.Tests`，目录镜像模块能力与用例。
- 守卫与契约测试的期望值独立于生产实现：期望用固定字面量或声明清单，不用与被测实现同构的公式生成；变异生产实现必须让对应断言变红。
- 新增模块或依赖按 ticket 说明理由，依赖锁文件随同提交。

## 术语对齐

- 设备状态只用术语表的**五态**（运行、待机、故障、离线、未知）；**离线**是数据质量问题，不计入停机或性能损失。
- **停机区间**只由**状态事件**派生；**停机上报**补充原因，不改变区间起止。
- OEE 只用**时间稼动率**×**性能效率**×**质量合格率**；质量默认**首次通过（FPY）**，**最终良品率**不能替代质量因子。
- 时间口径用**事件时刻**、**接收时刻**、**生产日**、**班次净时长**等术语表词条，不另立说法。

## 关联决定

- [ADR-0012：模块边界与拆分策略](../adr/0012-module-boundaries-and-split.md)
- [ADR-0019：客户端 HTTP 契约与错误形状](../adr/0019-http-contract-and-error-shape.md)
- [ADR-0020：标识与时间](../adr/0020-identity-and-time.md)
- [ADR-0021：后端工程结构与装配](../adr/0021-backend-structure-and-assembly.md)
- [ADR-0025：认证与会话](../adr/0025-authentication-and-sessions.md)
- [ADR-0026：后端工程结构：单项目模块、能力用例切片与跨模块契约边](../adr/0026-backend-module-and-use-case-slices.md)
- [ADR-0027：内核定位与准入：零框架依赖的跨层契约与词表元数据](../adr/0027-kernel-admission-criteria.md)
- [ADR-0028：公共技术层职责与公开面：认证管道归平台治理、Problem 契约同源、公开类型账本与目录按关注点拆分](../adr/0028-framework-responsibility-and-public-surface.md)
- [ADR-0032：错误码契约与统一失败呈现](../adr/0032-error-code-contract-and-failure-presentation.md)
