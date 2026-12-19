# 领域文档

工程 skill 在探索代码库时，应按下述方式消费本仓库的领域文档。

## 探索前先读这些

- 仓库根级的 **`GLOSSARY.md`**；或
- 根级存在 **`GLOSSARY-MAP.md`** 时以其为准：它按上下文各指向一份 `GLOSSARY.md`，只读与当前主题相关的。
- **`docs/adr/`**：阅读与即将改动领域相关的 ADR。多上下文仓库还要查 `src/<context>/docs/adr/` 下按上下文划分的决定。

这些文件若不存在，**直接继续，不做提示**：不要报告缺失，也不要主动建议先创建。`/domain-modeling` skill（经 `/grill-with-docs` 与 `/improve-codebase-architecture` 进入）会在术语或决定真正定下来时按需创建它们。

## 文件结构

单上下文仓库（多数仓库）：

```
/
├── GLOSSARY.md
├── docs/adr/
│   ├── 0001-event-sourced-orders.md
│   └── 0002-postgres-for-write-model.md
└── src/
```

多上下文仓库（根级存在 `GLOSSARY-MAP.md`）：

```
/
├── GLOSSARY-MAP.md
├── docs/adr/                          ← system-wide decisions
└── src/
    ├── ordering/
    │   ├── GLOSSARY.md
    │   └── docs/adr/                  ← context-specific decisions
    └── billing/
        ├── GLOSSARY.md
        └── docs/adr/
```

## 使用术语表的词汇

输出中点名领域概念时（issue 标题、重构提案、假设、测试名），使用 `GLOSSARY.md` 中定义的术语，不漂移到术语表明确避免的同义词。

如果需要的概念还不在术语表里，这是一个信号：要么你在发明项目不用的说法（重新考虑），要么存在真实缺口（记录下来交给 `/domain-modeling`）。

引用词条时沿用其定义与外延；需要收窄、扩展或替换时，先改 `GLOSSARY.md` 或另立词条，不在下游文档改写。

新增或替换用户可见术语时，先列出拟用词、定义与避免词，与人确认后再写入 `GLOSSARY.md` 或 ADR。需求 grill 或规格讨论中被其他决策点打断时，待确认术语保持清单，结束前逐条回到确认，不因讨论推进而省略。

## 标记 ADR 冲突

如果输出与既有 ADR 矛盾，显式指出，而不是静默覆盖：

> _Contradicts ADR-0007 (event-sourced orders), but worth reopening because…_
