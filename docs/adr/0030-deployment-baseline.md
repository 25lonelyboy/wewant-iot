---
status: accepted
date: 2026-12-27
---

# 部署基线：单节点 Docker Compose 产品运行栈与部署约束

**部署基线**（术语见 [GLOSSARY.md](../../GLOSSARY.md)）采用 Docker Compose 形态，把 Web、API 与 PostgreSQL 按产品形态编排：Web 镜像最终阶段基于 Nginx 提供静态资源，同时作为唯一对外同源 HTTPS 入口，终止 TLS 并把 `/api` 与 `/health` 反向代理到 API；API 镜像承载 .NET 宿主，仅在内部网络；PostgreSQL 使用 `postgres:17-alpine` 并以命名卷持久化。基线只包含 Web、API 与 PostgreSQL；时序库、Redis、MQTT broker、网关与模拟器作为独立能力，各自以加法接入同一编排，基线不预建空壳服务或占位中间件。理由：先让可交付的单节点运行面成立，避免提前引入没有对应能力的运维面，加法接入不改变已有拓扑与配置。

## 与 ADR-0013 的关系

本 ADR 细化 [ADR-0013](0013-delivery-and-deployment.md) 的 Docker Compose 形态，并替代其中两处表述：一是「开发阶段统一用 Docker Compose」，日常开发使用本机工具链（Vite、dotnet，Compose 可选只起 PostgreSQL），Compose 承担产品运行栈、部署验收与端到端测试复用；二是「Compose 先含时序库」（ADR-0013 将时序库列入 Compose 组件清单），时序库与其他中间件随所属能力以加法接入。ADR-0013 原文不改，其余条款继续有效：双形态交付方向、两种形态共用同一套代码与版本号、同一份配置模型、同一套数据库迁移与升级回滚口径、单节点但按可水平扩展设计、不让应用依赖 Compose 专有假设。

交付形态为 Docker Compose（联调、集成测试、演示与标准交付共用）；原生安装形态不在本基线内，由独立 ADR 决定。配置键、数据库迁移与升级方式保持运行时中立，不写死 Compose 专有假设，使两种形态共用同一套配置与升级口径。

目标环境限定为单机 Linux x86_64 + Docker Engine + Compose v2，开发机 Docker Desktop 按同构环境对待。理由：单节点编排无需集群调度面，Linux x86_64 与 Compose v2 是交付现场最稳定的公共基线；同时不把特定网络拓扑或硬件架构写死进部署定义。

## 入口、TLS 与网络

- 单一同源 HTTPS 入口：Web 静态资源、`/api` 与 `/health` 同源于该入口，HTTPS 在入口终止；API 仅在内部网络、不发布端口；入口 HTTPS 是唯一对外发布的端口。不单设独立边缘代理容器，由 Web 的 Nginx 承担静态资源、TLS 终止与反向代理；需要 ACME 或多服务路由时重新评估。
- 证书与私钥由部署实施方提供并只读挂载到入口容器；仓库不提交证书或私钥，不假设 ACME 自动签发。本地与测试使用文档化命令生成自签证书并放在未跟踪目录。
- 后端只信任来自入口代理的转发头（`X-Forwarded-Proto`、`Host`），保持 `__Secure-wewant_refresh` Cookie、refresh/logout 的 Origin 同源校验与 HSTS 在代理后成立；不放宽 CORS 白名单与 Cookie 属性（[ADR-0025](0025-authentication-and-sessions.md)）。
- 端口默认值：入口发布 HTTPS 端口（默认 443，可经 `.env` 覆盖）；PostgreSQL 默认仅回环发布 `127.0.0.1:5432`，供部署机本机第三方工具查看；实际部署按现场网络策略调整，文档写明默认值与调整方式，不把特定网络拓扑当成假设。

## 配置与密钥

- 单个未跟踪的 `.env`（权限 600）由部署方填写全部站点值与密钥，经 Compose `env_file` 注入；仓库只提供同结构的 `.env.example`，逐项说明键名、必填/可选、格式与获取方式，不含真实值。不引入 Compose secrets 文件挂载与入口转换脚本。
- 后端沿用现有环境变量配置键与「缺失或非法即启动失败」语义。引导管理员配置仅在空库首次启动生效，创建首个账号后从部署环境移除（[ADR-0025](0025-authentication-and-sessions.md)）。
- 应用配置键的权威清单在后端配置表与配置源，部署文档只承载部署侧操作口径并引用，不复制第二份口径。仓库与部署产物不内嵌真实租户或工厂 UUID、域名、内网地址、证书与密钥（[ADR-0018](0018-public-repository-and-mit-license.md)）。

## 镜像、布局与命名

- 跨端部署编排集中在 `deploy/compose/`（`compose.yaml`、`.env.example` 等）；后端与 Web 的 Dockerfile 与 `.dockerignore` 跟随所属端放在 `backend/`、`web/`。
- 镜像多阶段构建：依赖锁定还原（NuGet 锁定模式、pnpm frozen-lockfile）；运行镜像非 root；API 镜像带 tzdata 以支持 IANA 工厂时区（[ADR-0020](0020-identity-and-time.md)）；Web 最终镜像只含 Nginx 与静态产物，不含 Node 构建工具链。
- 自建镜像命名为 `wewant-iot/api` 与 `wewant-iot/web`；第三方镜像保留上游名称与版本标签，PostgreSQL 统一使用 `postgres:17-alpine`，与后端自动化测试、OpenAPI 导出保持同一标签。镜像仓库发布、版本标签规则、离线镜像包、镜像签名与 SBOM 随首个 release 或交付流程另行决定。
- 部署验收入口为 `pnpm check:deploy`（脚本位于 `tools/`），不引入 make 或 Taskfile；命令与 CI 作业清单的机器事实归 `docs/agents/toolchain.md`，由对码检查与根 `package.json`、workflow 保持一致。

## 测试与中间件分工

后端自动化测试继续由 Testcontainers 按需起停所需中间件（PostgreSQL，以及 Redis、时序库、MQTT broker 等在各能力测试项目中接入），保持测试隔离、本机与 CI 自足，不与 Compose 常驻栈共享状态。Compose 始终面向产品运行栈，用于部署验收、联调、演示与端到端测试复用，不演变为测试专用基础设施；仅当镜像无法公开获取或需要验证真实交付形态时，以 Compose 或外部环境做可选验证。该分工在 Testcontainers 出现实际阻塞或两者的维护成本显著失衡时，通过新 ADR 复议修订。

## CI 部署检查

独立的部署检查 workflow 在每日固定 UTC 时间对主干运行完整部署流程（`pnpm check:deploy`），并支持手动触发（`workflow_dispatch`），作业名固定供文档引用。部署检查不纳入 PR 合并检查、必需状态检查或主干保护检查：完整镜像构建与整套栈冒烟的成本不适合阻塞每个 PR，每日检查足以发现依赖、镜像与编排漂移；失败保留可查记录并输出各容器日志。

## 数据库生命周期

- PostgreSQL 数据使用命名卷持久化，容器重启或重建不丢失数据。
- 迁移沿用启动时在 PostgreSQL advisory lock 下自动应用（`Platform:Persistence:ApplyMigrationsOnStartup` 默认 `true`）；升级流程为备份数据库并记录升级前镜像版本 → 更新镜像重启 → 启动时自动迁移、迁移失败即停止启动。
- 备份与恢复以文档化 `pg_dump`、`pg_restore` 步骤为准，不内置备份容器、定时备份或独立迁移作业。
- 只支持向前升级；回退方式为「恢复旧镜像 + 恢复升级前备份」；不提供自动回滚、新旧版本并行或保留已迁移数据的镜像降级。

## 运行保障与日志

- PostgreSQL 使用 `pg_isready` 健康检查；API 使用既有 `/health/live` 与 `/health/ready` 健康检查；服务启动顺序按健康状态推进；所有服务使用 `restart: unless-stopped`。
- 日志只写容器 stdout 的结构化 JSON，沿用现有日志作用域、UTC 时间戳与脱敏规则，不写容器内文件，不引入日志聚合或 collector；Compose 配置 json-file 日志轮转，默认 `max-size: 10m`、`max-file: 3`，可在 `.env` 覆盖。
- 日志保持单行结构化 JSON、UTC 时间戳与可解析的 `traceId`，保持 OTel 兼容：接入时采集容器 stdout，或为后端增加 OTLP 导出与可选 collector 服务，不改变部署基线与日志契约；基线不预建 collector。

## 部署文档归属

`docs/agents/deployment.md` 同时承载部署规约与生产部署实施步骤：组件与端口、入口与证书准备、`.env` 每个配置键的含义与填写方式、首次启动与引导管理员、部署验收、备份恢复、升级与回退、排障入口与日志查看、OTel 兼容说明。`AGENTS.md` 与 `README.md` 只加指针；应用配置键的权威清单仍归后端配置来源，部署文档引用而不复制。

## 复议条件

本 ADR 的决定按新证据通过新 ADR 复议修订，既有原文不改：

- 交付现场普遍不允许或不方便使用 Docker，或需要支持 ARM64、信创环境时，重新评估目标环境与交付形态。
- 单节点拓扑无法满足容量或可用性要求，或需要多节点、集群时，重新评估编排形态、数据库生命周期与运行保障。
- 中间件或新组件接入要求改变单一入口、证书供给或配置注入方式（例如 ACME、Compose secrets、独立边缘代理）时，以新 ADR 修订。
- Testcontainers 与 Compose 的测试分工出现实际阻塞，或部署漂移频发、需要把部署验证纳入 PR 合并门槛时，重新评估测试与 CI 边界。
- 镜像分发、版本标签或离线交付成为实际需求时，通过新 ADR 固定镜像命名之外的分发规则。

## 不做什么

- 不交付原生安装形态（.NET 自包含发布 + systemd、Web 静态资源由 Kestrel 或 Nginx 提供、关系库原生安装）与双形态对码。
- 不做镜像仓库发布、版本标签规则、离线镜像包、镜像签名与 SBOM。
- 不把时序库、Redis 热投影、MQTT broker、网关与模拟器纳入基线编排，不预建空壳服务或占位中间件。
- 不做浏览器端到端测试基础设施及其 CI 门禁；端到端测试复用同一产品部署栈。
- 不做 OTel collector、日志聚合、追踪导出与可观测性栈。
- 不做自动备份、定时备份、独立迁移作业、HA/多节点/集群、自动回滚与新旧版本并行。
- 不做 ARM64 与信创环境适配、ACME 自动签发证书。
- 不把部署检查纳入 PR 合并检查或必需状态检查；不引入 Compose secrets 文件挂载与入口转换脚本；不引入 make 或 Taskfile。
- 不在仓库出现真实站点值、域名、内网地址、证书与密钥，不让部署产物内嵌站点配置或密钥。

## 被否方案

- **单设独立边缘代理容器**：多一个组件与配置面，静态资源与入口代理分离；Web 的 Nginx 已同时承担两者，需要 ACME 或多服务路由时再评估。
- **API 或数据库直接对外发布端口**：扩大暴露面；入口只发布 HTTPS，API 仅在内部网络，数据库默认只发布回环供本机工具查看。
- **Compose secrets 文件挂载加转换脚本或多个配置源**：增加部署步骤并引入 Compose 专有假设；单个 600 权限 `.env` 经 `env_file` 注入足以满足单节点，并与运行时中立兼容。
- **内置 ACME 自动签发**：假设公网与 DNS 条件，且证书由部署方控制；入口只读挂载部署方提供的证书与私钥，本地与测试用自签证书。
- **把未实现的中间件预建进编排**：提前引入没有对应能力的空壳服务与运维面；中间件随所属能力以加法接入。
- **同时交付原生安装形态**：两条打包与验证链路拖慢基线收口；运行时中立的配置、迁移与升级口径保证原生形态可独立补充。
- **用 Compose 常驻栈替代 Testcontainers**：测试共享有状态栈，隔离性与本机、CI 自足性变差；Testcontainers 按需起停，Compose 面向产品运行栈。
- **把部署流程检查设为 PR 必需检查**：每次 PR 都承担镜像构建与整套栈冒烟成本；每日定时检查与手动触发发现漂移，不拖慢 PR。
- **内置备份/回滚容器、新旧版本并行或保留已迁移数据的镜像降级**：增加单节点不需要的运维复杂度；以文档化的 `pg_dump`、`pg_restore` 加旧镜像恢复作为回退路径。

## 影响

部署产物位置固定为 `deploy/compose/`、`backend/` 与 `web/` 的容器构建文件、`tools/` 下的部署验收脚本与 `docs/agents/deployment.md`；站点配置、证书与密钥始终由部署环境注入，仓库只保留字段模板与操作口径。HTTPS 入口与转发头是浏览器安全契约（`__Secure-` Cookie、Origin 同源校验、HSTS）成立的前提，反向代理配置错误会直接表现为认证失败或安全检查失败。数据库升级只支持向前升级并依赖升级前备份，回退必须同时恢复旧镜像与备份；部署基线组件增加时以加法接入同一编排，不改变现有入口、配置注入与数据卷归属。
