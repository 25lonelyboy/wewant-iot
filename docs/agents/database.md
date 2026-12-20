# 数据库规范

本文件规定后端持久化的默认约定：schema、命名、标识与维度列、类型、删除语义、并发、迁移、审计与真库测试。技术选型、首套 schema 与认证表模型见 [ADR-0025](../adr/0025-authentication-and-sessions.md)；模块边界见 [ADR-0012](../adr/0012-module-boundaries-and-split.md)；工程结构见 [ADR-0026](../adr/0026-backend-module-and-use-case-slices.md)；租户与工厂维度见 [ADR-0017](../adr/0017-tenant-factory-dimensions.md)；标识与时间见 [ADR-0020](../adr/0020-identity-and-time.md)；模块映射与分层见 [backend.md](backend.md)。领域术语以 [GLOSSARY.md](../../GLOSSARY.md) 为准。

## Schema 与迁移归属

- 每个业务模块独占一个 snake_case schema，由模块名转写（如 PlatformGovernance 独占 `platform_governance`）；schema 与 DbContext 名称随模块首个持久化切片登记，不预建空壳。
- 一个模块一个 DbContext、一套迁移，迁移只放在该模块的 `Persistence` 目录内；模块内分层与依赖方向见 [backend.md](backend.md)；`Contracts` 不含持久化类型。
- 跨模块不共享表、不建跨 schema 外键、不做跨 schema join，只传 ID 或经供方只读查询契约读取（契约规则见 [backend.md](backend.md#跨模块交互)）。
- 首次落库选 PostgreSQL + EF Core/Npgsql；连接串用 `ConnectionStrings:Platform`。连接串与密钥类配置经环境变量或部署密钥注入，不在仓库提交值、不进入日志。迁移随代码提交并在启动时于 PostgreSQL advisory lock 保护下应用，失败即启动失败；`Platform:Persistence:ApplyMigrationsOnStartup` 允许部署改为外部执行迁移。
- 不预建通用存储抽象；出现第二个消费者时按 [backend.md](backend.md) 的公共技术层准入上移，并在 PR 说明两个消费者。

### 首套 schema：PlatformGovernance

PlatformGovernance 独占 `platform_governance` schema，一个 `PlatformGovernanceDbContext` 与一套迁移；表为 `accounts`、`local_credentials`、`auth_sessions`、`refresh_tokens`、`change_audits`、`security_events`。账号、本地凭据、会话与 refresh 令牌为租户级表，不带 `factory_id`；`change_audits` 与 `security_events` 为只追加审计表。

## 命名

- 表名用复数 snake_case；列名单数 snake_case。
- 约束与索引显式命名并带前缀：主键 `pk_<table>`、外键 `fk_<table>_<column>`、唯一约束 `uq_<table>_<columns>`、检查约束 `ck_<table>_<column>`、索引 `ix_<table>_<columns>`；名称在模型配置中显式声明，不依赖框架或数据库自动生成名。
- 唯一约束与常用索引包含租户或工厂维度时以前两者打头：租户级表以 `tenant_id` 开头，工厂域表以 `tenant_id, factory_id` 开头。

## 标识、租户与工厂列

- 每张表有 `uuid` 主键，由应用经平台标识契约生成 UUIDv7；禁用 `Guid.NewGuid` 与数据库生成键（自增、序列、默认 uuid 函数）。
- 租户级表必有 `tenant_id NOT NULL`；工厂域表再加 `factory_id NOT NULL`。不允许用 NULL 表示全局记录，不引入跨租户快捷路径。
- 业务编码等不可变自然键按领域需要另设唯一约束，不替代代理主键（[ADR-0020](../adr/0020-identity-and-time.md)）。

## 类型

- 时刻列用 `timestamptz`，以 UTC 存储并由应用经 `TimeProvider` 写入；不用数据库默认当前时间，不用无时区时间类型表达时刻。
- 日期列用 `date`；墙钟时间用 `time` 并配合 IANA 时区列表达重复口径；区间一律半开（[ADR-0020](../adr/0020-identity-and-time.md)）。
- 封闭代码枚举列：存稳定英文代码字符串，检查约束取值由领域枚举成员上的稳定代码声明派生，与 HTTP wire 代码同源（见 [backend.md](backend.md#代码约定)）；不用 PostgreSQL 原生 enum，不用整数编码。
- 追加开放的词表列：存稳定代码字符串，不加检查约束、不做 EF 枚举转换；新增取值不需要迁移，旧实例读到新代码不会失败，实际入库取值由持久化字面量契约测试钉住。
- 精确数值用 `numeric`；不用浮点表达货币、计数等精确值。
- `jsonb` 仅用于无固定结构的载荷；有固定字段的数据用列建模。

## 外键、删除与并发

- 外键默认 `ON DELETE RESTRICT`，业务数据不级联删除；确有技术性级联必要的关联也须评审并在模型测试中登记。
- 默认不设通用软删标记（如 `is_deleted`、`deleted_at`）；业务退出用显式状态（如 `status` 与停用、关闭时刻），技术性过期记录（过期会话、过期令牌等）按保留窗口硬删。
- 软删例外必须走评审：PR 说明为何显式状态与硬删不能满足、查询过滤范围、唯一约束与索引如何与软删列配合、保留窗口与清理计划、审计与恢复方式；评审同意后才加列，并在模块模型约定中登记例外。不得以“方便恢复”作为默认理由。
- 并发控制默认用行版本；PostgreSQL 以系统列 `xmin` 作为并发令牌，不另建人工版本列。

## 迁移与数据库边界

- 迁移只追加，不改写已合入的迁移文件；迁移与模型变更同 PR 提交，模型与迁移的漂移必须由后端门 `pnpm check:backend` 拦截，模型变更未生成对应迁移即失败。
- 破坏性变更走扩展—回填—收缩：先加新结构并回填，再切换读写，最后在后续迁移移除旧结构；不在同一迁移中一步破坏旧数据。
- 禁止业务逻辑进入触发器、存储过程与视图；数据库只承担存储与完整性约束（主键、唯一约束、外键、检查约束、索引），业务规则留在应用层。
- 原始 SQL 只在模块的 `Persistence` 或持久化适配器内出现，且必须参数化，禁止拼接与插值；`Domain`、`Features`、端点与 `Contracts` 不写 SQL；每处原始 SQL 在 PR 说明原因与参数化方式。

## 审计

- 每个模块的变更审计与安全事件各自使用只追加表，与业务写入同事务；审计行只插入，不提供更新或删除路径；确需纠错时追加更正记录并保留原记录，不修改原行；审计表不设通用软删标记。
- 账号创建、显示名修改、账号停用与启用、凭据设置与修改、会话吊销等主数据与凭据写入必须产生变更审计并与业务写入同事务；登录成功与失败、限流退避、凭据停用、改密、登出、令牌轮换与令牌重放检测等认证安全动作写安全事件。
- 引导管理员创建时，同一事务写账号与本地凭据创建的变更审计（创建事件全量初始字段，密码只记脱敏标记）以及 `source` 为 `bootstrap` 的安全事件。
- 主数据表不默认带操作人列（如 `created_by`、`updated_by`）；操作者由变更审计记录。业务语义上确属事实的操作人字段（如**执行事件**的操作人）按领域定义保留。
- 变更审计以字段级前后差异为主：`changes` 为按稳定领域字段名索引的 `jsonb`，只记变更字段，字段值为 `{ "before": <值或 null>, "after": <值或 null> }`；创建事件记录全量初始字段（`before` 为 `null`）；复杂字段按整列记前后值；不存整行快照。需要“任意时点完整快照”的对象走领域版本化，不放大审计表。
- 敏感字段（密码、密码哈希、令牌、密钥、凭据）在 `changes` 中不存值，只记脱敏标记或语义动作，例如 `{ "<field>": { "masked": true } }` 或 `{ "<field>": { "action": "password-changed" } }`；审计、日志与响应中都不出现敏感值。
- 变更审计与安全事件分表；跨模块集成事件走独立 outbox，不与审计混表。
- 变更审计表至少包含以下列：`id`、`tenant_id`、`occurred_at`、`actor_account_id`（系统动作可为空或固定系统标识）、`object_type`、`object_id`、`action`、`changes`；工厂域对象所在模块的审计表另含 `factory_id NOT NULL`。安全事件表至少包含：`id`、`tenant_id`、`occurred_at`、`event_type`、`outcome`、`account_id`（可为空）、`source`、`detail`（不含敏感值的结构化原因或元数据，可为空）。具体表名随首套 schema 登记，列语义与上述一致。
- 审计查询索引按对象历史（对象类型、对象 ID、时刻）、全局时间线与操作者维度先建；审计查询 API 与界面后置。

## 机器约束与真库测试

- 每个持久化模块必须交付 EF 模型约定测试（首套在 `WeWant.Iot.PlatformGovernance.Tests`），断言：表都在本模块 schema；表、列、约束与索引命名符合本规范；主键为 `uuid`；租户列与工厂域工厂列非空；时刻列为 `timestamptz`；枚举列为字符串类型；无跨 schema 外键；审计表列齐全。
- 架构测试必须覆盖：模块内 `Domain` 不依赖 EF Core、Npgsql 与 ASP.NET Core，`Persistence` 与 `Adapters` 不依赖具体用例；迁移只存在于模块 `Persistence`；`Contracts` 不含持久化类型；公共技术层不引用业务模块；宿主不依赖模块内部命名空间。其余结构规则见 [backend.md](backend.md#测试与强制约束)。
- 持久化与迁移测试必须使用 Testcontainers 真实 PostgreSQL，不用内存数据库或 SQLite 替代；覆盖迁移应用、引导幂等、失败分支与真实约束行为。测试固定输入用常量与可控 `TimeProvider`，不等待真实时间，不为测试降低生产安全默认参数；Testcontainers 真库测试纳入 `pnpm check:backend`，本机与 CI 须提供 Docker。
- 新模块首个持久化切片必须同时交付：schema 与 DbContext、迁移、EF 模型约定测试、真库测试，并保持架构边界测试绿色。
