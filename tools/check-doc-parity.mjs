// 文档与机器事实对码：命令清单、CI 作业名、commitlint scope。
// 只比对标识符，不检查文档正文措辞。
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(fileURLToPath(new URL('..', import.meta.url)));
const read = (path) => readFileSync(join(repoRoot, path), 'utf8');

const violations = [];
const report = (message) => violations.push(message);
const captureAll = (text, pattern) => [...text.matchAll(pattern)].map((match) => match[1]);

const scripts = Object.keys(JSON.parse(read('package.json')).scripts ?? {}).filter((name) =>
  name.startsWith('check:'),
);

for (const doc of ['README.md', 'AGENTS.md', 'docs/agents/toolchain.md']) {
  const documented = new Set(captureAll(read(doc), /pnpm (check:[a-z0-9-]+)/g));
  for (const script of scripts) {
    if (!documented.has(script)) report(`${doc} 缺少命令 pnpm ${script}`);
  }
  for (const command of documented) {
    if (!scripts.includes(command)) report(`${doc} 引用了不存在的命令 pnpm ${command}`);
  }
}

const workflow = read('.github/workflows/quality-gate.yml');
const jobNames = captureAll(workflow, /^ {4}name:\s*(.+)$/gm).map((name) =>
  name.trim().replace(/^["']|["']$/g, ''),
);
const toolchain = read('docs/agents/toolchain.md');
const ciSection = toolchain.split('## 钩子与 CI')[1]?.split('\n## ')[0] ?? '';
const documentedJobs = captureAll(ciSection, /\*\*([^*]+)\*\*/g).map((name) => name.trim());

for (const job of jobNames) {
  if (!documentedJobs.includes(job)) report(`toolchain.md 的 CI 清单缺少作业「${job}」`);
}
for (const job of documentedJobs) {
  if (!jobNames.includes(job)) report(`toolchain.md 的 CI 清单包含不存在的作业「${job}」`);
}

const commitlint = read('commitlint.config.mjs');
const scopeBlock = /const SCOPES = \[([\s\S]*?)\]/.exec(commitlint)?.[1] ?? '';
const scopes = captureAll(scopeBlock, /'([^']+)'/g);
const scopeLine = toolchain.split('\n').find((line) => line.includes('scope 可选')) ?? '';
const documentedScopes = captureAll(scopeLine, /`([^`]+)`/g);

if (!scopeLine) report('toolchain.md 缺少 scope 白名单行');
for (const scope of scopes) {
  if (!documentedScopes.includes(scope)) report(`toolchain.md 的 scope 清单缺少 ${scope}`);
}
for (const scope of documentedScopes) {
  if (!scopes.includes(scope)) report(`toolchain.md 的 scope 清单包含不存在的 ${scope}`);
}

if (violations.length > 0) {
  for (const violation of violations) console.error(`- ${violation}`);
  console.error(`文档对码未通过：${violations.length} 项`);
  process.exit(1);
}

console.log(
  `文档对码通过：${scripts.length} 条命令、${jobNames.length} 个 CI 作业、${scopes.length} 个 scope。`,
);
