// 环境自检：核对 Node、pnpm、.NET SDK 与 Go 是否满足仓库钉住的版本。
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(fileURLToPath(new URL('..', import.meta.url)));

function readJson(file) {
  try {
    return JSON.parse(readFileSync(join(repoRoot, file), 'utf8'));
  } catch (error) {
    console.error(`无法读取 ${file}：${error.message}`);
    process.exit(1);
  }
}

function readText(file) {
  try {
    return readFileSync(join(repoRoot, file), 'utf8');
  } catch (error) {
    fail(`无法读取 ${file}：${error.message}`);
    return null;
  }
}

const pkg = readJson('package.json');
const sdk = readJson('global.json').sdk;

const lines = [];
let failures = 0;
const note = (label, message) => lines.push(`[${label}] ${message}`);
const pass = (message) => note('通过', message);
const fail = (message) => {
  note('失败', message);
  failures += 1;
};

function run(command, args) {
  try {
    return { ok: true, output: execFileSync(command, args, { cwd: repoRoot, encoding: 'utf8' }).trim() };
  } catch (error) {
    const detail = [error.stdout, error.stderr]
      .map((value) => (value ? String(value).trim() : ''))
      .filter(Boolean)
      .join('\n');
    return { ok: false, code: error.code, detail };
  }
}

function runVersion(command, args) {
  const result = run(command, args);
  return result.ok ? result.output : null;
}

// Windows 上 pnpm 是 .cmd 垫片，Node 不经 shell 无法执行；改为解析垫片指向的 JS 入口再用 node 运行。
function findPnpmProbeOnWindows() {
  for (const dir of (process.env.PATH ?? '').split(';').filter(Boolean)) {
    for (const name of ['pnpm.exe', 'pnpm.cmd', 'pnpm.bat']) {
      const shim = join(dir, name);
      if (!existsSync(shim)) continue;
      if (name.endsWith('.exe')) return { command: shim, args: ['--version'] };
      let entry;
      try {
        entry = /([^"'\s]*pnpm\.[cm]js)/i.exec(readFileSync(shim, 'utf8'))?.[1];
      } catch {
        continue;
      }
      if (!entry) continue;
      const target = resolve(dir, entry.replace(/^%~?dp0%?[\\/]?/i, ''));
      if (existsSync(target)) return { command: process.execPath, args: [target, '--version'] };
    }
  }
  return null;
}

function detectPnpm() {
  const fromUserAgent = /pnpm\/(\S+)/.exec(process.env.npm_config_user_agent ?? '');
  if (fromUserAgent) return fromUserAgent[1];
  const execPath = process.env.npm_execpath ?? '';
  if (/pnpm/i.test(execPath)) {
    const viaExecPath = runVersion(process.execPath, [execPath, '--version']);
    if (viaExecPath) return viaExecPath;
  }
  if (process.platform === 'win32') {
    const probe = findPnpmProbeOnWindows();
    if (probe) return runVersion(probe.command, probe.args);
  }
  return runVersion('pnpm', ['--version']);
}

const pinnedNode = pkg.engines?.node ?? '';
const currentNode = process.version.replace(/^v/, '');
if (!/^\d+\.\d+\.\d+$/.test(pinnedNode)) {
  fail(`package.json 的 engines.node 必须是精确版本，当前为 ${pinnedNode || '缺失'}`);
} else if (currentNode === pinnedNode) {
  pass(`Node ${currentNode}`);
} else {
  fail(`Node ${currentNode} 与钉住的 ${pinnedNode} 不一致`);
}

const pinnedPnpm = /^pnpm@(\d+\.\d+\.\d+)$/.exec(pkg.packageManager ?? '')?.[1];
const enginesPnpm = pkg.engines?.pnpm;
const currentPnpm = detectPnpm();
if (!pinnedPnpm) {
  fail(`package.json 的 packageManager 必须是 pnpm@<精确版本>，当前为 ${pkg.packageManager ?? '缺失'}`);
} else if (enginesPnpm !== pinnedPnpm) {
  fail(`package.json 的 engines.pnpm（${enginesPnpm ?? '缺失'}）必须与 packageManager 的 ${pinnedPnpm} 一致`);
} else if (!currentPnpm) {
  fail('无法探测 pnpm 版本，请通过 pnpm check:env 运行');
} else if (currentPnpm === pinnedPnpm) {
  pass(`pnpm ${currentPnpm}`);
} else {
  fail(`pnpm ${currentPnpm} 与钉住的 ${pinnedPnpm} 不一致`);
}

const sdkPin = `${sdk.version}（rollForward ${sdk.rollForward}）`;
const dotnet = run('dotnet', ['--version']);
if (dotnet.ok) {
  pass(`.NET SDK ${dotnet.output}，钉住 ${sdkPin}`);
} else if (dotnet.code === 'ENOENT') {
  fail('未安装 .NET SDK，找不到 dotnet 命令');
} else {
  fail(`.NET SDK 不满足 global.json 钉住的 ${sdkPin}：${dotnet.detail}`);
}

const goModule = readText('gateway/go.mod');
const goLanguage = goModule ? /^go\s+(\d+\.\d+(?:\.\d+)?)$/m.exec(goModule)?.[1] : undefined;
const goToolchain = goModule ? /^toolchain\s+go(\d+\.\d+\.\d+)$/m.exec(goModule)?.[1] : undefined;

if (goModule) {
  if (!goLanguage) {
    fail('gateway/go.mod 缺少 go 语言版本声明');
  }
  if (!goToolchain) {
    fail('gateway/go.mod 缺少精确 toolchain 声明');
  } else if (goLanguage) {
    const languageSeries = `${goLanguage.split('.').slice(0, 2).join('.')}.`;
    if (!goToolchain.startsWith(languageSeries)) {
      fail(`gateway/go.mod 的 toolchain go${goToolchain} 与 go ${goLanguage} 不属于同一系列`);
    }
  }
}

const go = run('go', ['version']);
const installedGo = /go(\d+\.\d+\.\d+)/.exec(go.ok ? go.output : '')?.[1];
if (!go.ok) {
  fail(
    go.code === 'ENOENT'
      ? '未安装 Go，找不到 go 命令'
      : `Go 不可用：${go.detail || 'go version 执行失败'}`,
  );
} else if (goToolchain && installedGo !== goToolchain) {
  fail(`Go ${installedGo ?? '未知'} 与 gateway/go.mod 的 toolchain go${goToolchain} 不一致`);
} else if (goToolchain) {
  pass(`Go ${installedGo}，与 gateway/go.mod 的 toolchain 一致`);
}

lines.forEach((line) => console.log(line));
if (failures > 0) {
  console.error(`环境自检未通过，共 ${failures} 项。`);
  process.exit(1);
}
console.log('环境自检通过。');
