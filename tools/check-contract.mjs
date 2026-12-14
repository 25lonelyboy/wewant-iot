// 契约门：重新生成 OpenAPI 文档与契约类型，与提交物比对；漂移即失败。
// 哨兵平台配置由 export-openapi.mjs 固化；生成结果只写临时目录，不改源码树。
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(fileURLToPath(new URL('..', import.meta.url)));
const apiClientDir = join(repoRoot, 'packages', 'api-client');
const exportScript = join(repoRoot, 'tools', 'export-openapi.mjs');
const generatorCli = join(apiClientDir, 'node_modules', 'openapi-typescript', 'bin', 'cli.js');

function runStep(label, command, args, cwd) {
  console.log(`\n[契约门] ${label}`);
  const result = spawnSync(command, args, { cwd, stdio: 'inherit' });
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
  if (!existsSync(generatorCli)) {
    console.error('契约门未通过：未找到 openapi-typescript，请先在仓库根目录执行 pnpm install。');
    return 1;
  }

  const workDir = mkdtempSync(join(tmpdir(), 'wewant-contract-'));
  const generatedDoc = join(workDir, 'v1.json');
  const generatedSchema = join(workDir, 'schema.d.ts');

  try {
    const exportStatus = runStep(
      '导出 OpenAPI 文档',
      process.execPath,
      [exportScript, '--output', generatedDoc],
      repoRoot,
    );
    if (exportStatus !== 0) return exportStatus;

    const schemaStatus = runStep(
      '生成契约类型',
      process.execPath,
      [generatorCli, generatedDoc, '--output', generatedSchema],
      apiClientDir,
    );
    if (schemaStatus !== 0) return schemaStatus;

    const artifacts = [
      { label: 'OpenAPI 文档', path: 'backend/openapi/v1.json', generated: generatedDoc },
      { label: '契约类型', path: 'packages/api-client/src/schema.d.ts', generated: generatedSchema },
    ];
    const drifted = artifacts.filter((artifact) => {
      const committedPath = join(repoRoot, artifact.path);
      const committed = existsSync(committedPath) ? readFileSync(committedPath, 'utf8') : null;
      return committed !== readFileSync(artifact.generated, 'utf8');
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
    rmSync(workDir, { recursive: true, force: true });
  }
}

process.exitCode = main();
