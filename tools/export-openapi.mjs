// 构建期从生产宿主导出 OpenAPI 文档，归一化后复制到源码树；普通构建不触发。
// 生成过程会启动宿主入口，平台身份、连接串与引导管理员配置都需要哨兵值；真实站点配置不进仓库。
// 生产宿主启动即连接并迁移数据库，因此这里临时启动一个仅绑定回环、trust 认证的一次性 PostgreSQL。
import { generateKeyPairSync, randomBytes } from 'node:crypto';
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
const target = join(backendDir, 'openapi', 'v1.json');

const containerName = `wewant-openapi-pg-${process.pid}`;
const postgresImage = 'postgres:17-alpine';
const sleep = (milliseconds) =>
  Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, milliseconds);

function docker(args, options = {}) {
  return spawnSync('docker', args, { encoding: 'utf8', ...options });
}

function stopPostgres() {
  docker(['rm', '-f', containerName], { stdio: 'ignore' });
}

function startPostgres() {
  stopPostgres();
  const started = docker([
    'run',
    '-d',
    '--rm',
    '--name',
    containerName,
    '-e',
    'POSTGRES_HOST_AUTH_METHOD=trust',
    '-e',
    'POSTGRES_DB=wewant_openapi',
    '-p',
    '127.0.0.1::5432',
    postgresImage,
  ]);
  if (started.error) {
    throw new Error(`无法执行 docker：${started.error.message}`);
  }
  if (started.status !== 0) {
    throw new Error(`无法启动临时 PostgreSQL 容器：${(started.stderr ?? '').trim()}`);
  }

  const deadline = Date.now() + 60_000;
  while (Date.now() < deadline) {
    const ready = docker(
      ['exec', containerName, 'psql', '-U', 'postgres', '-d', 'wewant_openapi', '-c', 'select 1'],
      { stdio: 'ignore' },
    );
    if (ready.status === 0) {
      const port = docker(['port', containerName, '5432/tcp']);
      if (port.status !== 0) {
        throw new Error(`无法读取临时 PostgreSQL 端口：${(port.stderr ?? '').trim()}`);
      }

      const mapping = port.stdout.trim().split(/\r?\n/)[0];
      const hostPort = mapping.slice(mapping.lastIndexOf(':') + 1);
      return `Host=127.0.0.1;Port=${hostPort};Database=wewant_openapi;Username=postgres`;
    }

    sleep(500);
  }

  throw new Error('临时 PostgreSQL 容器在 60 秒内未就绪。');
}

// 删除产物与增量缓存，保证每次导出都真正重新生成而不是跳过目标。
rmSync(generated, { force: true });
rmSync(cache, { force: true });

try {
  const connectionString = startPostgres();
  const signingKey = generateKeyPairSync('ec', { namedCurve: 'P-256' })
    .privateKey.export({ type: 'pkcs8', format: 'der' })
    .toString('base64');
  const env = {
    ...process.env,
    ConnectionStrings__Platform: connectionString,
    Platform__TenantId: '00000000-0000-0000-0000-000000000001',
    Platform__FactoryId: '00000000-0000-0000-0000-000000000002',
    Platform__FactoryTimeZone: 'Asia/Shanghai',
    Platform__Auth__SigningKeyId: 'openapi-export',
    Platform__Auth__SigningKey: signingKey,
    Platform__Auth__BootstrapAdmin__Username: 'bootstrap-admin',
    Platform__Auth__BootstrapAdmin__Password: `${randomBytes(24).toString('base64url')}Aa1!`,
  };

  const result = spawnSync(
    'dotnet',
    ['build', project, '-p:OpenApiGenerateDocuments=true', '--nologo'],
    { cwd: backendDir, stdio: 'inherit', env },
  );
  if (result.error) {
    throw new Error(`无法执行 dotnet：${result.error.message}`);
  }
  if (result.status !== 0) {
    throw new Error(`dotnet 构建失败（退出码 ${result.status ?? 1}）。`);
  }
  if (!existsSync(generated)) {
    throw new Error(`构建未产出 OpenAPI 文档：${generated}`);
  }

  const document = readFileSync(generated, 'utf8').replace(/\r\n/g, '\n').replace(/\n*$/, '\n');
  mkdirSync(dirname(target), { recursive: true });
  writeFileSync(target, document);
  console.log(`OpenAPI 文档已更新：${target}`);
} catch (error) {
  console.error(error instanceof Error ? error.message : String(error));
  process.exitCode = 1;
} finally {
  stopPostgres();
}
