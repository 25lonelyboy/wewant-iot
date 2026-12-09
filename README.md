# wewant-iot

产品化工业物联网（IIoT）平台仓库：设备接入、状态与生产数据、OEE 等指标口径、北向接入。代码由人和 Agent 共同维护，公开仓库，MIT 许可。

## 三端

- `backend/` — .NET 后端宿主
- `frontend/` — Vue 3 + TypeScript 前端
- `gateway/` — Go 边缘网关与模拟器，同一模块共享设备模型

## 命令

```bash
pnpm install        # 安装依赖并自动装好本地钩子
pnpm check:env      # 环境自检：Node / pnpm / .NET 版本，Go 只警告
pnpm check:content  # 内容门：文本卫生、相对链接、ADR 元数据
```

版本钉住与工具链细节见 [docs/agents/toolchain.md](docs/agents/toolchain.md)。

## 决策与规约

- [AGENTS.md](AGENTS.md) — Agent 工程规约索引
- [GLOSSARY.md](GLOSSARY.md) — 领域术语口径
- [docs/adr/](docs/adr/) — 决策记录（ADR）

## 许可

[MIT](LICENSE)
