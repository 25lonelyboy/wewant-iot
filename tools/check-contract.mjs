// 契约门：重新生成 OpenAPI 文档与契约类型，与运行前提交物比对；漂移即失败。
// 哨兵平台配置由 export-openapi.mjs 固化；比对后恢复原文件，检查本身不改动源码树。
import { existsSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(fileURLToPath(new URL('..', import.meta.url)));
const artifacts = [
  { label: 'OpenAPI 文档', path: 'backend/openapi/v1.json' },
  { label: '契约类型', path: 'packages/api-client/src/schema.d.ts' },
];

function readOrNull(path) {
  return existsSync(path) ? readFileSync(path, 'utf8') : null;
}

function runStep(label, command, args) {
  console.log(`\n[契约门] ${label}`);
  const result = spawnSync(command, args, { cwd: repoRoot, stdio: 'inherit' });
  if (result.error) {
    console.error(`契约门未通过：${label}失败：${result.error.message}`);
    return 1;
  }
  if (result.status !== 0) {
    console.error(`契约门未通过：${label}失败（退出码 ${result.status ?? 1}）。`);
    return result.status ?? 1;
  }
  return 0;
}

function main() {
  const originals = new Map(
    artifacts.map((artifact) => [artifact.path, readOrNull(join(repoRoot, artifact.path))]),
  );

  try {
    const exportStatus = runStep('导出 OpenAPI 文档', process.execPath, [
      join(repoRoot, 'tools', 'export-openapi.mjs'),
    ]);
    if (exportStatus !== 0) return exportStatus;

    const schemaArgs = ['--filter', '@wewant/api-client', 'run', 'generate:schema'];
    const schemaStatus =
      process.platform === 'win32'
        ? runStep('生成契约类型', 'cmd.exe', ['/d', '/s', '/c', `pnpm ${schemaArgs.join(' ')}`])
        : runStep('生成契约类型', 'pnpm', schemaArgs);
    if (schemaStatus !== 0) return schemaStatus;

    const drifted = artifacts.filter((artifact) => {
      const current = readOrNull(join(repoRoot, artifact.path));
      return current !== originals.get(artifact.path);
    });

    if (drifted.length > 0) {
      console.error('\n契约门失败：产物未重新生成，提交物与重新生成结果不一致。');
      for (const artifact of drifted) {
        console.error(`- ${artifact.path}（${artifact.label}）`);
      }
      console.error(
        '重新生成并一并提交：node tools/export-openapi.mjs && pnpm --filter @wewant/api-client run generate:schema',
      );
      return 1;
    }

    console.log('\n契约门通过：契约文档与生成客户端与重新生成结果一致。');
    return 0;
  } finally {
    for (const artifact of artifacts) {
      const absolutePath = join(repoRoot, artifact.path);
      const original = originals.get(artifact.path);
      if (original === null) {
        rmSync(absolutePath, { force: true });
      } else if (readOrNull(absolutePath) !== original) {
        writeFileSync(absolutePath, original);
      }
    }
  }
}

process.exitCode = main();
