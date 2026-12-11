---
status: accepted
date: 2026-12-10
---

# 后端工程结构与装配：每模块两项目、内核与公共技术层分离、显式模块目录

后端是一套 .NET 解决方案，统一前缀 `WeWant.Iot`，目录在 `backend/` 下按 `src/Modules/<模块>/` 与 `src/` 平铺。每个业务模块拆成两个项目：`Core` 只含 Domain 与 Application，只引用内核，物理上看不到 ASP.NET、EF、Npgsql、Redis；`Infrastructure` 含 Api、持久化与外部适配器以及模块组合，引用本模块 Core 与公共技术层。宿主只引用各模块 Infrastructure 与公共技术层，不直接使用模块 Domain/Application 命名空间。模块之间互相零引用，反向通知一律走领域事件（ADR-0012）。

内核 `WeWant.Iot.Kernel` 是纯契约库，只依赖 BCL，只放跨模块契约，当前为 `Result`/`Error`/`ErrorType`（[ADR-0019](0019-http-contract-and-error-shape.md)）；其准入条件是至少两个模块要用、不含业务规则、不依赖框架。公共技术层 `WeWant.Iot.Framework` 允许依赖 ASP.NET 抽象，放模块契约 `IModule` 与客户端 HTTP 契约（错误映射、JSON 约定、请求日志作用域、站点身份与安全基线）；共享适配器只在第二个消费者出现时上移，每次上移在 PR 说明两个消费者。内核与公共技术层的名字不叫 Common 或 Shared，避免长成杂物间。

模块装配是显式的：`IModule` 声明模块名、注册服务与映射端点，每个模块在 Infrastructure 项目实现一次；宿主用 `ModuleCatalog` 手写模块列表，顺序固定为治理、支撑、设备资产、实时监控、生产协同、绩效分析、接入与边缘。宿主开启 `ValidateOnBuild` 与 `ValidateScopes`，装配错误在启动时暴露。七个模块全部经目录注册，新增模块必须同时补目录项；目录遗漏、重复实现或程序集间引用由架构测试抓住，不做反射扫描，也不做运行时插件加载。架构测试允许在测试输出中按程序集名发现模块，仅用于覆盖校验，不参与宿主装配。宿主只发布 `/health/live` 与 `/health/ready`，骨架阶段没有任何业务端点。

统一构建属性集中在 `Directory.Build.props`：`net10.0`、可空引用、警告即错误、NuGet 锁文件与全量漏洞审计；包版本集中在 `Directory.Packages.props`。`pnpm check:backend` 依次还原（锁定模式）、构建、测试，CI「后端门」跑同一条命令。

## 不做什么

- 不为每个模块建 Api/Domain/Application/Infrastructure 四个项目；本期只有 Core 与 Infrastructure。
- 不用反射扫描或运行时插件加载模块，模块顺序与所有者必须可见。
- 不把实体、仓储、DbContext、日志、HTTP 或业务规则放进内核。
- 不提前把单一消费者的适配器上移到公共技术层。
- 本期不在模块之间建立任何引用，也不固化 ADR-0012 中尚未确认的允许依赖边。

## 被否方案

- **单项目按 Controller/Service/Repository 分层**：违反 ADR-0012 的按业务模块拆分，边界只能靠约定。
- **每模块四项目**：物理隔离更彻底，但骨架期项目数与构建成本翻倍，收益可后移。
- **公共技术层直接叫 Common/Shared**：容易变成无准入规则的杂物间，内核与适配器的边界会消失。
- **反射扫描模块程序集**：注册顺序、模块来源和遗漏都不可见，加载行为依赖程序集发现。

## 影响

解决方案项目数随模块线性增长，构建时间略增；新增模块必须同时补 Core、Infrastructure、目录项与冒烟测试，成本换来确定性。架构测试已覆盖模块目录收录与模块间零引用；内核、公共技术层与宿主的边界规则在约束切片补齐，避免骨架约定随模块增加而腐烂。
