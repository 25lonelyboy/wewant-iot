# 工具链

工具链配置是唯一事实源，本文只做导览。版本以 `package.json`、`pnpm-lock.yaml`、`global.json` 为准，命令行为以脚本与 CI 配置为准。

## 版本钉住

| 工具 | 钉住方式 |
|------|----------|
| Node | `package.json` 的 `engines.node`（精确版本），CI 与本地同源 |
| pnpm | `package.json` 的 `packageManager` 与 `engines.pnpm` |
| .NET SDK | 根级 `global.json`（`latestPatch` 滚动） |
| Go | `gateway/go.mod` 的 `go` 语言版本与 `toolchain` 精确补丁 |

## 命令入口

统一入口为以下 pnpm 脚本，不引入 make 或 Taskfile：

- `pnpm check:env`：环境自检，核对 Node、pnpm、.NET 与 Go 是否满足钉住版本；Go 版本以 `gateway/go.mod` 的 `toolchain` 为准，缺失或不一致即失败。
- `pnpm check:content`：内容门，一次性输出全部违规（文件与行号），退出码非零即未通过。
- `pnpm check:backend`：后端门，先检查文档摘要格式，再依次还原（锁定模式）、构建与测试 `backend/WeWant.Iot.slnx`；架构测试与禁用 API 分析在同一构建/测试中执行，警告即错误由 `backend/Directory.Build.props` 强制。持久化真库测试经 Testcontainers 启动 PostgreSQL，本机运行需要可用的 Docker；CI 运行器已带。
- `pnpm check:contract`：契约门，从生产宿主重新生成 OpenAPI 文档与契约类型并与提交物比对，漂移时失败且含义单一（产物未重新生成）；重生成范围是 `backend/openapi/v1.json` 与 `packages/api-client/src/schema.d.ts`；使用仓库登记的导出与类型生成命令，哨兵平台配置由 `tools/export-openapi.mjs` 固化，不运行后端测试，与后端门分离。生产宿主启动即连接并迁移数据库，导出脚本会在本机 Docker 启动一个仅绑定回环、trust 认证的一次性 PostgreSQL 供构建期宿主启动，导出后清理。
- `pnpm check:deploy`：部署验收冒烟，从源码构建 api 与 web 镜像，在系统临时目录生成隔离配置（临时自签证书、随机签名密钥与凭据、临时 Compose 项目名、空闲端口与临时卷），启动 Compose 栈后经 HTTPS 入口验证健康检查、引导管理员登录/刷新/登出闭环与 PostgreSQL 回环端口可连接；失败输出各容器日志，无论成败清理本次容器、网络、临时卷与临时文件，不影响已有部署与数据卷；需要可用的 Docker（Compose v2）与 openssl，覆盖范围与隔离口径见 [deployment.md](deployment.md#部署验收)。
- `pnpm check:e2e`：端到端测试，先运行 `web/` 的端到端类型检查与 lint（启用 `eslint-plugin-playwright` 拦截固定等待、强制操作等不稳定写法），再从当前工作树构建镜像，复用与 `check:deploy` 共用的隔离栈编排模块在系统临时目录生成临时配置并启动产品同源 HTTPS 入口，运行 Playwright（Chromium）黑盒用例；测试上下文只对临时自签证书放宽校验，保留 HTTPS 与 `Secure` Cookie 语义；失败时把 trace、失败截图与 api/web/postgres 容器日志保留在系统临时目录并打印路径（CI 经 `WEWANT_E2E_ARTIFACTS_BASE` 定向到运行器临时目录作为 artifact 上传），成功不留产物，无论成败清理本次容器、网络、临时卷与临时文件。需要可用的 Docker（Compose v2）、openssl 与经 `pnpm --filter @wewant/web exec playwright install chromium` 安装的 Chromium（CI 只安装 Chromium）；分层判据、数据规则与选择器契约见 [web.md](web.md#浏览器端到端测试) 与 [ADR-0031](../adr/0031-browser-end-to-end-testing.md)。
- `pnpm check:gateway`：网关门，对 `gateway/` 依次运行 golangci-lint（规则、阈值与依赖边界在 `gateway/.golangci.yml`）、构建、带 race、shuffle 与禁用缓存的测试，以及 govulncheck；工具版本钉在 `gateway/go.mod` 的 tool 依赖，漏洞库首次使用需联网。Windows 本地另需可用的 C 编译器（cgo）才能执行 race 测试，CI 的 Ubuntu 运行器已自带。
- `pnpm check:web`：前端门，对 `web/` 依次运行类型检查、lint（Oxlint 与 type-aware ESLint，零警告）、单测与构建，对 `packages/api-client` 运行类型检查、lint 与单测；Web 规则见 [web.md](web.md)。

安装依赖即装好钩子（`pnpm install` 的 `prepare` 脚本），无需单独的环境初始化命令。

## 内容门检查项

内容门只查四类与文本措辞无关的项，不做词表/模式式的文档内容检查：

1. 文本卫生：CRLF、行尾空白、UTF-8 BOM、合并冲突标记、末尾缺换行、Markdown 首行必须是标题。NuGet 写出的 `packages.lock.json` 豁免 CRLF 与末尾缺换行两项，其余照查。
2. 本地相对链接可解析（指向仓库外或不存在的目标报错）。
3. ADR 元数据：文件名形态、编号唯一、`status` 枚举、`date` 为真实 `YYYY-MM-DD`。
4. 文档与机器事实对码：`package.json` 的 `check:*` 脚本、`.github/workflows/` 下各工作流的作业名、`deploy/compose/.env.example` 的配置键、commitlint scope 白名单，分别与命令文档、CI 清单、部署文档的配置键说明、scope 清单对码（`.env.example` 中每个部署配置键必须在 `docs/agents/deployment.md` 中出现）；每个 `packages/*` 工作区包有同名 scope；每个 `tools/*.mjs` 至少被根 `package.json` 脚本、本文档或其他工具脚本引用。只比对标识符，不检查正文措辞。

## 后端强制约束

后端门在构建前运行文档摘要格式脚本，构建期包含两条约束，均由 `pnpm check:backend` 执行，本地与 CI 同源：

- **禁用 API**：`Microsoft.CodeAnalysis.BannedApiAnalyzers` 经 `Directory.Build.props` 应用于所有后端项目，符号清单是 `backend/BannedSymbols.txt`；警告即错误。新增禁用项改清单，不在代码里加例外。
- **架构测试**：`backend/tests/WeWant.Iot.ArchitectureTests` 校验内核、公共技术层、模块与宿主的依赖方向，以及解决方案模块与目录、`ModuleCatalog` 的一一对应。新增模块或依赖边时必须让这些测试保持绿色，规则说明见 [backend.md](backend.md#测试与强制约束)。

依赖版本集中在 `backend/Directory.Packages.props`；新增分析器或包后按[依赖与锁文件](#依赖与锁文件)刷新锁文件。

## 钩子与 CI

- 本地 husky 钩子：`commit-msg` 跑 commitlint；`pre-push` 跑内容门。钩子可被绕过，CI 是唯一权威。
- 质量门（`.github/workflows/quality-gate.yml`）的作业名固定，供主干保护与必需状态检查引用：**内容门**（PR 与主干都跑）、**提交信息**（PR 校验标题，主干推送校验最新提交）、**后端门**（PR 与主干跑 `pnpm check:backend`）、**契约门**（PR 与主干跑 `pnpm check:contract`）、**网关门**（PR 与主干跑 `pnpm check:gateway`）、**前端门**（PR 与主干跑 `pnpm check:web`）。哪些作业设为必需由主干保护配置决定，不在文档里复述。
- 定时部署检查（`.github/workflows/deploy-check.yml`）的作业名固定为 **部署检查**：仅每日 UTC 定时与 `workflow_dispatch` 手动触发时对主干运行 `pnpm check:deploy`，不随 PR 触发，也不纳入 PR 合并检查或必需状态检查；失败时输出各容器日志，结束时清理本次隔离栈与临时资源。
- 端到端门（`.github/workflows/e2e-gate.yml`）的作业名固定为 **端到端门**：PR 在变更路径命中 `web/`、`backend/`、`packages/`、`deploy/`、`tools/`、根清单与锁文件或工作流时触发，推送到主干每次运行；作业只安装 Chromium 并执行 `pnpm check:e2e`，失败时把 trace、失败截图与 api/web/postgres 容器日志作为 artifact 上传，成功不上传。初始不作为必需状态检查；与每日部署检查分工：端到端门覆盖浏览器端到端并随 PR/主干运行，每日部署检查保持独立不纳入 PR 检查。
- 质量门与端到端门的 PR 触发都不限定目标分支：堆叠 PR 的每一层 PR 打开即运行对应门；推送触发只对主干运行。
- 新增、改名或删除上述任一工作流的作业需同时改工作流与本行，文档对码检查会核对工作流作业名与本清单一致。
- 分支保护必需检查由人设置；变更后或收尾时用 `gh api repos/{owner}/{repo}/branches/main/protection --jq '.required_status_checks.contexts'` 只读回读核对。

## 依赖与锁文件

- NuGet 包版本集中在 `backend/Directory.Packages.props`，锁文件是各项目的 `packages.lock.json`；`pnpm check:backend` 以锁定模式还原，锁文件与实际依赖不一致会直接失败。
- 增删或升级依赖后，先在 `backend/` 运行一次不带锁定模式的 `dotnet restore WeWant.Iot.slnx` 更新锁文件，再提交。
- npm 依赖只保留根目录一份 `pnpm-lock.yaml`，`web/` 与 `packages/api-client` 是工作区成员、依赖写在自己的清单；增删后在根目录安装并一并提交锁文件。
- 契约文档由 `node tools/export-openapi.mjs` 从生产宿主导出并归一化到 `backend/openapi/v1.json`；契约类型由 `pnpm --filter @wewant/api-client run generate:schema` 生成，生成器版本在该包清单中精确钉住。`src/schema.d.ts` 是机器产物，豁免 lint/format，保留类型检查；契约文档与生成类型由 `pnpm check:contract` 对码。
- Go 依赖升级后在 `gateway/` 运行 `go mod tidy`，`go.sum` 随之裁剪不再需要的旧校验行属预期，不手工恢复。
- Dependabot 每周检查 NuGet、npm 与 GitHub Actions 依赖（`.github/dependabot.yml`）；依赖更新的 PR 需要同时带上刷新后的锁文件。提交标题前缀按生态配置在同一文件，squash 后符合下面的提交规范：NuGet 用 `build(backend)`，npm（含 Web 工作区）统一用 `build(deps)`，机器人无法按子包拆分前缀。

## 提交与 PR 标题规范

Conventional Commits：`<type>(optional-scope): 中文描述`。

- type 白名单十二项：`feat` `fix` `docs` `style` `refactor` `perf` `test` `build` `ci` `chore` `revert` `security`；全小写。
- scope 可选，出现时必须是端、跨端共享包、工具目录、CI 或依赖的白名单之一：`backend` `web` `gateway` `api-client` `docs` `tools` `ci` `deps`。
- 描述 4–72 字符、中文、不以句号或分号结尾；"描述必须是中文"工具无法校验，由规约与评审承担。上限容纳依赖更新里的长包名，中文描述不受影响。
- 描述的大小写不设规则：中文描述没有大小写，机器人生成的英文标题（如 dependabot 的 `Bump …`）也不该被拦；type 与 scope 仍强制小写。
- 破坏性变更在标题加 `!` 并在正文写 `BREAKING CHANGE:`。
- PR 标题按同一规则校验（squash 后它就是主干提交）。

## 行尾与编码

`.editorconfig` 与 `.gitattributes` 约定：文本一律 UTF-8、LF 行尾、文件末尾保留换行；仅 `*.bat` / `*.cmd` 例外使用 CRLF。Windows 开发不产生行尾噪音 diff。
