// 端到端测试：经共享隔离编排模块启动产品同源 HTTPS 入口，运行 Playwright（Chromium）用例；
// 失败保留 trace、截图与各容器日志到系统临时目录并打印路径，成功不留产物，结束时清理本次栈与临时资源。
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

import { createDeployStack, stackServices } from './deploy-stack.mjs';

const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');

const log = (message) => console.log(`[端到端] ${message}`);
const errorLog = (message) => console.error(`[端到端] ${message}`);

const stack = createDeployStack({
  log,
  errorLog,
  diagnosticsError: (message) => console.error(message),
  signalCleanupTarget: '端到端资源',
  diagnosticsTitle: '端到端测试失败诊断',
  tempPrefix: 'wewant-iot-e2e-',
  projectPrefix: 'wewant-iot-e2e',
  databaseName: 'wewant_e2e',
  databaseUser: 'wewant_e2e',
  adminUsernamePrefix: 'e2e-admin',
});

let currentChild = null;
let runDir = null;
let artifactsDir = null;
let preserveArtifacts = false;

function spawnTracked(command, args, options = {}) {
  return new Promise((resolve) => {
    let child;
    try {
      child = spawn(command, args, {
        cwd: options.cwd ?? repoRoot,
        stdio: 'inherit',
        windowsHide: true,
        env: { ...process.env, ...options.env },
      });
    } catch (error) {
      resolve({ status: null, error });
      return;
    }
    currentChild = child;
    child.on('error', (error) => {
      if (currentChild === child) currentChild = null;
      resolve({ status: null, error });
    });
    child.on('close', (status) => {
      if (currentChild === child) currentChild = null;
      resolve({ status });
    });
  });
}

function pnpmInvocation(args) {
  if (process.platform === 'win32') {
    return { command: 'cmd.exe', args: ['/d', '/s', '/c', 'pnpm', ...args] };
  }
  return { command: 'pnpm', args };
}

function runPnpm(args, options) {
  const invocation = pnpmInvocation(args);
  return spawnTracked(invocation.command, invocation.args, options);
}

stack.installSignalHandlers();
stack.registerSignalCleanup(() => {
  if (currentChild && !currentChild.killed) {
    try {
      currentChild.kill();
    } catch {
      // 子进程可能已退出
    }
  }
  if (runDir) {
    try {
      fs.rmSync(runDir, { recursive: true, force: true });
    } catch {
      // 清理失败不阻塞退出
    }
  }
  if (artifactsDir && !preserveArtifacts && fs.existsSync(artifactsDir)) {
    try {
      if (fs.readdirSync(artifactsDir).length === 0) {
        fs.rmSync(artifactsDir, { recursive: true, force: true });
      }
    } catch {
      // 清理失败不阻塞退出
    }
  }
});

async function runStaticChecks() {
  for (const script of ['type-check:e2e', 'lint:e2e']) {
    log(`运行端到端静态检查：${script}`);
    const result = await runPnpm(['--filter', '@wewant/web', 'run', script]);
    if (result.error) {
      throw new Error(`无法启动 ${script}：${result.error.message}`);
    }
    if (result.status !== 0) {
      throw new Error(`端到端静态检查未通过：${script}（退出码 ${result.status}）`);
    }
  }
}

async function writeFailureArtifacts() {
  fs.mkdirSync(artifactsDir, { recursive: true });
  const logsDir = path.join(artifactsDir, 'logs');
  fs.mkdirSync(logsDir, { recursive: true });
  if (stack.getComposeBaseArgs()) {
    const logs = await stack.captureServiceLogs();
    for (const service of stackServices) {
      const content = logs[service] ?? '';
      fs.writeFileSync(path.join(logsDir, `${service}.log`), content ? `${content}\n` : '');
    }
  }
  errorLog(`端到端失败产物保留在：${artifactsDir}`);
  errorLog(`Playwright trace 与失败截图目录：${path.join(artifactsDir, 'playwright')}`);
  for (const service of stackServices) {
    errorLog(`容器日志 ${service}：${path.join(logsDir, `${service}.log`)}`);
  }
}

async function main() {
  const startedAt = Date.now();
  let failure = null;
  try {
    await runStaticChecks();
    runDir = fs.mkdtempSync(path.join(os.tmpdir(), 'wewant-iot-e2e-run-'));
    const artifactsBase = process.env.WEWANT_E2E_ARTIFACTS_BASE ?? os.tmpdir();
    artifactsDir = fs.mkdtempSync(path.join(artifactsBase, 'wewant-iot-e2e-artifacts-'));
    await stack.preflight();
    const context = await stack.prepare();
    await stack.buildImages();
    await stack.startStack();
    await stack.waitForHealthy();
    log('运行 Playwright（Chromium）端到端用例');
    const result = await runPnpm(['--filter', '@wewant/web', 'exec', 'playwright', 'test'], {
      env: {
        WEWANT_E2E_BASE_URL: `https://${context.originHost}`,
        WEWANT_E2E_BOOTSTRAP_USERNAME: context.adminUsername,
        WEWANT_E2E_BOOTSTRAP_PASSWORD: context.adminPassword,
        WEWANT_E2E_BASELINE_FILE: path.join(runDir, 'baseline.json'),
        WEWANT_E2E_ARTIFACTS_DIR: artifactsDir,
      },
    });
    if (result.error) {
      throw new Error(`Playwright 无法启动：${result.error.message}`);
    }
    if (result.status !== 0) {
      throw new Error(`端到端用例失败（退出码 ${result.status}）`);
    }
    log('端到端用例通过');
  } catch (error) {
    failure = error;
    errorLog(`失败：${error.message}`);
    if (artifactsDir && stack.getComposeBaseArgs()) {
      preserveArtifacts = true;
      try {
        await writeFailureArtifacts();
      } catch (artifactError) {
        errorLog(`收集失败产物失败：${artifactError.message}`);
      }
    }
  } finally {
    const errors = await stack.cleanup();
    for (const error of errors) errorLog(`清理错误：${error}`);
    if (runDir) fs.rmSync(runDir, { recursive: true, force: true });
    if (artifactsDir && !preserveArtifacts) {
      fs.rmSync(artifactsDir, { recursive: true, force: true });
      log('成功运行不留产物，已清理临时产物目录');
    }
  }

  const elapsedSeconds = ((Date.now() - startedAt) / 1000).toFixed(1);
  if (failure) {
    errorLog(`端到端测试失败（耗时 ${elapsedSeconds} 秒）。`);
    process.exit(1);
  }
  if (stack.getCleanupErrors().length > 0) {
    errorLog(`端到端断言通过但清理未完成（耗时 ${elapsedSeconds} 秒）。`);
    process.exit(1);
  }
  log(`端到端测试通过（耗时 ${elapsedSeconds} 秒），本次容器、网络、临时卷与临时文件已清理。`);
}

main().catch(async (error) => {
  errorLog(`未预期错误：${error.stack ?? error.message}`);
  const errors = await stack.cleanup().catch(() => []);
  for (const message of errors) errorLog(`清理错误：${message}`);
  process.exit(1);
});
