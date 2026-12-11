// 后端门：还原、构建与测试后端解决方案。零警告由 TreatWarningsAsErrors 强制。
// 与 CI「后端门」同一条命令，本地绿即预知 CI 绿。
import { spawnSync } from 'node:child_process';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(fileURLToPath(new URL('..', import.meta.url)));
const backendDir = resolve(repoRoot, 'backend');
const solution = 'WeWant.Iot.slnx';

function run(args) {
  console.log(`> dotnet ${args.join(' ')}`);
  const result = spawnSync('dotnet', args, { cwd: backendDir, stdio: 'inherit' });
  if (result.error) {
    console.error(`无法执行 dotnet：${result.error.message}`);
    process.exit(1);
  }
  if (result.status !== 0) process.exit(result.status ?? 1);
}

run(['restore', solution, '--locked-mode']);
run(['build', solution, '--no-restore']);
run(['test', solution, '--no-build']);
