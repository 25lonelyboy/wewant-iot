// 产品部署栈的隔离编排共享模块：从当前工作树构建镜像，在系统临时目录生成临时自签证书与隔离配置，
// 以独立 Compose 项目名、空闲端口与临时卷启动产品栈；提供健康等待、诊断日志、清理与中断处理。
// 只使用系统临时目录与独立项目名/端口/临时卷，不读取或修改仓库内 .env、证书与已有部署的资源。
import { spawn } from 'node:child_process';
import crypto from 'node:crypto';
import fs from 'node:fs';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const composeFile = path.join(repoRoot, 'deploy', 'compose', 'compose.yaml');
const ORIGIN_HOST = '127.0.0.1';
const SERVICES = ['postgres', 'api', 'web'];

const toPosix = (value) => value.replaceAll('\\', '/');
const splitLines = (text) => text.split(/\r?\n/).map((line) => line.trim()).filter(Boolean);

export function createDeployStack(options = {}) {
  const log = options.log ?? ((message) => console.log(`[deploy] ${message}`));
  const errorLog = options.errorLog ?? ((message) => console.error(`[deploy] ${message}`));
  const diagnosticsError = options.diagnosticsError ?? ((message) => console.error(message));
  const signalCleanupTarget = options.signalCleanupTarget ?? '隔离资源';
  const tempPrefix = options.tempPrefix ?? 'wewant-iot-smoke-';
  const projectPrefix = options.projectPrefix ?? 'wewant-iot-smoke';
  const databaseName = options.databaseName ?? 'wewant_smoke';
  const databaseUser = options.databaseUser ?? 'wewant_smoke';
  const adminUsernamePrefix = options.adminUsernamePrefix ?? 'smoke-admin';
  const diagnosticsTitle = options.diagnosticsTitle ?? '部署冒烟失败诊断';

  let tempRoot = null;
  let productProject = null;
  let composeBaseArgs = null;
  let currentChild = null;
  let cleanupStarted = false;
  const cleanupErrors = [];
  const signalCleanups = [];

  function runCapture(command, args, runOptions = {}) {
    return new Promise((resolve) => {
      let stdout = '';
      let stderr = '';
      let child;
      try {
        child = spawn(command, args, {
          cwd: runOptions.cwd ?? repoRoot,
          stdio: ['ignore', 'pipe', 'pipe'],
          windowsHide: true,
        });
      } catch (error) {
        resolve({ status: null, stdout, stderr, error });
        return;
      }
      child.stdout.setEncoding('utf8');
      child.stderr.setEncoding('utf8');
      child.stdout.on('data', (chunk) => {
        stdout += chunk;
      });
      child.stderr.on('data', (chunk) => {
        stderr += chunk;
      });
      child.on('error', (error) => resolve({ status: null, stdout, stderr, error }));
      child.on('close', (status) => resolve({ status, stdout, stderr }));
    });
  }

  function runStream(command, args) {
    return new Promise((resolve) => {
      let child;
      try {
        child = spawn(command, args, { cwd: repoRoot, stdio: 'inherit', windowsHide: true });
      } catch (error) {
        resolve({ status: null, error });
        return;
      }
      currentChild = child;
      child.on('error', (error) => {
        currentChild = null;
        resolve({ status: null, error });
      });
      child.on('close', (status) => {
        currentChild = null;
        resolve({ status });
      });
    });
  }

  async function runDockerCapture(args) {
    return runCapture('docker', args);
  }

  async function runDockerStream(args) {
    return runStream('docker', args);
  }

  function assertPreflight(result, label) {
    if (result.error) {
      const detail = result.error.code === 'ENOENT' ? `找不到命令 ${label}` : result.error.message;
      throw new Error(`${label} 不可用：${detail}`);
    }
    if (result.status !== 0) {
      const detail = splitLines(result.stderr || result.stdout).slice(-5).join(' | ');
      throw new Error(`${label} 执行失败（退出码 ${result.status}）${detail ? `：${detail}` : ''}`);
    }
    return result.stdout.trim();
  }

  async function preflight() {
    log('检查前提：Docker、Docker Compose 与 openssl');
    const dockerVersion = assertPreflight(
      await runDockerCapture(['version', '--format', '{{.Server.Version}}']),
      'Docker 引擎',
    );
    const composeVersion = assertPreflight(
      await runDockerCapture(['compose', 'version']),
      'Docker Compose',
    );
    const opensslVersion = assertPreflight(
      await runCapture('openssl', ['version']),
      'openssl',
    );
    log(`Docker ${dockerVersion}，${composeVersion}，${opensslVersion}`);
  }

  function generatePassword() {
    const alphabet = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789';
    for (;;) {
      let password = '';
      for (let index = 0; index < 32; index += 1) {
        password += alphabet[crypto.randomInt(alphabet.length)];
      }
      if (
        /[a-z]/.test(password) &&
        /[A-Z]/.test(password) &&
        /\d/.test(password) &&
        !password.toLowerCase().includes('wewant')
      ) {
        return password;
      }
    }
  }

  function generateSigningKey() {
    const { privateKey } = crypto.generateKeyPairSync('ec', { namedCurve: 'prime256v1' });
    return privateKey.export({ format: 'der', type: 'pkcs8' }).toString('base64');
  }

  function getFreePort(avoid) {
    return new Promise((resolve, reject) => {
      const server = net.createServer();
      server.unref();
      server.on('error', reject);
      server.listen(0, ORIGIN_HOST, () => {
        const { port } = server.address();
        server.close(() => {
          if (avoid.has(port)) {
            getFreePort(avoid).then(resolve, reject);
            return;
          }
          resolve(port);
        });
      });
    });
  }

  function ipv4ToInt(address) {
    return address.split('.').reduce((value, octet) => ((value << 8) + Number(octet)) >>> 0, 0);
  }

  function cidrRange(cidr) {
    const [address, prefixText] = cidr.split('/');
    if (!address || address.includes(':') || prefixText === undefined) return null;
    const prefix = Number(prefixText);
    if (!Number.isInteger(prefix) || prefix < 0 || prefix > 32) return null;
    const octets = address.split('.');
    if (octets.length !== 4 || octets.some((octet) => !/^\d{1,3}$/.test(octet) || Number(octet) > 255)) {
      return null;
    }
    const size = 2 ** (32 - prefix);
    const start = ipv4ToInt(address);
    const base = prefix === 0 ? 0 : Math.floor(start / size) * size;
    return [base, base + size - 1];
  }

  function rangesOverlap(left, right) {
    return left[0] <= right[1] && right[0] <= left[1];
  }

  async function existingDockerSubnets() {
    const listed = await runDockerCapture(['network', 'ls', '-q']);
    if (listed.status !== 0) return [];
    const ranges = [];
    for (const id of splitLines(listed.stdout)) {
      const inspected = await runDockerCapture([
        'network',
        'inspect',
        '--format',
        '{{range .IPAM.Config}}{{.Subnet}} {{end}}',
        id,
      ]);
      if (inspected.status !== 0) continue;
      for (const cidr of inspected.stdout.split(/\s+/).filter(Boolean)) {
        const range = cidrRange(cidr);
        if (range) ranges.push(range);
      }
    }
    return ranges;
  }

  async function pickSubnet() {
    const existing = await existingDockerSubnets();
    for (let attempt = 0; attempt < 60; attempt += 1) {
      const second = 200 + crypto.randomInt(50);
      const third = 1 + crypto.randomInt(254);
      const subnet = `10.${second}.${third}.0/24`;
      const range = cidrRange(subnet);
      if (!range) continue;
      if (!existing.some((used) => rangesOverlap(range, used))) {
        return { subnet, webIp: `10.${second}.${third}.10` };
      }
    }
    throw new Error('无法找到不与现有 Docker 网络冲突的临时子网');
  }

  async function generateCertificate(certsDir) {
    const keyPath = path.join(certsDir, 'server.key');
    const certPath = path.join(certsDir, 'server.crt');
    const result = await runCapture('openssl', [
      'req',
      '-x509',
      '-newkey',
      'ec',
      '-pkeyopt',
      'ec_paramgen_curve:prime256v1',
      '-nodes',
      '-days',
      '2',
      '-subj',
      '/CN=localhost',
      '-addext',
      'subjectAltName=DNS:localhost,IP:127.0.0.1',
      '-keyout',
      keyPath,
      '-out',
      certPath,
    ]);
    if (result.error) {
      throw new Error(`生成临时自签证书失败：${result.error.message}`);
    }
    if (result.status !== 0) {
      const detail = splitLines(result.stderr || result.stdout).slice(-5).join(' | ');
      throw new Error(`生成临时自签证书失败（退出码 ${result.status}）${detail ? `：${detail}` : ''}`);
    }
    // 临时自签私钥只存在于本次临时目录，须对容器内非 root 的入口用户只读可达，结束即随目录删除。
    fs.chmodSync(certsDir, 0o755);
    fs.chmodSync(keyPath, 0o644);
    fs.chmodSync(certPath, 0o644);
    return fs.readFileSync(certPath, 'utf8');
  }

  async function prepare() {
    tempRoot = fs.mkdtempSync(path.join(os.tmpdir(), tempPrefix));
    const certsDir = path.join(tempRoot, 'certs');
    fs.mkdirSync(certsDir, { mode: 0o755 });
    const certPem = await generateCertificate(certsDir);
    const { subnet, webIp } = await pickSubnet();
    const usedPorts = new Set([443, 5432]);
    const httpsPort = await getFreePort(usedPorts);
    usedPorts.add(httpsPort);
    const postgresPort = await getFreePort(usedPorts);

    const postgresDb = databaseName;
    const postgresUser = databaseUser;
    const postgresPassword = crypto.randomBytes(24).toString('hex');
    const signingKeyId = `smoke-${crypto.randomBytes(4).toString('hex')}`;
    const signingKey = generateSigningKey();
    const tenantId = crypto.randomUUID();
    const factoryId = crypto.randomUUID();
    const adminUsername = `${adminUsernamePrefix}-${crypto.randomBytes(4).toString('hex')}`;
    const adminPassword = generatePassword();
    const projectSuffix = crypto.randomBytes(4).toString('hex');
    productProject = `${projectPrefix}-${projectSuffix}`;

    const envFile = path.join(tempRoot, '.env');
    const envContent = [
      `POSTGRES_DB=${postgresDb}`,
      `POSTGRES_USER=${postgresUser}`,
      `POSTGRES_PASSWORD=${postgresPassword}`,
      `POSTGRES_PORT=${postgresPort}`,
      'POSTGRES_BIND_ADDRESS=127.0.0.1',
      `WEB_HTTPS_PORT=${httpsPort}`,
      `WEWANT_NETWORK_SUBNET=${subnet}`,
      `WEWANT_WEB_IP=${webIp}`,
      `WEWANT_ENV_FILE=${toPosix(envFile)}`,
      'LOG_MAX_SIZE=10m',
      'LOG_MAX_FILE=3',
      `Platform__TenantId=${tenantId}`,
      `Platform__FactoryId=${factoryId}`,
      'Platform__FactoryTimeZone=UTC',
      `Platform__Auth__SigningKeyId=${signingKeyId}`,
      `Platform__Auth__SigningKey=${signingKey}`,
      `Platform__Auth__BootstrapAdmin__Username=${adminUsername}`,
      `Platform__Auth__BootstrapAdmin__Password=${adminPassword}`,
      `Platform__Auth__BootstrapAdmin__DisplayName=${adminUsername}`,
    ].join('\n');
    fs.writeFileSync(envFile, `${envContent}\n`, { mode: 0o600 });
    fs.chmodSync(envFile, 0o600);

    // 只覆盖入口证书挂载来源为本次临时目录，不触碰 deploy/compose/certs，也不改动基线 compose 语义。
    const overrideFile = path.join(tempRoot, 'compose.override.yaml');
    fs.writeFileSync(
      overrideFile,
      `services:\n  web:\n    volumes:\n      - ${JSON.stringify(`${toPosix(certsDir)}:/etc/nginx/certs:ro`)}\n`,
    );

    composeBaseArgs = [
      'compose',
      '-p',
      productProject,
      '-f',
      composeFile,
      '-f',
      overrideFile,
      '--env-file',
      envFile,
    ];

    log(
      `临时配置就绪：项目 ${productProject}，HTTPS ${httpsPort}，PostgreSQL ${postgresPort}，子网 ${subnet}，入口地址 ${webIp}`,
    );
    log(`临时目录 ${tempRoot}（结束时删除）`);

    return {
      certPem,
      httpsPort,
      postgresPort,
      adminUsername,
      adminPassword,
      originHost: `${ORIGIN_HOST}:${httpsPort}`,
      tempRoot,
      envFile,
      project: productProject,
      composeBaseArgs,
    };
  }

  async function buildImages() {
    log('从源码构建 api 与 web 镜像（首次构建可能耗时较长）');
    const result = await runDockerStream([...composeBaseArgs, 'build']);
    if (result.error) throw new Error(`镜像构建无法启动：${result.error.message}`);
    if (result.status !== 0) throw new Error(`镜像构建失败（退出码 ${result.status}）`);
  }

  async function startStack() {
    log('启动隔离 Compose 栈');
    const result = await runDockerStream([...composeBaseArgs, 'up', '-d', '--no-build', '--remove-orphans']);
    if (result.error) throw new Error(`Compose 启动失败：${result.error.message}`);
    if (result.status !== 0) throw new Error(`Compose 启动失败（退出码 ${result.status}）`);
  }

  async function inspectService(service) {
    if (!composeBaseArgs) return null;
    const listed = await runDockerCapture([...composeBaseArgs, 'ps', '-q', service]);
    if (listed.status !== 0) return null;
    const id = splitLines(listed.stdout)[0];
    if (!id) return null;
    const inspected = await runDockerCapture(['inspect', '--format', '{{json .State}}', id]);
    if (inspected.status !== 0) return null;
    try {
      return JSON.parse(inspected.stdout.trim());
    } catch {
      return null;
    }
  }

  const delay = (milliseconds) => new Promise((resolve) => setTimeout(resolve, milliseconds));

  async function waitForHealthy(timeoutMilliseconds = 300000) {
    log('等待 postgres healthy → api healthy → web running');
    const expectations = [
      { service: 'postgres', needsHealthy: true },
      { service: 'api', needsHealthy: true },
      { service: 'web', needsHealthy: false },
    ];
    const deadline = Date.now() + timeoutMilliseconds;
    let lastStates = '';
    while (Date.now() < deadline) {
      const states = [];
      let allReady = true;
      for (const { service, needsHealthy } of expectations) {
        const state = await inspectService(service);
        if (!state) {
          allReady = false;
          states.push(`${service}=missing`);
          continue;
        }
        const status = state.Status ?? 'unknown';
        const health = state.Health?.Status ?? 'none';
        if (status === 'exited' || status === 'dead') {
          throw new Error(
            `${service} 容器状态为 ${status}（退出码 ${state.ExitCode ?? '未知'}），等待健康失败`,
          );
        }
        if (needsHealthy && health === 'unhealthy') {
          throw new Error(`${service} 健康检查为 unhealthy，等待健康失败`);
        }
        const ready = needsHealthy ? status === 'running' && health === 'healthy' : status === 'running';
        if (!ready) allReady = false;
        states.push(`${service}=${status}/${health}`);
      }
      lastStates = states.join('，');
      if (allReady) {
        log(`服务已就绪：${lastStates}`);
        return;
      }
      await delay(2000);
    }
    throw new Error(`等待服务健康超时（${timeoutMilliseconds / 1000} 秒）：${lastStates}`);
  }

  async function dumpDiagnostics() {
    if (!composeBaseArgs) return;
    const write = (text) => diagnosticsError(text);
    write(`\n========== ${diagnosticsTitle} ==========`);
    const ps = await runDockerCapture([...composeBaseArgs, 'ps', '-a']);
    if (ps.status === 0 && ps.stdout.trim()) {
      write(`--- compose ps -a ---\n${ps.stdout.trim()}`);
    }
    for (const service of SERVICES) {
      const state = await inspectService(service);
      if (state) {
        write(
          `--- ${service} 状态 --- Status=${state.Status} Health=${state.Health?.Status ?? 'none'} ExitCode=${state.ExitCode}`,
        );
      }
    }
    write('--- 各容器日志 ---');
    const logs = await runDockerCapture([...composeBaseArgs, 'logs', '--no-color']);
    if (logs.stdout.trim()) write(logs.stdout.trim());
    if (logs.stderr.trim()) write(logs.stderr.trim());
    if (logs.status !== 0) {
      write(`（获取容器日志退出码 ${logs.status}）`);
    }
    write('======================================\n');
  }

  async function captureServiceLogs() {
    if (!composeBaseArgs) return {};
    const logs = {};
    for (const service of SERVICES) {
      const result = await runDockerCapture([...composeBaseArgs, 'logs', '--no-color', service]);
      logs[service] = [result.stdout, result.stderr].filter((part) => part.trim()).join('\n').trim();
    }
    return logs;
  }

  async function listResidual() {
    if (!productProject) return [];
    const residual = [];
    const containers = await runDockerCapture([
      'ps',
      '-aq',
      '--filter',
      `label=com.docker.compose.project=${productProject}`,
    ]);
    if (containers.status === 0) {
      residual.push(...splitLines(containers.stdout).map((id) => `container:${id}`));
    }
    const networks = await runDockerCapture([
      'network',
      'ls',
      '--format',
      '{{.Name}}',
      '--filter',
      `label=com.docker.compose.project=${productProject}`,
    ]);
    const networkNames = networks.status === 0 ? splitLines(networks.stdout) : [];
    const allNetworks = await runDockerCapture(['network', 'ls', '--format', '{{.Name}}']);
    if (allNetworks.status === 0) {
      for (const name of splitLines(allNetworks.stdout)) {
        if (name === `${productProject}_default` || name === productProject) networkNames.push(name);
      }
    }
    residual.push(...[...new Set(networkNames)].map((name) => `network:${name}`));
    const volumes = await runDockerCapture([
      'volume',
      'ls',
      '--format',
      '{{.Name}}',
      '--filter',
      `label=com.docker.compose.project=${productProject}`,
    ]);
    const volumeNames = volumes.status === 0 ? splitLines(volumes.stdout) : [];
    const allVolumes = await runDockerCapture(['volume', 'ls', '--format', '{{.Name}}']);
    if (allVolumes.status === 0) {
      for (const name of splitLines(allVolumes.stdout)) {
        if (name === `${productProject}_postgres-data`) volumeNames.push(name);
      }
    }
    residual.push(...[...new Set(volumeNames)].map((name) => `volume:${name}`));
    return residual;
  }

  async function removeResidual(residual) {
    const containers = residual
      .filter((item) => item.startsWith('container:'))
      .map((item) => item.slice('container:'.length));
    const networks = residual
      .filter((item) => item.startsWith('network:'))
      .map((item) => item.slice('network:'.length));
    const volumes = residual
      .filter((item) => item.startsWith('volume:'))
      .map((item) => item.slice('volume:'.length));
    if (containers.length > 0) {
      const result = await runDockerCapture(['rm', '-f', ...containers]);
      if (result.status !== 0) cleanupErrors.push(`删除残留容器失败：${result.stderr.trim()}`);
    }
    if (networks.length > 0) {
      const result = await runDockerCapture(['network', 'rm', ...networks]);
      if (result.status !== 0) cleanupErrors.push(`删除残留网络失败：${result.stderr.trim()}`);
    }
    if (volumes.length > 0) {
      const result = await runDockerCapture(['volume', 'rm', ...volumes]);
      if (result.status !== 0) cleanupErrors.push(`删除残留卷失败：${result.stderr.trim()}`);
    }
  }

  async function cleanup() {
    if (cleanupStarted) return cleanupErrors;
    cleanupStarted = true;
    if (composeBaseArgs && productProject) {
      const down = await runDockerCapture([...composeBaseArgs, 'down', '--remove-orphans', '-v', '--timeout', '20']);
      if (down.error) {
        cleanupErrors.push(`停止隔离 Compose 项目失败：${down.error.message}`);
      } else if (down.status !== 0 && !/no such|not found/i.test(`${down.stderr}${down.stdout}`)) {
        cleanupErrors.push(`停止隔离 Compose 项目失败（退出码 ${down.status}）：${down.stderr.trim()}`);
      }
      let residual = await listResidual();
      if (residual.length > 0) {
        await removeResidual(residual);
        residual = await listResidual();
      }
      if (residual.length > 0) {
        cleanupErrors.push(`隔离项目 ${productProject} 清理后仍有残留：${residual.join('、')}`);
      } else {
        log(`已移除隔离项目 ${productProject} 的容器、网络与临时卷`);
      }
    }
    if (tempRoot) {
      try {
        fs.rmSync(tempRoot, { recursive: true, force: true });
      } catch (error) {
        cleanupErrors.push(`删除临时目录失败：${error.message}`);
      }
      if (fs.existsSync(tempRoot)) {
        cleanupErrors.push(`临时目录仍存在：${tempRoot}`);
      } else {
        log(`已删除临时目录 ${tempRoot}`);
      }
    }
    return cleanupErrors;
  }

  let interrupting = false;
  function handleSignal(signal) {
    if (interrupting) {
      process.exit(130);
      return;
    }
    interrupting = true;
    errorLog(`\n收到 ${signal}，清理本次${signalCleanupTarget}后退出`);
    if (currentChild && !currentChild.killed) {
      try {
        currentChild.kill();
      } catch {
        // 子进程可能已退出
      }
    }
    cleanup()
      .then(async (errors) => {
        for (const error of errors) errorLog(`清理错误：${error}`);
        for (const cleanup of signalCleanups) {
          try {
            await cleanup();
          } catch (error) {
            errorLog(`清理异常：${error.message}`);
          }
        }
        process.exit(signal === 'SIGINT' ? 130 : 143);
      })
      .catch((error) => {
        errorLog(`清理异常：${error.message}`);
        process.exit(1);
      });
  }

  function installSignalHandlers() {
    process.on('SIGINT', () => handleSignal('SIGINT'));
    process.on('SIGTERM', () => handleSignal('SIGTERM'));
  }

  function registerSignalCleanup(callback) {
    signalCleanups.push(callback);
  }

  return {
    preflight,
    prepare,
    buildImages,
    startStack,
    inspectService,
    waitForHealthy,
    dumpDiagnostics,
    captureServiceLogs,
    cleanup,
    installSignalHandlers,
    registerSignalCleanup,
    getCleanupErrors: () => cleanupErrors,
    getComposeBaseArgs: () => composeBaseArgs,
    getProject: () => productProject,
    getTempRoot: () => tempRoot,
  };
}

export const stackServices = SERVICES;
