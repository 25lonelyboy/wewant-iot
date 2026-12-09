# AGENTS.md

wewant-iot 是一个产品化的工业物联网（IIoT）平台仓库：设备接入、状态与生产数据、OEE 等指标口径、北向接入。代码由人和 Agent 共同维护，公开仓库、MIT 许可（[ADR-0018](docs/adr/0018-public-repository-and-mit-license.md)）。领域术语以 [GLOSSARY.md](GLOSSARY.md) 为准，难以回退的决定记录在 [docs/adr/](docs/adr/)。

## 目录布局

顶层按端扁平划分，不引入额外的源码外层目录：

- `backend/` — .NET 后端宿主（骨架未落地）
- `frontend/` — Vue 3 + TypeScript 前端（骨架未落地）
- `gateway/` — Go 边缘网关与模拟器，同一模块共享设备模型（骨架未落地）
- `docs/` — ADR 与 Agent 规约专题文档
- `tools/` — 环境自检与内容门脚本

技术栈与模块边界见 [ADR-0011](docs/adr/0011-tech-stack.md)、[ADR-0012](docs/adr/0012-module-boundaries-and-split.md)。

## 命令入口

```bash
pnpm install        # 安装依赖并自动装好本地钩子
pnpm check:env      # 环境自检：Node / pnpm / .NET 版本，Go 只警告
pnpm check:content  # 内容门：文本卫生、相对链接、ADR 元数据
```

细节与版本钉住见 [docs/agents/toolchain.md](docs/agents/toolchain.md)。

## 八条硬规则

1. **分支与合并纪律**：不直推主干、不强推、不绕过钩子、不自行合并 PR、不启用自动合并（[collaboration.md](docs/agents/collaboration.md)）。
2. **不改已接受的决定**：只能新增 ADR 标记替代，不编辑既有 ADR 结论（[doc-discipline.md](docs/agents/doc-discipline.md)）。
3. **不搬项目材料**：客户名称、现场数据、商务资料、外部文档代号一律不入公开仓库。
4. **不写解释代码的文档**：不把代码或脚本实现复制进文档，文档只记终态与理由。
5. **不顺手修范围外问题**：发现即记 issue，变更范围以当前 ticket 为准（[collaboration.md](docs/agents/collaboration.md)）。
6. **不新增依赖与文件**：除非 ticket 明确要求（[definition-of-done.md](docs/agents/definition-of-done.md)）。
7. **不用术语表标记避免的同义词**（[GLOSSARY.md](GLOSSARY.md)）。
8. **不提交密钥与内网地址**：含任何日志、issue、PR 描述（[doc-discipline.md](docs/agents/doc-discipline.md)）。

## 专题文档索引

- [docs/agents/collaboration.md](docs/agents/collaboration.md) — 协作流：分支命名、PR 流程、合并策略、禁止事项
- [docs/agents/definition-of-done.md](docs/agents/definition-of-done.md) — DoD 七条：每个 PR 的最低门槛
- [docs/agents/doc-discipline.md](docs/agents/doc-discipline.md) — 文档纪律：三类文档、薄壳、引用、语言策略、内容红线
- [docs/agents/toolchain.md](docs/agents/toolchain.md) — 工具链：版本钉住、命令、钩子、CI、提交规范
- [docs/agents/issue-tracker.md](docs/agents/issue-tracker.md) — issue 与 spec 的跟踪方式
- [docs/agents/triage-labels.md](docs/agents/triage-labels.md) — triage 标签词汇
- [docs/agents/domain.md](docs/agents/domain.md) — 领域文档的消费方式
- [docs/agents/backend.md](docs/agents/backend.md) — 后端规约模板：骨架落地时实例化
- [docs/agents/frontend.md](docs/agents/frontend.md) — 前端规约模板：骨架落地时实例化
- [docs/agents/gateway.md](docs/agents/gateway.md) — 网关规约模板：骨架落地时实例化
