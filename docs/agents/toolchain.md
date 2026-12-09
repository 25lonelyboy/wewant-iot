# 工具链

工具链配置是唯一事实源，本文只做导览。版本以 `package.json`、`pnpm-lock.yaml`、`global.json` 为准，命令行为以脚本与 CI 配置为准。

## 版本钉住

| 工具 | 钉住方式 | 当前值 |
|------|----------|--------|
| Node | `package.json` 的 `engines.node`（精确版本） | 24.13.0 |
| pnpm | `package.json` 的 `packageManager` 与 `engines.pnpm` | 11.18.0 |
| .NET SDK | 根级 `global.json`（`latestPatch` 滚动） | 10.0.300 |
| Go | 暂未钉住，安装与锁定推迟到网关骨架阶段 | — |

## 命令入口

统一入口只有两条 pnpm 脚本，不引入 make 或 Taskfile：

- `pnpm check:env`：环境自检，核对 Node、pnpm、.NET 是否满足钉住版本；Go 缺失只警告不失败。
- `pnpm check:content`：内容门，一次性输出全部违规（文件与行号），退出码非零即未通过。

安装依赖即装好钩子（`pnpm install` 的 `prepare` 脚本），无需单独的环境初始化命令。

## 内容门检查项

内容门只查三类与文本内容无关的项，不做词表/模式式的文档内容检查：

1. 文本卫生：CRLF、行尾空白、UTF-8 BOM、合并冲突标记、末尾缺换行、Markdown 首行必须是标题。
2. 本地相对链接可解析（指向仓库外或不存在的目标报错）。
3. ADR 元数据：文件名形态、编号唯一、`status` 枚举、`date` 为真实 `YYYY-MM-DD`。

## 钩子与 CI

- 本地 husky 钩子：`commit-msg` 跑 commitlint；`pre-push` 跑内容门。钩子可被绕过，CI 是唯一权威。
- CI（`.github/workflows/quality-gate.yml`）两个作业，名字固定供主干保护引用：**内容门**（PR 与主干都跑）、**提交信息**（PR 校验标题，主干推送校验最新提交）。

## 提交与 PR 标题规范

Conventional Commits：`<type>(optional-scope): 中文描述`。

- type 白名单十二项：`feat` `fix` `docs` `style` `refactor` `perf` `test` `build` `ci` `chore` `revert` `security`；全小写。
- scope 可选，出现时必须是端与工具目录的白名单之一：`backend` `frontend` `gateway` `docs` `tools`。
- 描述 4–50 字符、中文、不以句号或分号结尾；"描述必须是中文"工具无法校验，由规约与评审承担。
- 破坏性变更在标题加 `!` 并在正文写 `BREAKING CHANGE:`。
- PR 标题按同一规则校验（squash 后它就是主干提交）。

## 行尾与编码

`.editorconfig` 与 `.gitattributes` 约定：文本一律 UTF-8、LF 行尾、文件末尾保留换行；仅 `*.bat` / `*.cmd` 例外使用 CRLF。Windows 开发不产生行尾噪音 diff。
