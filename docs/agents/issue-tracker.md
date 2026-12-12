# Issue 跟踪：GitHub

本仓库的 issue 与 spec 都以 GitHub issue 形式存放。所有操作使用 `gh` CLI。

## 约定

- **创建 issue**：`gh issue create --title "..." --body "..."`。多行正文用 heredoc 传入。
- **读取 issue**：`gh issue view <number> --json number,title,body,labels,comments`。
- **列出 issue**：`gh issue list --state open --json number,title,body,labels,comments --jq '[.[] | {number, title, body, labels: [.labels[].name], comments: [.comments[].body]}]'`，按需加 `--label` 与 `--state` 过滤。
- **将 issue 设为父 issue 的子 issue**：`gh issue create --parent <parent> ...`，或事后 `gh issue edit <parent> --add-sub-issue <child>`（`gh` 2.94+）。旧版 `gh`：`gh api --method POST repos/<owner>/<repo>/issues/<parent>/sub_issues -F sub_issue_id=<child-db-id>`（数据库 id，见下文 **阻塞**）。子 issue 功能不可用时，把 `Part of #<parent>` 写在子 issue 正文开头。
- **阻塞关系**：使用 GitHub 的**原生 issue 依赖**，这是规范的、界面上可见的表示。加边用 `gh issue create --blocked-by <n>,<n> ...` 或 `gh issue edit <child> --add-blocked-by <blocker>`（`gh` 2.94+）。旧版 `gh`：`gh api --method POST repos/<owner>/<repo>/issues/<child>/dependencies/blocked_by -F issue_id=<blocker-db-id>`，其中 `<blocker-db-id>` 是阻塞方的数字 **database id**（`gh api repos/<owner>/<repo>/issues/<n> --jq .id`，_不是_ `#number` 或 `node_id`）。依赖功能不可用时，退化为在子 issue 正文开头写一行 `Blocked by: #<n>, #<n>`。所有阻塞方都关闭后，ticket 才算可开始。
- **统计未关闭的阻塞方**：`gh api repos/<owner>/<repo>/issues/<n> --jq .issue_dependencies_summary.blocked_by`（只数未关闭的；0 即可开始）。`gh issue view <n> --json blockedBy` 会连已关闭的阻塞方一起列出，所以要过滤：`--jq '[.blockedBy.nodes[] | select(.state == "OPEN")] | length'`。
- **在 issue 下评论**：`gh issue comment <number> --body "..."`
- **打标签 / 删标签**：`gh issue edit <number> --add-label "..."` / `--remove-label "..."`
- **关闭**：先 `gh issue comment <number> --body "..."` 发布说明，再 `gh issue close <number>`。对已关闭的 issue 用 `gh issue close --comment`，评论会丢失但退出码仍为 0。

## Backlog 口径

Backlog 是决策队列，不是任务收集箱。本仓库的产品与工程 backlog 只以 GitHub issue 为载体，不建仓库内待办表或占位文档（见 [doc-discipline.md](doc-discipline.md)）。

- **载体边界**：代码、架构、工具链与产品能力缺口进本仓库 issue；客户、站点与交付特定事项留在仓库外私有工作区，只有抽象成可公开的产品级问题后才进入本仓库。会话草稿与未验证猜测不属于 backlog。
- **准入**：新条目必须同时满足：有证据（观察、复现、契约冲突或评审发现）；不在当前 ticket 范围（本次改动引入的缺陷必须现在修）；写得出影响；可公开或可抽象；不与既有 issue 或 ADR 重复；只记问题与约束、不锁方案；有明确下一步（外部依赖、spec/ADR 决策、补证据或可排期）。
- **登记**：Agent 只提议，经人确认后建 issue；人可直接登记。新 issue 默认 `needs-triage`，用户明确要求立即执行的切片可直接标 `ready-for-agent`；其余由 triage 决定进入 `ready-for-agent`、`ready-for-human`、`needs-info` 或 `wontfix`（见 [triage-labels.md](triage-labels.md)）。
- **正文**：问题、证据、影响、触发条件、当前绕过方式、相关符号或 ADR、来源（PR、issue 或复盘日期）。未拍板的方案只写“可选方向”，不写成任务。日期由 GitHub 记录，状态只用 triage 标签，不另建状态字段。
- **防偷懒**：修复优先——本次改动引入的问题、或修复成本低于记录成本的事项，现在修，不转 backlog。允许延期的理由只有外部依赖未就绪、需要先做 spec/ADR 决策、缺少当前拿不到的证据、明确超出本切片范围；复杂、耗时、不确定、没想清楚、做不了都不构成理由，应缩小问题或回到需求澄清。每个延期项必须写明解锁条件与一直不做的后果。
- **回扫**：每个 spec 合并或复盘时回扫相关 issue，分为推进、合并、关闭、保留；长期无进展的条目关闭并写明原因。单次切片新增的延期项应逐条可解释；数量明显多于完成项时，先检查范围与拆分。
- **三个视图**：待评估 = `needs-triage`；待执行 = `ready-for-agent` 或 `ready-for-human`；阻塞 = 存在未关闭的阻塞方。三个视图是查询口径，不是三份文档。
- **引用**：以符号名为主（类型、函数、配置键、ADR 编号、错误码）；文件路径可附，但不能只写路径或行号。

在 clone 内运行时 `gh` 会自动从 `git remote -v` 推断仓库，无需手动指定。

issue 只能建到用户自己的仓库。绝不建到 `mattpocock/skills`（这些 skill 的来源仓库），除非用户拥有它。在 fork 中 `gh` 可能默认指向上游父仓库，因此会话内第一次 `gh issue create` 之前，用 `gh repo view --json nameWithOwner` 核对目标；不是用户的仓库时先向用户确认。

## PR 作为 triage 入口

**PRs as a request surface: no。** _(本仓库若把外部 PR 当作功能请求对待，改为 `yes`；`/triage` 会读取这个开关。)_

设为 `yes` 后，PR 走与 issue 相同的标签与状态，命令用对应的 `gh pr` 形式：

- **读取 PR**：`gh pr view <number>`，然后 `gh pr view <number> --comments`（非 TTY 下 `--comments` 只输出评论，不含正文），看 diff 用 `gh pr diff <number>`。
- **列出待 triage 的外部 PR**：`gh api --paginate 'repos/{owner}/{repo}/pulls?state=open' --jq '.[] | select(.author_association | IN("OWNER","MEMBER","COLLABORATOR") | not) | {number, title, author: .user.login, author_association, labels: [.labels[].name]}'`。
- **评论 / 打标 / 关闭**：`gh pr comment`、`gh pr edit --add-label`/`--remove-label`、`gh pr close`。

GitHub 的 issue 与 PR 共用一个编号空间，裸 `#42` 可能是两者之一：先用 `gh pr view 42` 判定，失败再 `gh issue view 42`。

## 当 skill 要求「发布到 issue 跟踪器」时

创建一个 GitHub issue。

## 当 skill 要求「拉取相关 ticket」时

按上文 **读取 issue** 的方式阅读。

## Wayfinding 操作

供 `/wayfinder` 使用。**地图（map）**是一个 issue，其子 issue 即 ticket。

- **地图**：单个带 `wayfinder:map` 标签的 issue，正文含 Notes / Decisions-so-far / Fog 三段。`gh issue create --label wayfinder:map`。
- **子 ticket**：以 GitHub sub-issue 挂到地图下（见上文 **将 issue 设为父 issue 的子 issue**）。子 issue 功能未开启时，把子项加进地图正文的任务清单，并在子正文开头写 `Part of #<map>`。标签：`wayfinder:<type>`（`research`/`prototype`/`grilling`/`task`）。认领后指派给当前驱动者。
- **阻塞**：见上文约定中的 **阻塞**。
- **边界查询**：列出地图下未关闭的子项（`gh issue list --state open`，范围限定到地图的 sub-issues / 任务清单），剔除仍有未关闭阻塞方的（见 **统计未关闭的阻塞方**，或 `Blocked by` 行中的未关闭 issue）或已有 assignee 的；按地图顺序取第一个。
- **认领**：`gh issue edit <n> --add-assignee @me`，本次会话的第一次写操作。
- **解决**：`gh issue comment <n> --body "<answer>"`，然后 `gh issue close <n>`，再向地图的 Decisions-so-far 追加一条上下文指针（摘要 + 链接）。
