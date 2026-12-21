import { fileURLToPath, URL } from 'node:url'

import { defineConfigWithVueTs, vueTsConfigs } from '@vue/eslint-config-typescript'
import pluginVitest from '@vitest/eslint-plugin'
import { globalIgnores } from 'eslint/config'
import boundaries from 'eslint-plugin-boundaries'
import pluginOxlint from 'eslint-plugin-oxlint'
import pluginVue from 'eslint-plugin-vue'
import skipFormatting from 'eslint-config-prettier/flat'

// To allow more languages other than `ts` in `.vue` files, uncomment the following lines:
// import { configureVueProject } from '@vue/eslint-config-typescript'
// configureVueProject({ scriptLangs: ['ts', 'tsx'] })
// More info at https://github.com/vuejs/eslint-config-typescript/#advanced-setup

const apiPathMessage = 'API 完整路径只能出现在功能自己的 API 层（src/features/*/api.ts）。'

const apiPathRules = [
  { selector: 'Literal[value=/^\\/(api|health)(\\/|$)/]', message: apiPathMessage },
  {
    selector: 'TemplateLiteral[quasis.0.value.raw=/^\\/(api|health)(\\/|$)/]',
    message: apiPathMessage,
  },
]

const browserTimeRule = {
  selector: 'MemberExpression[property.name=/^toLocale/]',
  message: '时间格式化必须经共享时间工具并显式传入工厂时区（ADR-0007、ADR-0020）。',
}

const httpClientRule = {
  selector: 'MemberExpression[object.name=/^(window|globalThis)$/][property.name="fetch"]',
  message: 'HTTP 请求只能经共享装配模块（src/shared/http）。',
}

const apiClientImportRule = {
  paths: [
    {
      name: '@wewant/api-client',
      message: '客户端、错误类型与契约类型只能从共享装配模块（src/shared/http）导入。',
    },
  ],
}

const consoleRule = {
  selector: 'MemberExpression[object.name=/^(window|globalThis)$/][property.name="console"]',
  message: 'console 只能出现在日志 sink（src/shared/logging/sink.ts）。',
}

export default defineConfigWithVueTs(
  {
    name: 'app/files-to-lint',
    files: ['**/*.{vue,ts,mts,tsx}'],
  },

  globalIgnores(['**/dist/**', '**/dist-ssr/**', '**/coverage/**']),

  ...pluginVue.configs['flat/essential'],
  vueTsConfigs.recommendedTypeChecked,

  {
    name: 'app/typescript-rules',
    rules: {
      '@typescript-eslint/no-floating-promises': 'error',
      '@typescript-eslint/no-misused-promises': 'error',
      '@typescript-eslint/await-thenable': 'error',
      '@typescript-eslint/consistent-type-imports': 'error',
      '@typescript-eslint/no-non-null-assertion': 'error',
      '@typescript-eslint/no-explicit-any': 'error',
      '@typescript-eslint/switch-exhaustiveness-check': 'error',
      'no-console': 'error',
    },
  },

  {
    name: 'app/vue-rules',
    files: ['**/*.vue'],
    rules: {
      'vue/block-lang': ['error', { script: { lang: 'ts' } }],
      'vue/component-api-style': ['error', ['script-setup']],
    },
  },

  {
    name: 'app/boundaries',
    plugins: { boundaries },
    settings: {
      'boundaries/root-path': fileURLToPath(new URL('.', import.meta.url)),
      'import/resolver': {
        typescript: { project: './tsconfig.json' },
        node: true,
      },
      'boundaries/elements': [
        { type: 'app', pattern: 'src/app' },
        { type: 'feature', pattern: 'src/features/*', capture: ['feature'] },
        { type: 'shared', pattern: 'src/shared' },
      ],
    },
    rules: {
      // 装配层 → 功能层 → 共享层；功能之间零引用，同一功能内部放行。
      'boundaries/dependencies': [
        'error',
        {
          default: 'disallow',
          policies: [
            {
              from: { element: { type: 'app' } },
              allow: { to: { element: { types: ['app', 'feature', 'shared'] } } },
            },
            {
              from: { element: { type: 'feature' } },
              allow: { to: { element: { type: 'shared' } } },
            },
            {
              from: { element: { type: 'feature' } },
              allow: {
                to: {
                  element: {
                    type: 'feature',
                    captured: { feature: '{{ from.element.captured.feature }}' },
                  },
                },
              },
            },
            {
              from: { element: { type: 'shared' } },
              allow: { to: { element: { type: 'shared' } } },
            },
          ],
        },
      ],
    },
  },

  {
    name: 'app/forbidden-in-src',
    files: ['src/**/*.{ts,vue}'],
    rules: {
      'no-restricted-globals': [
        'error',
        { name: 'fetch', message: 'HTTP 请求只能经共享装配模块（src/shared/http）。' },
      ],
      'no-restricted-imports': ['error', apiClientImportRule],
      'no-restricted-syntax': [
        'error',
        browserTimeRule,
        ...apiPathRules,
        httpClientRule,
        consoleRule,
      ],
    },
  },

  {
    name: 'app/api-client-assembly',
    files: ['src/shared/http/index.ts'],
    rules: {
      'no-restricted-imports': 'off',
      'no-restricted-syntax': ['error', browserTimeRule, ...apiPathRules, consoleRule],
    },
  },

  {
    name: 'app/time-exception',
    files: ['src/shared/time/**/*.ts'],
    rules: {
      'no-restricted-syntax': ['error', ...apiPathRules, httpClientRule, consoleRule],
    },
  },

  {
    name: 'app/api-path-exception',
    files: ['src/features/*/api.ts'],
    rules: {
      'no-restricted-syntax': ['error', browserTimeRule, httpClientRule, consoleRule],
    },
  },

  {
    name: 'app/api-path-test-support-exception',
    files: ['src/app/testing/**/*.ts'],
    rules: {
      'no-restricted-syntax': ['error', browserTimeRule, httpClientRule, consoleRule],
    },
  },

  {
    name: 'app/static-check-exceptions',
    files: ['src/**/__tests__/**/*.ts'],
    rules: {
      'no-restricted-syntax': 'off',
    },
  },

  {
    name: 'app/console-sink-exception',
    files: ['src/shared/logging/sink.ts'],
    rules: {
      'no-console': 'off',
    },
  },

  {
    ...pluginVitest.configs.recommended,
    files: ['src/**/__tests__/*'],
  },

  ...pluginOxlint.buildFromOxlintConfigFile('.oxlintrc.json'),

  skipFormatting,
)
