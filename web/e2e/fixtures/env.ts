export function requiredEnv(name: string): string {
  const value = process.env[name]
  if (!value) {
    throw new Error(`${name} 未设置：请经 pnpm check:e2e 运行端到端测试。`)
  }
  return value
}
