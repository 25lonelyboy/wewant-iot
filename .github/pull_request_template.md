# PR 说明

<!-- 评审最低门槛见 ../docs/agents/definition-of-done.md，七条由评审者按 diff 核对，不在正文勾选。 -->
<!-- 小节名沿用开 PR 工具的固定模板，正文用中文（见 ../docs/agents/doc-discipline.md 的语言策略）。 -->
<!-- 关联 issue 用 Closes #<编号>，squash 合并后自动关单。 -->

## Summary

<!-- 能说清关键点的最小视图：文件树、diff 或调用树。 -->

Closes #

## Evidence

- **Before:** <!-- 故意违规被拦下的输出 -->
  **After:** <!-- 撤销后变绿的输出 -->
- **契约门（涉及契约产物时）：** <!-- 改路由或响应形状不重新生成 → 红；重新生成 → 绿 -->

## Merge Danger

**Door:** <!-- one-way 或 two-way -->

**Blast Radius:** <!-- 一个词 -->

<!-- 合并后的潜在影响与回滚方式。 -->

## 内容红线确认

- [ ] 本次不涉及站点级内容（客户名称、现场数据、商务资料、外部文档代号、内网地址）；若涉及，在下方说明处理方式：
