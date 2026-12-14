// 构建期从生产宿主导出 OpenAPI 文档，归一化后复制到目标路径；普通构建不触发。
// 生成过程会启动宿主入口，平台身份校验需要哨兵值；真实站点身份不进仓库。
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(fileURLToPath(new URL('..', import.meta.url)));
const backendDir = join(repoRoot, 'backend');
const project = join('src', 'WeWant.Iot.Host', 'WeWant.Iot.Host.csproj');
const hostObj = join(backendDir, 'src', 'WeWant.Iot.Host', 'obj');
const generated = join(hostObj, 'openapi', 'v1.json');
const cache = join(hostObj, 'WeWant.Iot.Host.OpenApiFiles.cache');
const outputFlag = process.argv.indexOf('--output');
const targetArg = outputFlag >= 0 ? process.argv[outputFlag + 1] : undefined;
if (outputFlag >= 0 && !targetArg) {
  console.error('--output 缺少目标路径');
  process.exit(1);
}
const target = targetArg ? resolve(targetArg) : join(backendDir, 'openapi', 'v1.json');

// 删除产物与增量缓存，保证每次导出都真正重新生成而不是跳过目标。
rmSync(generated, { force: true });
rmSync(cache, { force: true });

const env = {
  ...process.env,
  Platform__TenantId: '00000000-0000-0000-0000-000000000001',
  Platform__FactoryId: '00000000-0000-0000-0000-000000000002',
  Platform__FactoryTimeZone: 'Asia/Shanghai',
};

const result = spawnSync(
  'dotnet',
  ['build', project, '-p:OpenApiGenerateDocuments=true', '--nologo'],
  { cwd: backendDir, stdio: 'inherit', env },
);
if (result.error) {
  console.error(`无法执行 dotnet：${result.error.message}`);
  process.exit(1);
}
if (result.status !== 0) {
  process.exit(result.status ?? 1);
}
if (!existsSync(generated)) {
  console.error(`构建未产出 OpenAPI 文档：${generated}`);
  process.exit(1);
}

const document = readFileSync(generated, 'utf8').replace(/\r\n/g, '\n').replace(/\n*$/, '\n');
mkdirSync(dirname(target), { recursive: true });
writeFileSync(target, document);
console.log(`OpenAPI 文档已更新：${target}`);
