# 协作流

本仓库由人和 Agent 共同开发，走 GitHub issue 驱动的分支流。远端仓库为 `25lonelyboy/wewant-iot`，issue 用法见 [issue-tracker.md](issue-tracker.md)。

## 端到端流程

1. 领取 issue：一个切片对应一个 issue，范围以 issue 的验收标准为准；开始前确认上一个 ticket 已合并、工作区干净。
2. 拉主题分支：分支名格式 `<type>/<issue 编号>-<简短英文描述>`，`type` 与提交类型白名单一致（见 [toolchain.md](toolchain.md)）。以主干为基线：`git fetch --prune && git switch -c <type>/<issue 编号>-<简短英文描述> origin/main`。例如 `docs/6-agent-protocol-docs`、`chore/3-env-and-content-gate`。
3. 开发与自检：每片改动有红绿证明——先证明检查能变红（故意违规被拦下），再撤销使其变绿。提交前本地跑内容门，并满足 [definition-of-done.md](definition-of-done.md) 要求的质量门。
4. 提交与推送：提交信息遵循 Conventional Commits（见 [toolchain.md](toolchain.md)），钩子与 CI 都会校验。
5. 开 PR：标题同样必须通过提交信息校验（squash 后即主干提交）；正文以仓库 [`.github/pull_request_template.md`](../../.github/pull_request_template.md) 为骨架，工具自带模板只补充 Summary/Evidence/Merge Danger，不替代仓库小节；正文写明验证方式与结果，「人工步骤」区块列出合并前后需人完成的动作，DoD 七条由评审者按 diff 核对（见 [definition-of-done.md](definition-of-done.md)）；关联 issue 用 `Closes #<编号>`，合并即自动关单；父 spec 的最后一个子切片 PR 同时写 `Closes #<父 spec>`，否则合并收尾时确认全部子项已关闭，补完成评论并手动关闭父 spec。
6. 评审与合并：必需状态检查由主干保护配置决定，全部通过后由**人**评审并 squash 合并；合并后自动删除远端分支。
7. 合并后收尾：PR 作者同步本地主干、删除已合并的本地分支，逐条完成 PR「人工步骤」区块并回读核对（命令见 [toolchain.md](toolchain.md)）；用 `Closes` 关联的 issue 自动关闭，其余补注记。

## 合并策略

- 主干开发，`main` 历史线性。
- 只允许 squash 合并，关闭 merge commit 与 rebase merge：每个 PR 在主干上正好对应一个提交。
- 仓库不启用自动合并（auto-merge），合并只能由人发起；Agent 同样不得合并。
- 主干保护（已开启）：必须走 PR、必须过主干保护配置列出的必需状态检查、禁止强推与删除分支；管理员同样受限；不要求分支与主干同步。
- 堆叠 PR 由人自底向上逐票 squash 合并；底票合并后，上票分支按 `.qoder/commands/wewant-orchestration.md`「堆叠 PR 规程」用 `git rebase --onto origin/main <底票旧 tip> <上票分支>` 重放到主干，再 `git push --force-with-lease origin HEAD:<上票分支>` 并 `gh pr edit <PR> --base main`。

## 禁止事项

- 不直接向 `main` 推送，不强推（force push），不删除主干。例外：堆叠 PR 的底票被 squash 合并后，允许用 `git rebase --onto` 重写自己的未合并票分支并以 `git push --force-with-lease` 推送该分支；禁止用 `git merge origin/main` 加 `--ours/--theirs` 掩盖堆叠冲突。
- 不绕过钩子（如 `--no-verify`）提交或推送。本地钩子可被绕过，但 CI 是唯一权威，绕过的提交在 PR 上仍会被拦下。
- Agent 不自行合并 PR、不启用自动合并（auto-merge）。合并动作永远由人完成。
- 不把与本 issue 无关的问题顺手修进当前分支：发现范围外问题先记录并提议，确认后另开 issue，留待排期（详见 [issue-tracker.md](issue-tracker.md#backlog-口径)）。

## 范围纪律

变更范围以 ticket 为准。实现过程中发现缺口、冲突或改进点时，先记录并提议，确认后记 issue 并在 PR 描述中引用，不扩大本期范围；需要改变已接受决定的，走 ADR 替代流程（见 [doc-discipline.md](doc-discipline.md)），不直接修改。
