# AGENTS.md

wewant-iot 是一个产品化的工业物联网（IIoT）平台仓库：设备接入、状态与生产数据、OEE 等指标口径、北向接入。代码由人和 Agent 共同维护，公开仓库、MIT 许可（[ADR-0018](docs/adr/0018-public-repository-and-mit-license.md)）。领域术语以 [GLOSSARY.md](GLOSSARY.md) 为准，难以回退的决定记录在 [docs/adr/](docs/adr/)。

## 目录布局

顶层按端扁平划分，跨端共享包集中在 `packages/`：

- `backend/` — .NET 后端宿主：解决方案、内核、公共技术层、模块与宿主；规约见 [docs/agents/backend.md](docs/agents/backend.md)
- `web/` — Vue 3 + TypeScript Web 管理端：装配层、功能层、共享层；规约见 [docs/agents/web.md](docs/agents/web.md)
- `gateway/` — Go 边缘网关与模拟器，同一模块共享设备模型
- `deploy/` — 跨端部署编排：Compose 定义与 `.env.example` 配置模板
- `packages/` — 跨端工作区包：`api-client` 提供契约类型与共享 HTTP 客户端，源码直引、不依赖 Vue
- `docs/` — ADR 与 Agent 规约专题文档
- `tools/` — 环境自检与质量门脚本

技术栈与模块边界见 [ADR-0011](docs/adr/0011-tech-stack.md)、[ADR-0012](docs/adr/0012-module-boundaries-and-split.md)。

## 命令入口

```bash
pnpm install        # 安装依赖并自动装好本地钩子
pnpm check:env      # 环境自检：Node / pnpm / .NET / Go 版本与钉住值一致
pnpm check:content  # 内容门：文本卫生、相对链接、ADR 元数据、机器事实对码
pnpm check:backend  # 后端门：文档摘要格式、还原、构建与测试后端解决方案（含架构测试与禁用 API），零警告
pnpm check:contract # 契约门：重新生成 OpenAPI 文档与契约类型并与提交物对码，漂移即失败
pnpm check:deploy   # 部署验收冒烟：构建镜像、隔离启动 Compose 栈并验证入口与认证闭环，结束时清理（需要 Docker）
pnpm check:e2e      # 端到端门：隔离启动产品同源 HTTPS 入口并运行 Playwright Chromium 用例（需要 Docker 与 Chromium）
pnpm check:gateway  # 网关门：lint、构建、竞态与禁缓存的测试、漏洞扫描
pnpm check:web      # 前端门：类型检查、lint、单测与构建 Web
```

细节与版本钉住见 [docs/agents/toolchain.md](docs/agents/toolchain.md)。

## 八条硬规则

1. **分支与合并纪律**：每个改动经主题分支与 PR 进主干，合并由人完成；历史只追加不改写，钩子保持生效（[collaboration.md](docs/agents/collaboration.md)）。
2. **决定变更走替代**：改变已接受的决定时新增 ADR 标记替代，既有结论保持原文（[doc-discipline.md](docs/agents/doc-discipline.md)）。
3. **仓库只放产品级内容**：客户名称、现场数据、商务资料与外部文档代号留在仓库外（[doc-discipline.md](docs/agents/doc-discipline.md)）。
4. **文档只写终态与理由**：行为描述指向配置与命令本身，不复述实现。
5. **范围以 ticket 为准**：范围外问题记 issue 后回到本切片（[collaboration.md](docs/agents/collaboration.md)）。
6. **新增依赖与文件先在 ticket 说明理由**（[definition-of-done.md](docs/agents/definition-of-done.md)）。
7. **术语以术语表为准**：使用 [GLOSSARY.md](GLOSSARY.md) 收录的词。
8. **协作记录只含可公开信息**：密钥与内网地址由本地配置承载，日志、issue、PR 同样遵守（[doc-discipline.md](docs/agents/doc-discipline.md)）。

## 专题文档索引

- [docs/agents/collaboration.md](docs/agents/collaboration.md) — 协作流：远端 `25lonelyboy/wewant-iot`、分支命名、PR 流程与模板、合并策略、禁止事项
- [docs/agents/definition-of-done.md](docs/agents/definition-of-done.md) — DoD 七条：每个 PR 的最低门槛
- [docs/agents/doc-discipline.md](docs/agents/doc-discipline.md) — 文档纪律：三类文档、归属、薄壳、引用、语言策略、内容红线
- [docs/agents/toolchain.md](docs/agents/toolchain.md) — 工具链：版本钉住、命令、钩子、CI、提交规范
- [docs/agents/issue-tracker.md](docs/agents/issue-tracker.md) — issue、spec 与 backlog 口径
- [docs/agents/triage-labels.md](docs/agents/triage-labels.md) — triage 标签词汇
- [docs/agents/domain.md](docs/agents/domain.md) — 领域文档的消费方式
- [docs/agents/backend.md](docs/agents/backend.md) — 后端规约：单项目模块、切片与跨模块规则、读模型、归属账本、契约、配置与强制约束
- [docs/agents/database.md](docs/agents/database.md) — 数据库规范：schema 与迁移归属、命名、标识与维度列、类型、删除与并发、迁移、审计差异与真库测试
- [docs/agents/web.md](docs/agents/web.md) — 前端规约：三层目录与放置决策树、数据获取、实时信封、契约类型、日志、测试门槛与浏览器端到端测试
- [docs/agents/gateway.md](docs/agents/gateway.md) — 网关规约：目录职责、依赖方向、装配、配置键、可观测面与测试门槛
- [docs/agents/deployment.md](docs/agents/deployment.md) — 生产部署实施指南：部署基线拓扑与端口、入口与证书、配置与密钥、首次启动与引导管理员、部署验收与定时检查、备份与恢复、升级与回退、排障与日志、OTel 兼容
