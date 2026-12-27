// @vitest-environment node
import { spawnSync } from 'node:child_process'
import { createRequire } from 'node:module'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

import { vueTsConfigs } from '@vue/eslint-config-typescript'
import { ESLint } from 'eslint'
import { describe, expect, it } from 'vitest'

import {
  apiClientImportRule,
  apiPathLiteralRule,
  apiPathTemplateRule,
  browserTimeRule,
  consoleRule,
  createStaticConstraintConfigs,
  httpClientRule,
} from '../../eslint.static-constraints'

import type { Linter } from 'eslint'

const fixtureRoot = resolve(fileURLToPath(new URL('../../fixtures/static-constraints', import.meta.url)))
const webRoot = resolve(fixtureRoot, '../..')

const tsParser = (vueTsConfigs.base as Linter.Config[])[0]?.languageOptions?.parser
if (!tsParser) throw new Error('缺少 typescript-eslint 基础解析器。')

function createFixtureLinter(): ESLint {
  return new ESLint({
    cwd: fixtureRoot,
    overrideConfigFile: true,
    ignore: false,
    overrideConfig: [
      {
        files: ['**/*.ts'],
        languageOptions: {
          parser: tsParser,
          parserOptions: { ecmaVersion: 'latest', sourceType: 'module' },
        },
      },
      ...createStaticConstraintConfigs({ rootPath: fixtureRoot }),
    ],
  })
}

const fixtureLinter = createFixtureLinter()

async function lintFixture(relativePath: string): Promise<ESLint.LintResult> {
  const [result] = await fixtureLinter.lintFiles([relativePath])
  if (!result) throw new Error(`未返回夹具结果：${relativePath}`)
  return result
}

function ruleIdSet(result: ESLint.LintResult): string[] {
  return [...new Set(result.messages.map((message) => message.ruleId ?? 'parse-error'))].sort()
}

const violationFixtures = [
  ['src/features/feature-a/fetch-global.ts', 'no-restricted-globals'],
  ['src/features/feature-a/fetch-window.ts', 'no-restricted-syntax'],
  ['src/features/feature-a/api-client-import.ts', 'no-restricted-imports'],
  ['src/features/feature-a/cross-feature-import.ts', 'boundaries/dependencies'],
  ['src/features/feature-a/to-locale-string.ts', 'no-restricted-syntax'],
  ['src/features/feature-a/api-path-literal.ts', 'no-restricted-syntax'],
  ['src/features/feature-a/api-path-template.ts', 'no-restricted-syntax'],
  ['src/features/feature-a/console-global.ts', 'no-restricted-syntax'],
  ['src/features/feature-a/console-bare.ts', 'no-console'],
] as const

const compliantFixtures = [
  'src/features/feature-a/api/index.ts',
  'src/features/feature-a/__tests__/api-path.ts',
  'src/shared/logging/sink.ts',
] as const

const require = createRequire(import.meta.url)
const oxlintBin = join(dirname(require.resolve('oxlint/package.json')), 'bin', 'oxlint')

interface OxlintReport {
  diagnostics: { code: string; severity: string }[]
  number_of_files: number
}

function runOxlint(relativePath: string): OxlintReport {
  const result = spawnSync(
    process.execPath,
    [oxlintBin, '-c', 'oxlint.config.mjs', '-f', 'json', relativePath],
    { cwd: fixtureRoot, encoding: 'utf8' },
  )
  if (result.error) throw result.error
  return JSON.parse(result.stdout) as OxlintReport
}

function ruleSeverity(config: ESLint.CalculatedConfig, ruleId: string): number {
  const setting = config.rules?.[ruleId]
  if (Array.isArray(setting)) return Number(setting[0])
  if (typeof setting === 'number') return setting
  return setting === 'error' ? 2 : setting === 'warn' ? 1 : 0
}

function syntaxSelectors(config: ESLint.CalculatedConfig): string[] {
  const setting = config.rules?.['no-restricted-syntax']
  if (!Array.isArray(setting)) return []
  return setting
    .slice(1)
    .map((entry) => (typeof entry === 'object' && entry !== null ? entry : {}))
    .map((entry) => ('selector' in entry && typeof entry.selector === 'string' ? entry.selector : ''))
    .filter(Boolean)
    .sort()
}

const allSyntaxSelectors = [
  browserTimeRule,
  apiPathLiteralRule,
  apiPathTemplateRule,
  httpClientRule,
  consoleRule,
]
  .map((rule) => rule.selector)
  .sort()

const sorted = (...selectors: string[]): string[] => [...selectors].sort()

describe('静态约束违规夹具', () => {
  it.each(violationFixtures)('%s 命中 %s', async (relativePath, expectedRuleId) => {
    const result = await lintFixture(relativePath)

    expect(ruleIdSet(result)).toEqual([expectedRuleId])
  })

  it.each(compliantFixtures)('%s 正向豁免无报错', async (relativePath) => {
    const result = await lintFixture(relativePath)

    expect(result.messages).toEqual([])
  })
})

describe('静态约束 oxlint 裸 console', () => {
  it('违规夹具命中 eslint(no-console)', () => {
    const report = runOxlint('src/features/feature-a/console-bare.ts')

    expect(report.number_of_files).toBe(1)
    expect(report.diagnostics.map((diagnostic) => diagnostic.code)).toContain('eslint(no-console)')
  })

  it('日志 sink 豁免不报 eslint(no-console)', () => {
    const report = runOxlint('src/shared/logging/sink.ts')

    expect(report.number_of_files).toBe(1)
    expect(report.diagnostics.map((diagnostic) => diagnostic.code)).not.toContain(
      'eslint(no-console)',
    )
  })
})

describe('静态约束主配置接线', () => {
  const mainLinter = new ESLint({ cwd: webRoot })

  async function configFor(relativePath: string): Promise<ESLint.CalculatedConfig> {
    const config = await mainLinter.calculateConfigForFile(relativePath)
    if (!config) throw new Error(`无法计算主配置：${relativePath}`)
    return config
  }

  it('生产源码路径启用六类约束为 error', async () => {
    const config = await configFor('src/features/auth/LoginView.vue')

    expect(ruleSeverity(config, 'no-restricted-globals')).toBe(2)
    expect(ruleSeverity(config, 'no-restricted-imports')).toBe(2)
    expect(ruleSeverity(config, 'no-restricted-syntax')).toBe(2)
    expect(ruleSeverity(config, 'boundaries/dependencies')).toBe(2)
    expect(syntaxSelectors(config)).toEqual(allSyntaxSelectors)
  })

  it('功能数据访问与非功能源码的 API 路径豁免精确', async () => {
    const apiConfig = await configFor('src/features/auth/api/index.ts')
    expect(ruleSeverity(apiConfig, 'no-restricted-syntax')).toBe(2)
    expect(syntaxSelectors(apiConfig)).toEqual(
      sorted(browserTimeRule.selector, httpClientRule.selector, consoleRule.selector),
    )

    const sinkConfig = await configFor('src/shared/logging/sink.ts')
    expect(syntaxSelectors(sinkConfig)).toEqual(allSyntaxSelectors)
  })

  it('共享 HTTP、共享时间与测试文件例外对应关闭', async () => {
    const httpConfig = await configFor('src/shared/http/index.ts')
    expect(ruleSeverity(httpConfig, 'no-restricted-imports')).toBe(0)
    expect(syntaxSelectors(httpConfig)).toEqual(
      sorted(
        browserTimeRule.selector,
        apiPathLiteralRule.selector,
        apiPathTemplateRule.selector,
        consoleRule.selector,
      ),
    )

    const timeConfig = await configFor('src/shared/time/format.ts')
    expect(syntaxSelectors(timeConfig)).toEqual(
      sorted(
        apiPathLiteralRule.selector,
        apiPathTemplateRule.selector,
        httpClientRule.selector,
        consoleRule.selector,
      ),
    )

    const testConfig = await configFor('src/features/auth/__tests__/api.spec.ts')
    expect(ruleSeverity(testConfig, 'no-restricted-syntax')).toBe(0)
  })

  it('例外配置不削弱导入与全局 fetch 约束', async () => {
    for (const relativePath of [
      'src/features/auth/api/index.ts',
      'src/shared/time/format.ts',
      'src/shared/http/index.ts',
      'src/features/auth/__tests__/api.spec.ts',
    ]) {
      const config = await configFor(relativePath)
      expect(ruleSeverity(config, 'no-restricted-globals')).toBe(2)
    }

    const importRule = apiClientImportRule.paths[0]
    const apiConfig = await configFor('src/features/auth/api/index.ts')
    const setting = apiConfig.rules?.['no-restricted-imports']
    expect(Array.isArray(setting) ? setting.slice(1) : []).toEqual([apiClientImportRule])
    expect(importRule?.name).toBe('@wewant/api-client')
  })

  it('常规 ESLint 扫描忽略夹具目录', async () => {
    await expect(
      mainLinter.isPathIgnored('fixtures/static-constraints/src/features/feature-a/fetch-global.ts'),
    ).resolves.toBe(true)
  })
})
