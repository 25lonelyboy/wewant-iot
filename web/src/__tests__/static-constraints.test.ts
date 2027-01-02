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
  boundariesDependenciesRule,
  browserTimeRule,
  consoleRule,
  createStaticConstraintConfigs,
  failurePresentationRule,
  globalFetchRule,
  httpClientRule,
  staticConstraintMessages,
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
  ['src/shared/failure/element-plus-import.ts', 'no-restricted-imports'],
  ['src/shared/failure/vue-import.ts', 'no-restricted-imports'],
  ['src/shared/failure/feature-import.ts', 'boundaries/dependencies'],
  ['src/shared/failure/app-import.ts', 'boundaries/dependencies'],
] as const

const compliantFixtures = [
  'src/features/feature-a/api/index.ts',
  'src/features/feature-a/__tests__/api-path.ts',
  'src/shared/logging/sink.ts',
  'src/shared/failure/compliant.ts',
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

function ruleOptions(config: ESLint.CalculatedConfig, ruleId: string): unknown[] {
  const setting = config.rules?.[ruleId]
  return Array.isArray(setting) ? setting.slice(1) : []
}

function ruleSeverity(config: ESLint.CalculatedConfig, ruleId: string): number {
  const setting = config.rules?.[ruleId]
  if (Array.isArray(setting)) return Number(setting[0])
  if (typeof setting === 'number') return setting
  return setting === 'error' ? 2 : setting === 'warn' ? 1 : 0
}

function syntaxSelectors(config: ESLint.CalculatedConfig): string[] {
  return ruleOptions(config, 'no-restricted-syntax')
    .map((entry) =>
      typeof entry === 'object' && entry !== null && 'selector' in entry
        ? entry.selector
        : undefined,
    )
    .filter((selector): selector is string => typeof selector === 'string')
    .sort()
}

const sorted = (...selectors: string[]): string[] => [...selectors].sort()

const apiPathExceptionSelectors = sorted(
  browserTimeRule.selector,
  httpClientRule.selector,
  consoleRule.selector,
)
const apiClientAssemblySelectors = sorted(
  browserTimeRule.selector,
  apiPathLiteralRule.selector,
  apiPathTemplateRule.selector,
  consoleRule.selector,
)
const timeExceptionSelectors = sorted(
  apiPathLiteralRule.selector,
  apiPathTemplateRule.selector,
  httpClientRule.selector,
  consoleRule.selector,
)
const allSyntaxSelectors = [
  browserTimeRule,
  apiPathLiteralRule,
  apiPathTemplateRule,
  httpClientRule,
  consoleRule,
]
  .map((rule) => rule.selector)
  .sort()

describe('static constraint violation fixtures', () => {
  it.each(violationFixtures)('%s hits %s', async (relativePath, expectedRuleId) => {
    const result = await lintFixture(relativePath)

    expect(ruleIdSet(result)).toEqual([expectedRuleId])
  })

  it.each(compliantFixtures)('%s compliant exemption has no messages', async (relativePath) => {
    const result = await lintFixture(relativePath)

    expect(result.messages).toEqual([])
  })

  it.each([
    'src/shared/failure/element-plus-import.ts',
    'src/shared/failure/vue-import.ts',
  ])('%s reports the failure module purity message', async (relativePath) => {
    const result = await lintFixture(relativePath)

    expect(result.messages).toHaveLength(1)
    expect(result.messages[0]?.message).toContain(staticConstraintMessages.failurePurity)
  })
})

describe('static constraint oxlint bare console', () => {
  it('reports eslint(no-console) for the violation fixture', () => {
    const report = runOxlint('src/features/feature-a/console-bare.ts')

    expect(report.number_of_files).toBe(1)
    expect(report.diagnostics.map((diagnostic) => diagnostic.code)).toContain('eslint(no-console)')
  })

  it('exempts console in the logging sink fixture', () => {
    const report = runOxlint('src/shared/logging/sink.ts')

    expect(report.number_of_files).toBe(1)
    expect(report.diagnostics.map((diagnostic) => diagnostic.code)).not.toContain(
      'eslint(no-console)',
    )
  })
})

describe('static constraint main config wiring', () => {
  const mainLinter = new ESLint({ cwd: webRoot })

  async function configFor(relativePath: string): Promise<ESLint.CalculatedConfig> {
    const config = await mainLinter.calculateConfigForFile(relativePath)
    if (!config) throw new Error(`无法计算主配置：${relativePath}`)
    return config
  }

  it('enables all static constraints as error on production source paths', async () => {
    const config = await configFor('src/features/auth/LoginView.vue')

    expect(ruleSeverity(config, 'no-restricted-globals')).toBe(2)
    expect(ruleOptions(config, 'no-restricted-globals')).toEqual([globalFetchRule])
    expect(ruleSeverity(config, 'no-restricted-imports')).toBe(2)
    expect(ruleOptions(config, 'no-restricted-imports')).toEqual([apiClientImportRule])
    expect(ruleSeverity(config, 'no-restricted-syntax')).toBe(2)
    expect(syntaxSelectors(config)).toEqual(allSyntaxSelectors)
    expect(ruleSeverity(config, 'boundaries/dependencies')).toBe(2)
    expect(ruleOptions(config, 'boundaries/dependencies')).toEqual([boundariesDependenciesRule])
  })

  it('enforces failure presentation purity on the shared failure module', async () => {
    const config = await configFor('src/shared/failure/index.ts')

    expect(ruleSeverity(config, 'no-restricted-imports')).toBe(2)
    expect(ruleOptions(config, 'no-restricted-imports')).toEqual([failurePresentationRule])
    expect(ruleSeverity(config, 'boundaries/dependencies')).toBe(2)
    expect(ruleOptions(config, 'boundaries/dependencies')).toEqual([boundariesDependenciesRule])
  })

  it('keeps exception selectors exact on feature api, shared http, shared time and test files', async () => {
    const apiConfig = await configFor('src/features/auth/api/index.ts')
    expect(ruleSeverity(apiConfig, 'no-restricted-syntax')).toBe(2)
    expect(syntaxSelectors(apiConfig)).toEqual(apiPathExceptionSelectors)

    const sinkConfig = await configFor('src/shared/logging/sink.ts')
    expect(syntaxSelectors(sinkConfig)).toEqual(allSyntaxSelectors)

    const httpConfig = await configFor('src/shared/http/index.ts')
    expect(ruleSeverity(httpConfig, 'no-restricted-imports')).toBe(0)
    expect(syntaxSelectors(httpConfig)).toEqual(apiClientAssemblySelectors)

    const timeConfig = await configFor('src/shared/time/format.ts')
    expect(syntaxSelectors(timeConfig)).toEqual(timeExceptionSelectors)

    const testConfig = await configFor('src/features/auth/__tests__/api.spec.ts')
    expect(ruleSeverity(testConfig, 'no-restricted-syntax')).toBe(0)
  })

  it('does not weaken import and global fetch constraints on exception paths', async () => {
    for (const relativePath of [
      'src/features/auth/api/index.ts',
      'src/shared/time/format.ts',
      'src/shared/http/index.ts',
      'src/features/auth/__tests__/api.spec.ts',
    ]) {
      const config = await configFor(relativePath)
      expect(ruleOptions(config, 'no-restricted-globals')).toEqual([globalFetchRule])
    }

    for (const relativePath of [
      'src/features/auth/api/index.ts',
      'src/shared/time/format.ts',
      'src/features/auth/__tests__/api.spec.ts',
    ]) {
      const config = await configFor(relativePath)
      expect(ruleOptions(config, 'no-restricted-imports')).toEqual([apiClientImportRule])
    }
  })

  it('ignores the fixture directory in regular ESLint scanning', async () => {
    await expect(
      mainLinter.isPathIgnored('fixtures/static-constraints/src/features/feature-a/fetch-global.ts'),
    ).resolves.toBe(true)
  })
})
