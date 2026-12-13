// 网关门：lint、构建、带竞态与禁缓存的测试、漏洞扫描；本地与 CI 共用这一条命令。
import { spawnSync } from 'node:child_process';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(fileURLToPath(new URL('..', import.meta.url)));
const gatewayDir = resolve(repoRoot, 'gateway');

const steps = [
  { name: 'lint', args: ['tool', 'golangci-lint', 'run', '--config', '.golangci.yml'] },
  { name: 'build', args: ['build', './...'] },
  { name: 'test', args: ['test', '-race', '-shuffle=on', '-count=1', './...'] },
  { name: 'vuln', args: ['tool', 'govulncheck', './...'] },
];

for (const { name, args } of steps) {
  console.log(`\n[网关门] ${name}`);
  const result = spawnSync('go', args, { cwd: gatewayDir, stdio: 'inherit' });
  if (result.error?.code === 'ENOENT') {
    console.error('未找到 go 命令，请安装与 gateway/go.mod 的 toolchain 一致的 Go 并加入 PATH。');
    process.exit(1);
  }
  if (result.error) {
    console.error(`无法执行 go ${args.join(' ')}：${result.error.message}`);
    process.exit(1);
  }
  if (result.status !== 0) {
    console.error(`网关门未通过：${name} 失败。`);
    process.exit(result.status ?? 1);
  }
}

console.log('\n网关门通过。');
