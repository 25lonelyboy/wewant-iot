# 完成定义（DoD）

每个 PR 必须逐条满足以下七条，由评审者按 diff 核对。这条清单是评审的最低门槛，不是可选检查。

## 一、内容门与契约门本地与 CI 全绿

提交前本地运行 `pnpm check:content` 且通过；PR 上「内容门」作业通过。两边是同一条命令，本地绿即预知 CI 绿。契约文档、生成客户端或后端对外契约变更时，本地运行 `pnpm check:contract` 且通过；PR 上「契约门」作业通过，漂移的产物在同一次提交中重新生成。

## 二、变更范围与 ticket 一致，范围外问题记 issue

diff 里的每个文件都能追溯到本 ticket 的验收标准。过程中发现的无关问题先记录并提议，确认后另开 issue（Agent 不自行登记，见 [issue-tracker.md](issue-tracker.md#backlog-口径)），不在本分支顺手修（见 [collaboration.md](collaboration.md) 的范围纪律）。文档或规约实例化模板时逐节落点；未落地的一节写明延期 issue，不省略。

## 三、涉及决定或术语时更新 ADR 或术语表

实现中做出的难以回退的技术/架构决定，新增 ADR 记录；改变已有决定，新增 ADR 标记替代。用到或定义领域术语时与 `GLOSSARY.md` 对齐。文档描述机器约束时，判定范围与配置一致，并引用规则名或配置路径（归属见 [doc-discipline.md](doc-discipline.md#文档归属)）。写法约束见 [doc-discipline.md](doc-discipline.md)。

## 四、未引入站点级或客户内容、未提交密钥

仓库公开、客户中立（ADR-0018）：无客户名称、现场数据、商务资料、外部文档代号、内网地址；无任何密钥、证书、账号进入 diff 与日志输出。

## 五、分支名、提交信息、PR 标题合规

分支名符合 `<type>/<issue 编号>-<描述>`；提交信息与 PR 标题通过 commitlint 校验，即「提交信息」作业通过。规则见 [collaboration.md](collaboration.md) 与 [toolchain.md](toolchain.md)。

## 六、PR 写明验证方式与结果

PR 描述记录做了什么检查、如何证明能变红、撤销后是否变绿、哪些点未验证；每条验收标准给出对应测试或命令证据，未验证的写明原因。只写结论与证据，不复述实现过程。

## 七、未新增依赖或文件除非 ticket 要求

新依赖、新文件、新图标默认零新增；确需新增时在 PR 中说明对应哪条验收标准。
