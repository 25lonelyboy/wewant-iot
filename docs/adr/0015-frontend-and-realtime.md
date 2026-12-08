---
status: accepted
date: 2026-12-06
---

# 前端与实时通道：Web + UniApp，WebSocket 做实时事件与可选命令传输

Web 管理端采用 Vue 3 + TypeScript（Vite）；移动端采用 UniApp（Vue 3 + TS），覆盖 H5、小程序与 App 的后续渠道适配。Web 与 UniApp 共享 OpenAPI/JSON Schema 生成的 TypeScript 客户端、类型、校验和设计令牌，不手写两套 DTO。移动端通过渠道适配层（认证、扫码、推送、存储、文件、网络、设备信息）隔离平台差异，业务代码不直接散落 `uni.*`；离线统一为队列 + 幂等键，后台报警走推送/订阅消息，不依赖 WebSocket 保活。重看板与复杂图表留在 Web，移动端保持轻量。

WebSocket 作为全双工实时通道：`RealtimeEvent` 负责状态、报警、指标、命令状态等 server→client 推送；`ClientMessage` 负责订阅/取消订阅、ack、心跳；可选 `CommandRequest` 由 WebSocket 转入 `ICommandGateway`。命令的业务语义只有一份：`ICommandGateway` 统一做持久化、鉴权、幂等、审批、设备锁、执行和状态事件；HTTP API 与 WebSocket 只是两个传输入口，socket handler 不写业务逻辑。控制能力走独立的 `IControlGateway`，负责审批/双人复核、设备锁、下发、回读、回滚、审计和 fail-safe；边缘控制通道独立，WebSocket 只推命令状态。

实时契约使用统一消息信封：version、direction、type、command_id/event_id、sequence、timestamp、tenant/factory、payload；命令先持久化再 ack，状态用事件推回；断线重连按 sequence 补发或重发快照；每条命令与每个订阅都做鉴权和数据范围校验。WebSocket 用 WSS、握手 token、过期刷新、origin 校验、心跳与退避；慢消费者按类型合并或丢弃（状态取最新、报警至少一次）；订阅按设备/线/车间并节流聚合，不把所有原始点位推给所有客户端。实时发布走 `IRealtimePublisher` 端口，单进程现在、Redis pub/sub 或消息总线以后，不依赖节点内存订阅表做多实例；弱网、代理或小程序后台保留轮询/推送降级。

## 不做什么

- 不把业务逻辑或控制安全逻辑写进 WebSocket handler；不把看板长连接当控制通道。
- 不直接依赖 `uni.*` 写业务；不为 Web 和 UniApp 各写一套 DTO/API 客户端。
- 不把案例名、案例值、站点配置写进前端核心。
- 不在多实例下依赖节点内存订阅表或粘性会话。
- 不把所有原始高频点位推给所有客户端。
- 命令必须落库；WebSocket 不替代持久化命令存储。

## 被否方案

- **WebSocket 只做单向推送**：以后加双向命令要改通道；改为“实时事件 + 可选命令传输 + 统一命令网关”。
- **WebSocket 直接执行命令**：缺持久化、审计、审批、幂等，控制会留下安全缺口。
- **只做 SSE**：用户选择 WebSocket，保留全双工能力；SSE 不再作为主方案。
- **先做原生 App/小程序**：UniApp 覆盖多端，先 H5/小程序/App 按需构建，避免两套前端。
- **Web 与移动端各写一套客户端**：契约漂移，维护成本翻倍。

## 影响

需要 `ICommandGateway`、`IControlGateway`、`IRealtimePublisher`、渠道适配层和共享 API 客户端；实时契约、命令契约和前端渠道都要版本化；测试矩阵覆盖 Web、H5、小程序、App 和 WebSocket 重连/乱序/慢消费者；多实例时补实时背板。具体 UI 组件库、图表库、UniApp 版本组合在开发期定。
