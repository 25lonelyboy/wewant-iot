// 回归测试复用根配置规则，仅移除夹具忽略项让违规夹具被单独扫描。
import { readFileSync } from 'node:fs'

const config = JSON.parse(readFileSync(new URL('../../.oxlintrc.json', import.meta.url), 'utf8'))
delete config.$schema
delete config.ignorePatterns

export default config
