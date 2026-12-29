// 文档与机器事实对码：命令清单、工作流作业名、部署配置键、commitlint scope、工作区包与工具脚本登记。
// 只比对标识符，不检查文档正文措辞。
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(fileURLToPath(new URL('..', import.meta.url)));
const read = (path) => readFileSync(join(repoRoot, path), 'utf8');

const violations = [];
const report = (message) => violations.push(message);
const captureAll = (text, pattern) => [...text.matchAll(pattern)].map((match) => match[1]);

const packageJson = JSON.parse(read('package.json'));
const scripts = Object.keys(packageJson.scripts ?? {}).filter((name) => name.startsWith('check:'));

for (const doc of ['README.md', 'AGENTS.md', 'docs/agents/toolchain.md']) {
  const documented = new Set(captureAll(read(doc), /pnpm (check:[a-z0-9-]+)/g));
  for (const script of scripts) {
    if (!documented.has(script)) report(`${doc} 缺少命令 pnpm ${script}`);
  }
  for (const command of documented) {
    if (!scripts.includes(command)) report(`${doc} 引用了不存在的命令 pnpm ${command}`);
  }
}

const workflowDir = join(repoRoot, '.github', 'workflows');
const workflowFiles = readdirSync(workflowDir)
  .filter((name) => name.endsWith('.yml') || name.endsWith('.yaml'))
  .sort();
const jobNames = workflowFiles.flatMap((file) => {
  const lines = read(`.github/workflows/${file}`).split(/\r?\n/);
  const start = lines.findIndex((line) => /^jobs:\s*(?:#.*)?$/.test(line));
  if (start < 0) return [];
  const names = [];
  for (const line of lines.slice(start + 1)) {
    if (/^\S/.test(line)) break;
    const match = /^ {4}name:\s*(.+)$/.exec(line);
    if (match) names.push(match[1].trim().replace(/^["']|["']$/g, ''));
  }
  return names;
});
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

const packagesDir = join(repoRoot, 'packages');
const packageNames = existsSync(packagesDir)
  ? readdirSync(packagesDir, { withFileTypes: true })
      .filter((entry) => entry.isDirectory() && !entry.name.startsWith('.'))
      .map((entry) => entry.name)
      .sort()
  : [];

for (const packageName of packageNames) {
  if (!scopes.includes(packageName)) {
    report(`packages/${packageName} 缺少对应的提交 scope：commitlint.config.mjs 的 SCOPES`);
  }
  if (!documentedScopes.includes(packageName)) {
    report(`toolchain.md 的 scope 清单缺少 packages/${packageName} 对应的 ${packageName}`);
  }
}

const toolsDir = join(repoRoot, 'tools');
const toolFiles = readdirSync(toolsDir)
  .filter((name) => name.endsWith('.mjs'))
  .sort();
const rootScripts = Object.values(packageJson.scripts ?? {}).join('\n');
const toolContents = new Map(
  toolFiles.map((name) => [name, readFileSync(join(toolsDir, name), 'utf8')]),
);

for (const toolFile of toolFiles) {
  const referenced =
    rootScripts.includes(toolFile) ||
    toolchain.includes(toolFile) ||
    toolFiles.some((other) => other !== toolFile && toolContents.get(other).includes(toolFile));
  if (!referenced) {
    report(`tools/${toolFile} 未被 package.json、docs/agents/toolchain.md 或其他工具脚本引用`);
  }
}

const envKeys = [];
for (const line of read('deploy/compose/.env.example').split(/\r?\n/)) {
  const match = /^\s*(?:#\s*)?([^=\s#][^=]*?)\s*=/.exec(line);
  if (!match) continue;
  const key = match[1].trim();
  if (!/^[A-Za-z][A-Za-z0-9_]*(?:__(?:[A-Za-z0-9_]+|<[^>]+>))*$/.test(key)) continue;
  envKeys.push(key);
}

const deploymentDoc = read('docs/agents/deployment.md');
for (const key of envKeys) {
  const candidates = [key];
  if (/__\d+$/.test(key)) candidates.push(key.replace(/__\d+$/, '__<序号>'));
  if (!candidates.some((candidate) => deploymentDoc.includes(candidate))) {
    report(`docs/agents/deployment.md 的配置键说明缺少 ${key}`);
  }
}

if (violations.length > 0) {
  for (const violation of violations) console.error(`- ${violation}`);
  console.error(`文档对码未通过：${violations.length} 项`);
  process.exit(1);
}

console.log(
  `文档对码通过：${scripts.length} 条命令、${jobNames.length} 个工作流作业、${envKeys.length} 个部署配置键、${scopes.length} 个 scope、${packageNames.length} 个工作区包、${toolFiles.length} 个工具脚本。`,
);
