# wewant-iot

产品化工业物联网（IIoT）平台仓库：设备接入、状态与生产数据、OEE 等指标口径、北向接入。代码由人和 Agent 共同维护，公开仓库，MIT 许可。

## 三端

- `backend/` — .NET 后端宿主
- `web/` — Vue 3 + TypeScript 前端
- `gateway/` — Go 边缘网关与模拟器，同一模块共享设备模型

## 命令

```bash
pnpm install
pnpm check:env
pnpm check:content
pnpm check:backend
pnpm check:contract
pnpm check:deploy
pnpm check:e2e
pnpm check:gateway
pnpm check:web
```

命令定义与版本钉住的单一来源见 [docs/agents/toolchain.md](docs/agents/toolchain.md)。

## 决策与规约

- [AGENTS.md](AGENTS.md) — Agent 工程规约索引
- [GLOSSARY.md](GLOSSARY.md) — 领域术语口径
- [docs/adr/](docs/adr/) — 决策记录（ADR）
- [docs/agents/deployment.md](docs/agents/deployment.md) — 生产部署实施指南：拓扑与端口、入口与证书、配置与密钥、首次启动、部署验收、备份恢复、升级回退、排障与日志

## 许可

[MIT](LICENSE)
